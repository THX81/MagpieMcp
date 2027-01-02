#!/usr/bin/env python3
"""Lightpanda-backed page renderer for MagpieMcp.

GET /render?url=<encoded page url>  -> rendered HTML (text/html)
GET /healthz                        -> "ok"
Page failures come back as 502 with a one-line reason; rejected targets as 400.
"""
import ipaddress
import os
import socket
import subprocess
import sys
import urllib.parse
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

DEFAULT_SETTLE_MS = 3000
DEFAULT_TIMEOUT_MS = 45000
DEFAULT_MAX_HTML_BYTES = 2_000_000
ADDRESS = ("0.0.0.0", 8080)


def _env_int(name: str, default: int) -> int:
    try:
        return int(os.environ.get(name, str(default)))
    except ValueError:
        return default


def _is_ip_literal(host: str) -> bool:
    try:
        ipaddress.ip_address(host)
        return True
    except ValueError:
        return False


def reject_target(url: str) -> str | None:
    """Return a short reason when the target must not be fetched, else None.

    Resolved addresses are checked, not the host string: a public looking name can point at
    10/8. The check and the browser's own lookup are separate, so this narrows the exposure
    rather than closing it - the container has no route to the private ranges either.
    """
    try:
        parsed = urllib.parse.urlparse(url)
    except ValueError:  # malformed bracketed host and friends: match the chromium wrapper
        return "invalid url"
    if parsed.scheme not in ("http", "https"):
        return f"disallowed scheme: {parsed.scheme or 'none'}"

    host = parsed.hostname
    if not host:
        return "missing host"

    try:
        port = parsed.port or (443 if parsed.scheme == "https" else 80)
    except ValueError:
        return "invalid port"

    # Docker/compose service names (mcp-api, searxng) have no dot and no public equivalent.
    if "." not in host and not _is_ip_literal(host):
        return f"internal service name not allowed: {host}"

    try:
        infos = socket.getaddrinfo(host, port, type=socket.SOCK_STREAM)
    except socket.gaierror:
        # Not a 400 case: an unresolvable host is a rendering failure, reported
        # as 502 by render(); only private/reserved resolution rejects here.
        return None

    for info in infos:
        address = info[4][0].split("%", 1)[0]
        try:
            ip = ipaddress.ip_address(address)
        except ValueError:
            return f"unparsable address: {address}"
        mapped = getattr(ip, "ipv4_mapped", None)
        if ip.is_private or ip.is_loopback or ip.is_link_local or ip.is_reserved \
                or ip.is_multicast or ip.is_unspecified \
                or (mapped is not None and mapped.is_private):
            return f"target resolves to a non-public address: {address}"
    return None


def render(url: str) -> tuple[int, str, bytes]:
    """Return (status, reason, body)."""
    settle_ms = _env_int("RENDERER_SETTLE_MS", DEFAULT_SETTLE_MS)
    timeout_ms = _env_int("RENDERER_TIMEOUT_MS", DEFAULT_TIMEOUT_MS)
    max_bytes = _env_int("RENDERER_MAX_HTML_BYTES", DEFAULT_MAX_HTML_BYTES)
    # Off by default: plain web_fetch ignores robots.txt, so the JS renderer must too,
    # or the same URL would succeed there and fail here. Enable with RENDERER_OBEY_ROBOTS=true.
    obey_robots = os.environ.get("RENDERER_OBEY_ROBOTS", "false").strip().lower() in ("true", "1")

    command = [
        "lightpanda", "fetch", url,
        "--dump", "html",
        # Settle: quiescence (scripts + XHR/fetch callbacks applied), bounded
        # by --wait-ms. The default wait-until=load dumps before the page's
        # own async callbacks have updated the DOM.
        "--wait-until", "done",
        "--wait-ms", str(settle_ms),
        "--terminate-ms", str(timeout_ms),
        "--dump-max-bytes", str(max_bytes),
        "--fail-on-http-error",
        # Second SSRF layer: also refuse private addresses the page itself
        # navigates to (redirects, rebinds) after our own resolve-time check.
        "--block-private-networks",
    ]
    if obey_robots:
        command.append("--obey-robots")

    # lightpanda waits settle_ms itself; the subprocess deadline must outlast it.
    try:
        proc = subprocess.run(
            command,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            timeout=(timeout_ms + settle_ms) / 1000.0,
        )
    except subprocess.TimeoutExpired:
        return 502, f"render timed out after {timeout_ms} ms", b""
    except OSError as exc:
        return 502, f"renderer unavailable: {exc.strerror or exc}", b""

    if proc.returncode == 0:
        body = proc.stdout
        # lightpanda enforces --dump-max-bytes itself (cut at a UTF-8 boundary)
        # but appends "\n\n[truncated]\n"; the service contract uses an HTML comment.
        trimmed = body.rstrip(b"\r\n")
        if trimmed.endswith(b"[truncated]"):
            body = trimmed[:-len(b"[truncated]")] + b"<!-- truncated -->"
        return 200, "", body

    # 22 is --fail-on-http-error: the page answered 4xx/5xx but did render.
    if proc.returncode == 22:
        return 502, "page returned an HTTP error status", b""

    detail = (proc.stderr or b"").decode("utf-8", "replace").strip().splitlines()
    return 502, f"render failed: {detail[-1] if detail else f'exit {proc.returncode}'}"[:200], b""


class Handler(BaseHTTPRequestHandler):
    server_version = "MagpieRendererLightpanda/1.0"
    sys_version = ""

    def log_message(self, fmt, *args):  # keep operator logs quiet but present
        sys.stdout.write(f"{self.address_string()} {fmt % args}\n")

    def _reply(self, status: int, body: bytes, content_type: str) -> None:
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        if body and self.command != "HEAD":
            self.wfile.write(body)

    def _reply_text(self, status: int, reason: str) -> None:
        self._reply(status, reason[:200].encode("utf-8"), "text/plain; charset=utf-8")

    def do_GET(self) -> None:
        parts = urllib.parse.urlsplit(self.path)

        if parts.path == "/healthz":
            self._reply(HTTPStatus.OK, b"ok", "text/plain; charset=utf-8")
            return

        if parts.path != "/render":
            self._reply_text(HTTPStatus.NOT_FOUND, "not found")
            return

        values = urllib.parse.parse_qs(parts.query, keep_blank_values=True).get("url") or []
        url = values[0] if values else ""
        if not url:
            self._reply_text(HTTPStatus.BAD_REQUEST, "missing url parameter")
            return

        reason = reject_target(url)
        if reason:
            self._reply_text(HTTPStatus.BAD_REQUEST, reason)
            return

        status, detail, body = render(url)
        if status == 200:
            self._reply(HTTPStatus.OK, body, "text/html; charset=utf-8")
        else:
            self._reply_text(status, detail)

    def do_HEAD(self) -> None:
        # _reply omits the body for HEAD; only the headers go out.
        self.do_GET()


if __name__ == "__main__":
    httpd = ThreadingHTTPServer(ADDRESS, Handler)
    httpd.daemon_threads = True
    sys.stdout.write(f"renderer-lightpanda listening on {ADDRESS[0]}:{ADDRESS[1]}\n")
    try:
        httpd.serve_forever()
    finally:
        httpd.server_close()
