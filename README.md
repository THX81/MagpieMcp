# MagpieMcp

A web search and web fetch MCP (Model Context Protocol) server built with .NET 10, using SearXNG for web search functionality.

## Overview

MagpieMcp is a Model Context Protocol (MCP) server that provides web search and content fetching capabilities through a secure, isolated environment. It uses SearXNG as the search backend, offering privacy-focused web search with configurable settings.

## Quick Start

Copy `.env.example` to `.env` and set `SEARXNG_SECRET` to any long random string (`openssl rand -hex 32`), then:

| Task | Command |
|---|---|
| Full stack | `docker compose up -d --build` |
| + JS renderer (Lightpanda) | `docker compose --profile lightpanda up -d --build` |
| + JS renderer (Chromium) | `docker compose --profile chromium up -d --build` |
| SearXNG only, for debugging | `./run_searxng_compose.sh` |
| Validate compose files | `./run_config_compose.sh` |
| Run locally (needs SearXNG up first: `./run_searxng_compose.sh`) | `dotnet run --project MagpieMcp.Api` |
| Tests (SearXNG up for search tests) | `dotnet test --project MagpieMcp.Api.Tests` |

Ports and IP addresses can be changed based on your preferences (`MCP_API_PORT` in `.env`).

## Features

- **MCP Server** for AI assistants: web search (SearXNG) and content fetching
- **JS rendering** opt-in via Lightpanda or Chromium
- **Configurable tool pipeline** with per-step services
- **Hardened containers**: read-only, capability-dropped, network-isolated

## Architecture

```
┌─────────────┐
│   AI Client │
└──────┬──────┘
       │ MCP Request
       ↓
┌─────────────┐
│  MagpieMcp  │
│   (API)     │
└──────┬──────┘
       │ HTTP
       ↓
┌─────────────┐
│  SearXNG    │
│ (Search)    │
└─────────────┘

┌─────────────┐
│  MagpieMcp  │ ── renderers network ──> renderer-lightpanda / renderer-chromium
└─────────────┘   (opt-in profiles)      (JS rendering, outbound internet only)
```

## Prerequisites

- Docker (for containerized deployment)
- .NET 10 SDK (for local development)

## Installation

### What runs

`docker compose up -d --build` starts **mcp-api** (the MCP server, port 5066) and **searxng** (search backend, internal only). `.env` setup is in Quick Start; `MCP_API_PORT` there changes the host port.

### Optional JS renderers

Behind Docker Compose profiles, so the default `docker compose up` does not start them (commands in Quick Start). Both expose the same internal contract to `mcp-api` only - `GET /render?url=<encoded page url>` returns the rendered HTML, `GET /healthz` is the readiness check, and a page failure comes back as a non-2xx with a one-line reason. They sit on the `renderers` network, never on `mcp-internal`, so a renderer cannot reach SearXNG. With the dev override they are also published on `127.0.0.1:8081` (Lightpanda) and `127.0.0.1:8082` (Chromium) so local runs can reach them.

Each wrapper refuses targets that resolve to private/loopback/link-local/unique-local addresses, and refuses dotless host names (`mcp-api`, `searxng`), so it will not fetch the stack it runs in. Their settings: `RENDERER_SETTLE_MS` (3000), `RENDERER_TIMEOUT_MS` (45000), `RENDERER_MAX_HTML_BYTES` (2000000), `RENDERER_OBEY_ROBOTS` (false - `web_fetch` ignores robots.txt too, so turning this on makes a page work on one tool and fail on the other), and for Chromium only `RENDERER_MAX_CONCURRENCY` (2) and `RENDERER_IDLE_CLOSE_S` (60). Note: redirects a page performs itself (JavaScript / meta-refresh) happen inside the browser and are not covered by the URL checks; the wrappers' initial target check is the boundary.

> **`docker-compose.override.yml` is for local development only.** Docker Compose loads it
> automatically alongside `docker-compose.yml`, and it publishes SearXNG on `127.0.0.1:8080`
> (loopback only, not every interface) so you can hit it from a browser while debugging.
> Production/topology checks use the base file alone (`docker compose -f docker-compose.yml up`),
> where SearXNG stays reachable only from `mcp-api` on the internal network.

