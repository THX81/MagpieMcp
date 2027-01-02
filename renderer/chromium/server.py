#!/usr/bin/env python3
"""Chromium (Playwright) page renderer for MagpieMcp.

GET /render?url=<encoded page url>  -> rendered HTML (text/html)
GET /healthz                        -> "ok"
Page failures come back as 502 with a one-line reason; rejected targets as 400.

Playwright's Python sync API is thread-affine: the objects and their greenlets belong to the
thread that created them. So each slot is a dedicated renderer thread owning its own Playwright
instance and browser (a persistent context pinned to a per-slot profile under /tmp), and request
threads only hand jobs to it and wait for the answer.
"""
import ipaddress
import itertools
import os
import queue
import socket
import sys
import threading
import time
import urllib.parse
import urllib.request
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

from playwright.sync_api import Error as PlaywrightError
from playwright.sync_api import sync_playwright

DEFAULT_SETTLE_MS = 3000
DEFAULT_TIMEOUT_MS = 45000
DEFAULT_MAX_HTML_BYTES = 2_000_000
DEFAULT_MAX_CONCURRENCY = 2
DEFAULT_IDLE_CLOSE_S = 60
USER_AGENT = "MagpieMcpRenderer"
ADDRESS = ("0.0.0.0", 8080)
# Unique per slot instance: wedged slots are replaced by fresh ones, and a replacement
# must never share a profile dir with a wedged slot whose Chromium may still be alive.
_slot_ids = itertools.count()

_shutdown = threading.Event()

_log_lock = threading.Lock()
_inflight_lock = threading.Lock()
_inflight = 0


def _log(message: str) -> None:
    """One timestamped line on stdout; flushed so `docker logs` shows it immediately."""
    stamp = time.strftime("%H:%M:%S")
    with _log_lock:
        sys.stdout.write(f"{stamp} renderer-chromium {message}\n")
        sys.stdout.flush()


def _inflight_add(delta: int) -> int:
    global _inflight
    with _inflight_lock:
        _inflight += delta
        return _inflight


def _one_line(text: str, fallback: str) -> str:
    lines = text.strip().splitlines()
    return lines[0] if lines else fallback


def _env_int(name: str, default: int) -> int:
    try:
        return int(os.environ.get(name, str(default)))
    except ValueError:
        return default


def _flag(name: str, default: bool) -> bool:
    raw = os.environ.get(name)
    if raw is None:
        return default
    return raw.strip().lower() not in ("false", "0", "off", "")


def _is_ip_literal(host: str) -> bool:
    try:
        ipaddress.ip_address(host)
        return True
    except ValueError:
        return False


def reject_target(url: str) -> str | None:
    """Return a short reason when the target must not be fetched, else None.

    Resolved addresses are checked, not the host string: a public looking name can point at
    10/8. The check and Chromium's own lookup are separate, so this narrows the exposure
    rather than closing it - the container has no route to the private ranges either.
    """
    try:
        parsed = urllib.parse.urlparse(url)
    except ValueError:  # malformed bracketed host and friends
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

    # IP literals are checked as-is, without a resolver round trip: deterministic for
    # mapped forms like ::ffff:127.0.0.1 and unaffected by resolver behaviour.
    try:
        ipaddress.ip_address(host)
        addresses = [host]
    except ValueError:
        try:
            infos = socket.getaddrinfo(host, port, type=socket.SOCK_STREAM)
        except socket.gaierror:
            # An unresolvable target is not in the 400 list: let the render attempt run and
            # Chromium's own lookup turn it into a 502 (net::ERR_NAME_NOT_RESOLVED).
            return None
        addresses = [info[4][0].split("%", 1)[0] for info in infos]

    for address in addresses:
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


