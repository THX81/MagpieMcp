# Changelog

All notable changes to this project are documented in this file. The format is
based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versioning
follows [SemVer](https://semver.org/). Each release is one commit that bumps
`<Version>` in `MagpieMcp.Api.csproj`, moves the entries below into a dated
section, and carries a `vX.Y.Z` git tag.

## [2.0.0] - 2027-01-02

First versioned release. Major bump: the tool schemas, configuration format and
Docker topology all changed from the unversioned state.

### Added

- `web_fetch_js` tool: renders a page with JavaScript before extraction, backed
  by an opt-in renderer container. Two engines are available as Docker Compose
  profiles — Lightpanda (default, ~512 MB) and Chromium (~1 GB) — both reachable
  as `renderer` on the `renderers` network, so switching engines means starting
  a different profile; the application itself is engine-agnostic.
- `web_search` optional arguments: `page` (1-based), `results` (1–25) and
  `time_range` (`day`, `week`, `month`, `year`). Results are de-duplicated by
  URL and each line shows the host, contributing engines and publish date.
- Tool parameters are described in configuration (`Parameters` with full .NET
  type names); one generic class builds the schemas and handles the calls.
  Misconfiguration fails at startup; bad arguments are rejected with a reason.
- URL templates gain `{name}`, `{&name}` and `{&sent=as}` placeholders, plus a
  `ClientName` step setting to select an HTTP client with a longer timeout for
  rendering.
- `.env` support: the SearXNG secret moved out of the committed settings file
  (which now holds a placeholder); the API host port is configurable via
  `MCP_API_PORT`; `.env.example` is the committed template.
- `CHANGELOG.md` (this file).

### Changed

- MCP client addresses live in `appsettings.json` (container names, used by
  Docker) and `appsettings.Development.json` (localhost, used by `dotnet run`
  and the tests); Docker no longer overrides tool settings by index.
- Search results page header reports page, shown count and duplicates; result
  lines carry host, engines and date instead of a raw score.
- README restructured around a Quick Start command table.

### Fixed

- The Docker override of the search address used a settings path that no longer
  existed, silently ignored since June 2026.
- Outbound fetches now refuse hosts that resolve to private/loopback/link-local
  or otherwise non-public addresses (including IPv4-mapped IPv6 and dotless
  Docker service names), and follow up to 5 redirects themselves, re-checking
  every hop. Unresolvable hosts are not blocked, so the fetch reports the real
  error.
- Tool errors reach the MCP client with their reason instead of a generic
  failure message; an explicit `null` argument counts as "not sent".
- A cancellation-token parameter was moved back to the last position in the
  tool-service signatures.
- Package upgrades: ModelContextProtocol 2.4.1, AngleSharp, SmartReader,
  ReverseMarkdown (with the API changes those required).

## [Unreleased]