### Local Development

`dotnet run` starts in the Development environment, so tool addresses come from `appsettings.Development.json` (localhost) instead of the container names in `appsettings.json`. `dotnet restore`/`dotnet build` run implicitly; no extra steps.

## Configuration

### MCP Client Configuration

Configure your MCP client (e.g., Claude Desktop) to connect to MagpieMcp:

```json
{
  "mcpServers": {
    "magpiemcp": {
      "type": "http",
      "url": "http://localhost:5066"
    }
  }
}
```

### Tool Configuration

The server provides three tools. Addresses live in `appsettings.json` (container names, used by Docker) and `appsettings.Development.json` (localhost addresses, used by `dotnet run` and the tests):

| Tool | Path | Use it when |
|---|---|---|
| `web_search` | SearXNG | Web search. Optional `page`, `results` (at most 25) and `time_range` (`day`, `week`, `month`, `year`) arguments. |
| `web_fetch` | HTTP GET, then sanitize/readability/markdown | Static pages. Fastest. |
| `web_fetch_js` | A page renderer (runs JavaScript), then the same post-processing | `web_fetch` returned too little because the page needs JavaScript. |

There is one JavaScript tool. It sends the page to `renderer` on the `renderers` network, and both renderers answer to that name, so which engine runs it depends only on which profile you started (see "Optional JS renderers" above). The application itself does not know the engines. Without a renderer running, `web_fetch_js` returns an error when called; the other tools are not affected. It gets a 60 s budget; everything after the fetch is the same as `web_fetch`.

All three run the same pipeline shape and share the service types below:

**Supported Service Types:**
- **OnlyExternalUrlService**: Validates external URLs; blocks private/internal addresses, dotless host names (Docker service names such as `mcp-api` or `searxng`) and unsafe schemes
- **HttpService**: Makes HTTP requests to URLs (supports UrlTemplate and Headers configuration)
- **HtmlSanitizationService**: Sanitizes HTML content
- **HtmlReadabilityExtractionService**: Extracts readable content from HTML
- **HtmlToMarkdownService**: Converts HTML to Markdown format
- **SearXngJsonToMarkdownService**: Processes SearXNG JSON search results into Markdown
- **InjectionSanitizationService**: Sanitizes against prompt injection attacks

**HttpService Configuration Parameters:**
- **UrlTemplate**: Template for constructing HTTP requests. Placeholders:
  - `{0}` / `{url}` - the input inserted verbatim (required for `web_fetch`, which passes a URL through untouched)
  - `{query}` - the input percent-encoded, for use as a query-string value (`q={query}`)
  - `{name}` - a declared argument by name; an error when it was not sent (use `{&name}` for optional arguments)
  - `{&name}` - a declared argument as a whole query segment; nothing when it was not sent
  - `{&sent=as}` - the same, when the query parameter is named differently from the argument

  Example: `"UrlTemplate": "http://searxng:8080/search?q={query}&format=json{&pageno=page}{&time_range}"` - for the input `lightpanda browser` the request is `http://searxng:8080/search?q=lightpanda%20browser&format=json`, and with `page=2` and `time_range=week` it is `http://searxng:8080/search?q=lightpanda%20browser&format=json&pageno=2&time_range=week`.
- **Headers**: Dictionary of HTTP headers to include in requests
- **ClientName**: `"default"` (10 s timeout, used by `web_search` and `web_fetch`) or `"render"` (60 s timeout, used by `web_fetch_js`, because a JS page legitimately takes longer)

**Tool parameters:** `"Parameters"` lists the optional arguments a tool accepts next to the mandatory `input`. Each entry has a `Name`, a `Description` and a full `Type` name (`System.Int32`, `System.String`, `System.Boolean`, or an enum such as `MagpieMcp.Api.Models.Configuration.TimeRange`). The type decides what the MCP client sees in the schema and how an incoming value is converted. An unknown type name is a startup error; a call with an argument the tool did not declare, or a value that does not convert, is rejected with a reason. An empty list means `input` only.