def disallowed_by_robots(parsed) -> bool:
    """Refuse the record only when a Disallow rule matching the path applies to us."""
    robots_url = f"{parsed.scheme}://{parsed.netloc}/robots.txt"
    try:
        request = urllib.request.Request(robots_url, headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(request, timeout=3) as response:
            body = response.read(64 * 1024).decode("utf-8", "replace")
    except Exception:
        return False  # no robots.txt, or unreachable: do not block the page

    applies = False
    for line in body.splitlines():
        line = line.split("#", 1)[0].strip()
        if not line:
            continue
        field, _, value = line.partition(":")
        field, value = field.strip().lower(), value.strip()
        if field == "user-agent":
            agent = value.lower()
            applies = agent == "*" or USER_AGENT.lower() in agent
        elif field == "disallow" and applies and value:
            if (parsed.path or "/").startswith(value):
                return True
    return False


class RendererSlot:
    """A renderer thread with its own Playwright instance and persistent Chromium context."""

    def __init__(self, index: int) -> None:
        self.index = index
        self.jobs: queue.Queue = queue.Queue()
        self.thread = threading.Thread(target=self._run, daemon=True)
        self.thread.start()

    def _launch(self, playwright):
        """A persistent-context Chromium pinned to this slot's profile.

        Playwright rejects '--user-data-dir' as a launch() arg; launch_persistent_context()
        is its supported way to pin a profile, and it still starts Chromium with
        --user-data-dir on the command line - under /tmp, the only writable mount.
        """
        # One profile dir per slot: two Chromium instances must never share one.
        user_data_dir = (
            f"{os.environ.get('USER_DATA_DIR', '/tmp/chromium-userdata')}-{self.index}"
        )
        return playwright.chromium.launch_persistent_context(
            user_data_dir,
            headless=True,
            user_agent=USER_AGENT,
            args=[
                "--no-sandbox",              # no CAP_SYS_ADMIN in this container
                "--disable-dev-shm-usage",   # /dev/shm is small and read-only hosts dislike it
                "--disable-gpu",
            ],
        )

    def _run(self) -> None:
        # The Playwright driver is started once per slot thread and never stopped mid-life:
        # stopping it after a failure and starting sync_playwright() again on this same
        # thread dies with "Playwright Sync API inside the asyncio loop". Only the browser
        # (the persistent context) is dropped, on failure or when idle, and relaunched.
        playwright = None
        context = None
        idle_close_s = _env_int("RENDERER_IDLE_CLOSE_S", DEFAULT_IDLE_CLOSE_S)

        while not _shutdown.is_set():
            try:
                job = self.jobs.get(timeout=max(1, idle_close_s))
            except queue.Empty:
                # Idle: drop the browser, keep the thread so the next render starts fresh.
                try:
                    if context is not None:
                        context.close()
                except Exception:
                    pass
                context = None
                continue

            if job is None:
                break

            url, settle_ms, timeout_ms, max_bytes, reply = job
            status, detail, body = 502, "render failed", b""
            page = None
            started = time.time()
            busy = _inflight_add(1)
            _log(f"slot {self.index} render start inflight={busy} {url[:120]}")
            try:
                if playwright is None:
                    playwright = sync_playwright().start()
                if context is None:
                    context = self._launch(playwright)

                page = context.new_page()
                page.set_default_timeout(timeout_ms)
                page.goto(url, wait_until="domcontentloaded", timeout=timeout_ms)
                try:
                    page.wait_for_load_state("networkidle", timeout=settle_ms)
                except PlaywrightError:
                    pass  # a chatty page never goes idle; the settle wait below still applies
                page.wait_for_timeout(settle_ms)

                encoded = page.content().encode("utf-8")
                if len(encoded) > max_bytes:
                    encoded = encoded[:max_bytes].decode("utf-8", "ignore").encode("utf-8") + b"<!-- truncated -->"
                status, detail, body = 200, "", encoded
            except PlaywrightError as exc:
                # Assume this browser is broken: drop the context, keep the driver (see the
                # note in _run) so the next render can relaunch a fresh browser.
                status, detail = 502, f"render failed: {_one_line(str(exc), 'navigation failed')[:160]}"
                try:
                    if context is not None:
                        context.close()
                except Exception:
                    pass
                context = None
            except Exception as exc:
                status, detail = 502, f"render failed: {_one_line(str(exc), 'unexpected error')[:160]}"
            finally:
                try:
                    if page is not None:
                        page.close()
                except Exception:
                    pass

            busy = _inflight_add(-1)
            _log(f"slot {self.index} render done status={status} bytes={len(body)} "
                 f"ms={int((time.time() - started) * 1000)} inflight={busy}")
            reply.put((status, detail, body))

        try:
            if context is not None:
                context.close()
        except Exception:
            pass
        try:
            if playwright is not None:
                playwright.stop()
        except Exception:
            pass

    def submit(self, url: str, settle_ms: int, timeout_ms: int, max_bytes: int) -> queue.Queue:
        reply: queue.Queue = queue.Queue(maxsize=1)
        self.jobs.put((url, settle_ms, timeout_ms, max_bytes, reply))
        return reply

    def stop(self) -> None:
        self.jobs.put(None)


class Handler(BaseHTTPRequestHandler):
    server_version = "MagpieRendererChromium/1.0"
    sys_version = ""

    slots: queue.Queue = queue.Queue()

    def log_message(self, fmt, *args):
        _log(f"{self.address_string()} {fmt % args}")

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

        parsed = urllib.parse.urlparse(url)
        if _flag("RENDERER_OBEY_ROBOTS", False) and disallowed_by_robots(parsed):
            self._reply_text(HTTPStatus.BAD_REQUEST, "robots.txt disallows this path")
            return

        settle_ms = _env_int("RENDERER_SETTLE_MS", DEFAULT_SETTLE_MS)
        timeout_ms = _env_int("RENDERER_TIMEOUT_MS", DEFAULT_TIMEOUT_MS)
        max_bytes = _env_int("RENDERER_MAX_HTML_BYTES", DEFAULT_MAX_HTML_BYTES)

        try:
            slot = Handler.slots.get(timeout=timeout_ms / 1000.0)
        except queue.Empty:
            self._reply_text(HTTPStatus.BAD_GATEWAY,
                             f"all {Handler.slots.maxsize} renderer slots busy for {timeout_ms} ms")
            return

        reply = slot.submit(url, settle_ms, timeout_ms, max_bytes)
        # The slot's own Playwright deadlines cover navigation and the two settle waits; the
        # margin covers launch, page.content() and closes. Past it the slot is wedged: give
        # up and swap in a fresh one rather than handing the browser to the next request.
        try:
            status, detail, body = reply.get(timeout=(timeout_ms + 2 * settle_ms + 10000) / 1000.0)
            Handler.slots.put(slot)
        except queue.Empty:
            # Replace the wedged slot rather than handing it to the next request.
            slot.stop()
            Handler.slots.put(RendererSlot(next(_slot_ids)))
            status, detail, body = 502, f"render timed out after {timeout_ms} ms", b""

        if status == 200:
            self._reply(HTTPStatus.OK, body, "text/html; charset=utf-8")
        else:
            self._reply_text(status, detail)

    def do_HEAD(self) -> None:
        # _reply omits the body for HEAD; only the headers go out.
        self.do_GET()


def main() -> None:
    count = max(1, _env_int("RENDERER_MAX_CONCURRENCY", DEFAULT_MAX_CONCURRENCY))
    Handler.slots = queue.Queue(maxsize=count)
    slots = [RendererSlot(next(_slot_ids)) for _ in range(count)]
    for slot in slots:
        Handler.slots.put(slot)

    httpd = ThreadingHTTPServer(ADDRESS, Handler)
    httpd.daemon_threads = True
    _log(f"listening on {ADDRESS[0]}:{ADDRESS[1]} "
         f"({count} slots, obey_robots={_flag('RENDERER_OBEY_ROBOTS', False)})")

    try:
        httpd.serve_forever()
    finally:
        _shutdown.set()
        httpd.server_close()
        for slot in slots:
            slot.stop()


if __name__ == "__main__":
    main()
