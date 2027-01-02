# Stage 1: pick up the lightpanda binary (verified: /bin/lightpanda, ELF x86-64,
# dynamically linked against libm + libc only - both ship in python:3.13-slim).
FROM lightpanda/browser:1.0.9 AS browser

# Stage 2: final image
FROM python:3.13-slim

# uid/gid 1000 are free in the base image; compose runs this container with
# --user 1000:1000, read_only, cap_drop ALL and tmpfs /tmp.
RUN groupadd --system --gid 1000 lightpanda && \
    useradd --system --uid 1000 --gid 1000 lightpanda

# COPY preserves the source mode (0755); no chmod layer needed.
COPY --from=browser /bin/lightpanda /usr/local/bin/lightpanda

# ca-certificates already ships in python:3.13-slim (HTTPS works without an apt layer).

COPY server.py /usr/local/bin/server.py

# Telemetry off by default so a bare `docker run` behaves like the compose service
# (which sets the same variable) and never writes outside /tmp.
ENV LIGHTPANDA_DISABLE_TELEMETRY=true
# lightpanda creates a data dir under $HOME; on the read-only rootfs that logs a
# ReadOnlyFileSystem warning per fetch. Point $HOME at the /tmp tmpfs instead.
ENV HOME=/tmp

USER lightpanda

EXPOSE 8080

CMD ["python", "-u", "/usr/local/bin/server.py"]
