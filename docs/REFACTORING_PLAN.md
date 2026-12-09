# Refactoring and product roadmap

## Supported setup

One repository, a React/TypeScript frontend, and a .NET API using SQLite.
Development runs through `scripts/dev.sh`; deployment uses
`compose.droplet.yaml` and `deploy/Dockerfile.web` on one Droplet.
The deployed API also runs the sole Telegram worker. Caddy handles HTTPS.
Keep database files, credentials, snapshots and generated output out of Git.

Keep changes small and preserve paper-trading behavior, account history and
notification checkpoints. Database/schema changes require a backup and an
upgrade test using existing SQLite data.

## Completed

- React-only active frontend, shared REST/SignalR URL resolution, port 5173.
- Single full-stack deployment image, non-root API user, persistent SQLite volume.
- Owner access covering pages, API and SignalR; Swagger restricted to Development.
- Caddy HTTPS for a hostname or public IP, with persisted certificates.
- Consistent SQLite backup/restore tooling and a daily backup timer.
- Public market-data-only Binance endpoint; paper execution remains simulated.
- Removed unused database-provider selection, import tooling and alternate cloud
  deployment definitions. There is one maintained database and deployment path.

## Next: Reliability

- Add CI for backend tests, frontend build/tests, browser flows and image build.
- Automate a deployment smoke check: health, authenticated page, API snapshot and
  live-notification negotiation. Verify rollback using the previous image tag.
- Copy backups off-server, monitor backup failures and disk space, and periodically
  rehearse restore using a separate deployment with Telegram disabled.
- Add external health/certificate-expiry monitoring and explicit outage reporting.
- Add order idempotency so a timeout/retry cannot duplicate a paper fill.

## Later: Maintainability

- Extract stateful order-draft and strategy-evaluation workflows from page
  components where this enables meaningful independent tests.
- Separate chart lifecycle, background rendering and formatting while preserving
  zoom, scroll, resizing and pair/timeframe switching.
- Adopt versioned SQLite schema migrations when the next schema change needs them;
  retain a tested upgrade path for existing databases.
- Replace the simple owner gate with sessions only when logout, account recovery
  or additional users become an actual requirement.

## Later: Product features

- Chart diagnostics distinguishing ongoing EMA trend state from confirmed
  crossover arrows, including RSI/MACD filters and candle-close status.
- Support/resistance zones from confirmed swings, with strength evidence and
  break/retest states, tested without future-candle look-ahead.
- Compare strategy conditions using the same closed market snapshot.
- Out-of-sample backtest comparisons with explicit fill, fee and sizing assumptions.
- Optional paper stop/target monitoring after restart, duplicate-execution and
  stale-data behavior are specified and tested.

Keep chart markers and Telegram on their shared detector. Signal-rule changes
require explicit review and regression tests. Real exchange execution is outside
this roadmap.
