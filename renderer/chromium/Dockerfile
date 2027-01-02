FROM mcr.microsoft.com/playwright/python:v1.66.0-noble

# The base image ships the browsers (PLAYWRIGHT_BROWSERS_PATH=/ms-playwright,
# chromium-1259) and all OS dependencies, but NOT the Python package: its build
# installs the wheel into a throwaway venv only to run `playwright install
# --with-deps`, then deletes that venv. Install the matching wheel here; `pip
# install` never downloads browsers, so the preinstalled chromium-1259 build is
# used as-is. The image removed /usr/lib/python3.12/EXTERNALLY-MANAGED, so plain
# pip works.
RUN pip install --no-cache-dir playwright==1.66.0

WORKDIR /app
COPY server.py /app/server.py

# pwuser (uid/gid 1001, home /home/pwuser) ships with the base image.
USER pwuser

# Every write lands on the tmpfs /tmp: per-slot browser profiles under
# USER_DATA_DIR, XDG caches and config that Chromium and fontconfig touch.
ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright \
    USER_DATA_DIR=/tmp/chromium-userdata \
    XDG_CACHE_HOME=/tmp/xdg-cache \
    XDG_CONFIG_HOME=/tmp/xdg-config \
    XDG_DATA_HOME=/tmp/xdg-data

EXPOSE 8080

ENTRYPOINT ["python3", "/app/server.py"]
