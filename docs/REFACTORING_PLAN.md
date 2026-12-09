# Refactoring and product roadmap

## Direction

Hosting decision: prefer one small Droplet with SQLite for the current bot.
`compose.droplet.yaml` supplies a combined service, owner access, optional Caddy
HTTPS and backup tooling. PostgreSQL/App Platform support remains optional.

Keep one repository, a React/TypeScript frontend, and the existing .NET
Domain/Application/Infrastructure/API boundaries. Preserve paper-trading behavior,
SQLite history, and Telegram checkpoints. Refactor in small independently verified
changes rather than replacing working services.

## Phase 1: Repository and deployment groundwork (implemented)

- Remove the empty, unused `PaperTrading.vue` file. There are no tracked Vue
  components or Vue dependencies in the active application. Ignored historical
  archives under `.refactor-backups/` are not application source and are retained.
- Standardize Vite, API origin defaults, startup output, and documentation on 5173.
- Share backend URL resolution between REST and SignalR. Default to same-origin;
  support `VITE_BACKEND_URL` for a separately hosted frontend.
- Add production multi-stage Docker builds and a same-origin Nginx proxy with
  WebSocket forwarding, SPA fallback, bounded logs, and container restart policies.
- Persist SQLite in a named volume; exclude secrets, archives, and local database
  files from Docker contexts. Run the API as the image's unprivileged app user.
- Disable Swagger outside Development.

Validation: frontend typecheck/build and tests, backend tests, Compose validation,
and container smoke checks where the environment permits. See the implementation
handoff for checks actually run; configuration alone does not prove deployment.

Phase 1 verification: frontend typecheck and production build passed, 21 frontend
tests and 53 backend tests passed, and both Docker images built successfully.
An isolated Compose stack passed page deep links, API requests, SignalR
negotiation, and settings persistence after API container recreation. The test
stack was then stopped. No DigitalOcean deployment or public-access test was run.

## Phase 2: Before public DigitalOcean access (next)

App Platform preparation is now implemented separately from the Droplet setup:
see [the migration guide](APP_PLATFORM.md). PostgreSQL support, offline SQLite
import, the single-service image, and an optional HTTP Basic owner gate are in
place. Account-based login/session management, operational backups/restore,
cloud deployment verification, CI and worker leadership remain outstanding.

- Add single-user authentication covering API reads/writes and SignalR. Choose
  cookie/session behavior and CSRF protection together; test unauthorized HTTP
  requests and hub negotiation. CORS is not authentication.
- Add HTTPS and a domain through a reverse proxy; configure trusted forwarded
  headers explicitly. Keep the internal API and database off public ports.
- Create repeatable SQLite-consistent backup/restore commands; rehearse restoring
  a backup, including account history and Telegram checkpoints. Use SQLite backup
  support or stop the sole writer; do not copy a live WAL database file alone.
- Automate CI: frontend build/tests, backend tests, browser flows, image builds.
- Add health monitoring, a deployment smoke check, rollback instructions, and
  secret provisioning outside Git. Do not automatically deploy from this phase.

Exit criteria: authenticated HTTPS access, successful restart with retained data,
verified restore, and passing checks on the actual server. Run only one API/worker
instance until database concurrency and notification ownership are redesigned.

## Phase 3: Maintainability

- Extract stateful order draft and strategy evaluation workflows from page
  components when they can be covered independently; retain current UI behavior.
- Separate chart lifecycle, trend-overlay rendering, and display formatting.
  Preserve zoom/scroll and verify resize, empty data, and pair/timeframe switches.
- Replace additive startup schema upgrades with versioned EF migrations, with a
  tested upgrade path from existing SQLite databases before changing schemas.
- Add order idempotency so retrying after a timeout cannot duplicate a fill.
- Consider PostgreSQL only when multiple instances/users require it; do not add
  a database migration to the first single-instance server deployment by default.

## Phase 4: Product improvements

- Chart diagnostics: distinguish EMA trend state from confirmed crossover events;
  show RSI/MACD confirmation and candle-close status for a selected candle. Keep
  chart markers and Telegram on their shared detector; changing signal rules
  requires regression tests and an explicit product decision.
- Support/resistance: confirmed swing highs/lows, clustered price zones, strength
  evidence, and break/retest states. Validate without future-candle look-ahead.
- Strategy comparisons: expose condition-level results on the same closed market
  snapshot rather than independent, potentially inconsistent requests.
- Backtests: out-of-sample comparison and explicit assumptions about fills, fees,
  position sizing, and optional stop execution.
- Paper trading: optional automatic stop/target monitoring only after restart,
  duplicate-execution, and stale-market-data behavior is specified and tested.

No phase enables real exchange execution. That requires a separate design.