**SearXngJsonToMarkdownService Configuration Parameters:**
- **ResultsCount**: Results returned when the caller does not ask (default 10)
- **MaxResultsCount**: Ceiling on a caller-requested count (default 25; SearXNG has no count parameter, so this can only reduce what page N yields)
- **IncludePublishedDate** / **IncludeEngines**: add the date and contributing engines to each result line (both default true)

Note: Other services in the pipeline do not require configuration parameters - they operate with default behavior based on their function.


**web_search**: Performs web searches using the configured backend
```json
{
  "Name": "web_search",
  "Parameters": [
    { "Name": "page", "Type": "System.Int32", "Description": "1-based page of results" },
    { "Name": "results", "Type": "System.Int32", "Description": "Maximum number of results to return (at most 25)" },
    { "Name": "time_range", "Type": "MagpieMcp.Api.Models.Configuration.TimeRange", "Description": "Only results from this recent period" }
  ],
  "PreProcessSteps": [
    {
      "ServiceType": "HttpService",
      "UrlTemplate": "http://searxng:8080/search?q={query}&format=json{&pageno=page}{&time_range}"
    }
  ],
  "PostProcessSteps": [
    {
      "ServiceType": "SearXngJsonToMarkdownService",
      "ResultsCount": 10,
      "MaxResultsCount": 25
    },
    {
      "ServiceType": "InjectionSanitizationService"
    }
  ]
}
```

**web_fetch**: Fetches web content with security validation and processing
```json
{
  "Name": "web_fetch",
  "PreProcessSteps": [
    {
      "ServiceType": "OnlyExternalUrlService"
    },
    {
      "ServiceType": "HttpService",
      "UrlTemplate": "{0}"
    }
  ],
  "PostProcessSteps": [
    {
      "ServiceType": "HtmlSanitizationService"
    },
    {
      "ServiceType": "HtmlReadabilityExtractionService"
    },
    {
      "ServiceType": "HtmlToMarkdownService"
    },
    {
      "ServiceType": "InjectionSanitizationService"
    }
  ]
}
```

### SearXNG Settings

Edit `searxng/settings.yml` to customize search behaviour. Keep the `formats: json` line — without it the search tool gets no results. The secret comes from `.env` via the `SEARXNG_SECRET` variable; the file itself holds only a placeholder.

## Security Features

The Docker configuration includes several security measures:

- **Read-only filesystem**: `/app` and `/etc` mounted as read-only
- **Non-root user**: Runs as non-root user
- **Capability dropping**: `cap_drop: ALL`
- **No new privileges**: `security_opt: no-new-privileges:true`
- **Resource limits**: CPU and memory constraints
- **Network separation**: mcp-api and SearXNG talk on their own network, renderers on another; a renderer cannot reach SearXNG
- **Outbound URL checks**: fetches resolve host names to addresses and refuse private/loopback/link-local ones; redirects are followed and re-checked per hop (up to 5). An unresolvable host is not blocked, so the fetch reports the real error. Page-internal redirects (JavaScript / meta-refresh) are not seen by these checks — the renderers' own initial check is the boundary there.

## Development

### Project Structure

```
MagpieMcp/
├── MagpieMcp.Api/           # Main API project
├── MagpieMcp.Api.Tests/     # Test project
├── searxng/                 # SearXNG configuration
├── docker-compose.yml       # Docker services
├── Dockerfile               # Build configuration
└── .mcp.json               # MCP client configuration
```

The modular architecture uses a pipeline of tool services:
- **Tool Services**: Configurable processing steps (URL validation, HTTP fetching, HTML sanitization, etc.)
- **Configuration**: Tools defined with pre- and post-processing steps
- **Service Composition**: Each tool can have multiple processing stages using different service types

### Running Tests

```bash
dotnet test --project MagpieMcp.Api.Tests
```

The test suite includes:
- **Integration tests** for the modular tool services pipeline
- **Search integration tests** for web search functionality

## Running Scripts

The `run_*.sh` helpers wrap the compose commands from Quick Start (`run_full_compose.sh` starts the full stack, the others are listed there).

