# TradingBot

A local research app for crypto market analysis, strategy comparison, historical backtests, and simulated paper trading. The backend uses .NET 10, EF Core, SQLite, and SignalR. The frontend uses React, TypeScript, Vite, Glisse, React Router, and Lightweight Charts.

Execution is **paper only**. Binance's public market-data-only service
(`data-api.binance.vision`) powers charts by default; private account/trading
configuration defaults to testnet. The application does not submit real exchange
orders, including when `BINANCE_ENABLE_REAL_TRADING` is set. Market data does not
require API keys.

## Start development

Prerequisites: .NET 10 SDK and Node.js 24 LTS (`frontend/.nvmrc`; minimum Node 22.12). .NET 8 is no longer supported; see [Microsoft's support policy](https://dotnet.microsoft.com/en-us/platform/support/policy). Current Vite versions require a newer Node runtime; see [Vite's setup guide](https://vite.dev/guide/).

From the repository root:

```bash
cd frontend
npm ci
cd ..
./scripts/dev.sh
```

Open **http://localhost:5173**. Development API documentation is at **http://localhost:5000/swagger** and liveness at **http://localhost:5000/health**. Ctrl+C stops both services. The script also recognizes the optional runtimes installed for this workspace at `/tmp/tradingbot-tools/node_modules/node/bin` and `/tmp/tradingbot-dotnet`. Those temporary installations may be removed by the host; install the prerequisites normally for lasting use.

To run the services separately:

```bash
DOTNET_CLI_HOME=/tmp dotnet run --project src/TradingBot.Api --urls http://localhost:5000
```

```bash
cd frontend
npm run dev
```

The development server binds to loopback and proxies `/api` and `/hubs` to the API. `TRADINGBOT_API_URL` overrides the proxy target when using a different backend port. Vite fails if its port is occupied rather than silently choosing another port.

## Configuration and data

The API reads defaults from `src/TradingBot.Api/appsettings.json`. Override configuration with standard .NET environment variables, such as `ConnectionStrings__Default` or `PaperTrading__FeePercent`.

| Variable | Default | Purpose |
| --- | --- | --- |
| `BINANCE_USE_TESTNET` | `true` | Private Binance trading/account configuration; execution remains simulated |
| `BINANCE_MARKET_DATA_USE_TESTNET` | `false` | Choose testnet instead of public mainnet prices |
| `BINANCE_API_KEY`, `BINANCE_API_SECRET` | empty | Optional private credentials; never returned by the API |
| `ConnectionStrings__Default` | `Data Source=tradingbot.db` | SQLite connection string, relative to the API content directory |
| `Cors__Origins__0` | `http://localhost:5173` | First allowed browser origin; a second default allows `127.0.0.1:5173` |

Development credentials can also use `dotnet user-secrets set 'Binance:ApiKey' '...' --project src/TradingBot.Api` and `Binance:ApiSecret`. This requires the Development environment. Environment variables above take precedence.

Risk settings edited in **Settings** persist in SQLite and apply to the next new buy. Defaults: 1% price risk per trade, three position lots, 3% daily realized loss limit, 2:1 reward/risk. Emergency stop blocks buys while allowing exits. Position sizing uses available cash and caps each buy's notional at 25% of that cash. Quantities are rounded down to eight decimals. Explicit oversized requests are rejected rather than silently resized.

Back up SQLite before upgrades. Startup creates a fresh database or performs an additive upgrade on the existing starter schema, preserving account and trade history. The new `PaperPositions.EntryFeeRemaining` column tracks entry fees through partial closes. Legacy open-position entry fees are estimated at the configured fee rate because the old schema did not retain that allocation. Historical trade records are not rewritten. The upgrade is transactional and safe to run repeatedly. It is a compatibility upgrade for this schema, not a general EF migration framework.

A pre-refactor source and data snapshot for this workspace is stored under `.refactor-backups/`, excluded from source control. SQLite files, credentials, build output, and dependencies are also excluded.

## Deployment and roadmap

For this small bot, the recommended low-cost path is a
[Droplet with Docker Compose and SQLite](docs/DEPLOYMENT.md), using
`compose.droplet.yaml`. It includes owner access, optional public HTTPS,
persistent storage and backup/restore commands. No managed database is required.
[App Platform](docs/APP_PLATFORM.md) remains an optional PostgreSQL-based
alternative, not a prerequisite for keeping the bot online.

See the [refactoring and feature roadmap](docs/REFACTORING_PLAN.md) for implemented
cleanup, remaining operational work, and future chart/strategy improvements.

The active source is React-only. Historical Vue archives are ignored backups,
not application code. Swagger is enabled only in Development.

## Feature behavior

- **Dashboard and Analysis:** one market snapshot supplies candles, aligned indicators, ticker, and a trend signal. Visible pages refresh every 30 seconds. Superseded responses cannot overwrite a newly selected pair. Explicit strategy evaluations also arrive through SignalR. Connection status reflects the notification channel, not exchange WebSocket availability.
- **Indicators:** EMA 9/21/50/200, SMA, Wilder RSI 14, MACD 12/26/9, Bollinger 20/2, ATR 14, cumulative window VWAP, volume MA, and stochastic RSI. Unavailable warmup values are null. Flat RSI is neutral (50). Indicator timestamps align with candle opens. Chart arrows and Telegram share the confirmed EMA crossover detector. Full trading strategies are evaluated separately.
- **Strategies:** trend following, mean reversion, and breakout. Evaluation uses closed candles, persists explicit results, and rejects unknown strategy names. Strategy comparison and paper-order drafts remain available.
- **Backtesting:** optionally specify dates in your local time; the UI sends UTC. Historical requests paginate up to 10,000 trading candles plus 220 warmup candles. Without a start date, the latest 1,000 candles before the end date are used. Strategies see only the preceding closed history and execute at the following candle's open. Both entry and exit include fees and directional slippage. All remaining positions close at the final candle's close. The equity curve begins at initial cash; drawdown includes the first trade. Profit factor is null when there are no losing trades. The UI displays the actual data period, equity curve, and completed trades.
- **Paper trading:** manual reference prices with configured directional slippage and fees. Zero quantity automatically sizes buys or sells all lots for the symbol. Sells consume lots in FIFO order, including proportional entry fees. Orders and resets use immediate SQLite transactions to prevent concurrent overspending and limit bypasses. Account equity uses current ticker prices. Daily realized PnL rolls over at UTC midnight. Stop losses and take-profit prices are stored references; **exits are manual**, with no automatic stop/target execution.
- **Settings:** validates and persists risk changes with an audit record. API responses expose whether credentials exist, never their contents.
- **Background persistence:** periodically inserts new BTCUSDT hourly candles and refreshes unfinished candles. Errors are logged; cancellation is handled cleanly. This data cache is not the backtest history source.

## Telegram notifications (BTC only)

The app can send outgoing notifications for **BTCUSDT, 15-minute candles, confirmed chart arrows**. No OpenAI API key is needed. It has no Telegram conversation handler, command listener, or trading commands.

1. Create a bot through [@BotFather](https://t.me/BotFather) with `/newbot`.
2. For your channel, add the bot as an administrator with **Post Messages** permission, then publish a temporary channel post. For a private chat instead, open the bot and send `/start` once. A private channel invite URL is not a Bot API destination; the script discovers its numeric ID (usually beginning `-100`).
3. Run `python3 scripts/configure-telegram.py`. It prompts for the token without echoing it, optionally discovers channel/private chat IDs from recent channel posts, bot membership changes, or your setup message, and asks you to choose the destination ID. Discovery is a one-time setup operation, not a runtime message listener.
4. Restart `./scripts/dev.sh`. It loads `.env.telegram`, which is excluded from Git and saved with owner-only permissions. Keep the backend running to receive alerts; the browser may be closed. Do not paste credentials into this conversation.

Settings shows enabled/configured status, pair, interval, and strategies without exposing the bot token or chat ID. With a separate launcher, source `.env.telegram` before starting the API, or set `Telegram__Enabled=true`, `Telegram__BotToken`, and `Telegram__ChatId` through environment variables/.NET user secrets instead. Configuration is read at startup. Remove or override the local environment file to disable alerts on the next restart.

The worker polls every 30 seconds and uses the same server-side arrow calculation as the chart. A green arrow requires EMA 9 crossing above EMA 21, RSI at least 48, and nonnegative MACD histogram. A red arrow requires EMA 9 crossing below EMA 21, RSI at most 52, and nonpositive MACD histogram. Unavailable RSI/MACD values use the chart's existing neutral defaults; unavailable EMA values do not produce arrows. Only closed candles produce chart arrows or alerts. The dashboard opens on 15m by default; charts on other intervals do not generate Telegram messages. Chart axis and crosshair times use the browser’s local timezone, which is labelled beside the chart. Candles and arrows are positioned at the candle start; the Recent Arrows table also shows the confirmation boundary, when the candle has closed and an alert becomes eligible. For example, a 04:15 UTC candle is 06:15–06:30 in Chisinau in winter, so its alert is sent after 06:30 local time. Telegram’s own displayed timestamp is delivery time on the receiving device.

The dashboard’s main signal and latest-arrow card follow chart markers, rather than the separate full-strategy evaluation. The monitor calculates indicators on the same feed (including the forming candle), and the shared detector excludes unfinished candles from arrows. Each new arrow is delivered once per candle, whether it follows a Buy, Sell, or quiet candle. Remaining below EMA 50, high RSI, and other full-strategy exit rules do not generate Telegram alerts. The first observation establishes a baseline without replaying old arrows. Candle checkpoints persist in SQLite across restarts, using a separate namespace from the former strategy-state alerts. Backtests, manual evaluations, and page refreshes do not trigger Telegram messages.

Messages use two lines: `🟢 ⬆️ BUY — BTCUSDT` or `🔴 ⬇️ SELL — BTCUSDT`, followed by `Timeframe: 15 minutes`. Green arrows use BUY and red arrows use SELL. Strategy Exit actions are rejected by the Telegram sender. There are no images, price/details, or test labels in automatic alerts. Invalid/stale feeds are skipped. Failed sends retry on later polls, respecting Telegram rate-limit delays. Checkpoints advance after successful sends; an interrupted/ambiguous send can exceptionally produce a duplicate. This is a single-instance worker, not an exactly-once delivery queue. After a short outage, new arrows are processed in candle order with a maximum age of 30 minutes. Older arrows are skipped. HTTP logging is disabled for the Telegram client because the Bot API places tokens in request URLs; delivery errors are sanitized.

Optional startup setting: `Telegram__PollSeconds` (10–300). The pair, timeframe, and alert source stay fixed at BTCUSDT/15m/EMA chart arrows. Alerts do not place orders.

Telegram setup and message delivery follow the [official Bot API](https://core.telegram.org/bots/api#sendmessage).

## React and Glisse interface

All six pages use React and [Glisse](https://glisse.kelvinzhang.com/docs/installation). Glisse supplies the Liquid Glass sidebar, toolbar, buttons, fields, select controls, switches, segmented interval picker, dialogs, and metric surfaces. Trading charts remain in Lightweight Charts, and tables/date inputs retain their native semantics where Glisse does not supply a replacement.

The interface uses Glisse's documented `--lg-*` theme tokens and dark appearance, with a same-origin SVG backdrop marked for refraction. DM Sans and Manrope are served locally with their open-source font licenses. Business APIs, paper accounting, saved settings, SQLite data, and the Telegram worker are unchanged. New React hooks retain request race protection, periodic visible-page refresh, and SignalR reconnection/cleanup. Resetting the paper account now uses an accessible Glisse confirmation dialog.

Vite uses the React plugin; `npm run build` runs TypeScript and bundles lazy-loaded pages, with React and Glisse in separate chunks. Tests use React Testing Library and Vitest. The previous Vue frontend is preserved in `.refactor-backups/frontend-before-react-glisse.tar.gz`.

## Verify

```bash
DOTNET_CLI_HOME=/tmp dotnet test TradingBot.sln
cd frontend
npm run build
npm test
npm audit
```

The local Telegram configuration wizard is checked with `python3 -m unittest discover -s scripts/tests -v` from the repository root.

The November refactor recorded 53 backend tests, 19 frontend tests, ten browser/API integration tests, and three Telegram setup tests. These are historical results; rerun the checks above for the current checkout. Rerun dependency audits when updating packages.

Browser tests run isolated backend/frontend instances on ports 5001/5174 with a separate temporary SQLite database. Build the backend first. Browser market responses are deterministic fixtures; accounting and settings calls use the actual isolated API.

```bash
cd frontend
npx playwright install chromium
npm run test:e2e
```

Optional `PLAYWRIGHT_BROWSERS_PATH` selects a browser cache; `TRADINGBOT_DOTNET` selects a particular runtime host. A .NET test runner may need permission to open a local communication socket in sandboxed environments.

## Audit and refactor, November 2026

The audit covered all API routes, domain/application/infrastructure code, six UI pages, chart rendering, SignalR lifecycle, dependency versions, persistence, accounting, and tests. The refactor:

- Separates placeholder `Class1` files and combined services into named source files.
- Moves to .NET 10 and updated frontend tooling; removes unused UI-framework and Axios dependencies.
- Fixes ineffective settings updates, wrong-side stops, upward quantity rounding, stale equity and daily PnL, missing entry fees, single-lot sell behavior, and nontransactional orders/resets.
- Removes same-candle backtest fills, repeated indicator calculation, missing initial drawdown, incorrect no-loss profit factor, and unclosed final positions.
- Adds historical pagination, clear range limits, request validation, sanitized errors with trace IDs, consistent string enums across HTTP/SignalR, cached market requests, disposed HTTP responses, bounded retries, and best-effort notifications after commits.
- Fixes chart timestamp alignment and container resizing, stale UI response races, invalid saved order drafts, error/loading states, form labels, keyboard operation of strategy cards, mobile viewport metadata, and page connection lifecycle.
- Adds regression coverage for calculations, partial/FIFO closes, settings, UTC rollover, concurrent orders, legacy schema upgrade, upstream request handling, stale frontend requests, and browser feature flows.

### Practical limits

This is a single-user app with an optional HTTP Basic owner gate (`Access__Enabled`,
`Access__Username`, `Access__Password`). The App Platform template enables it;
local development leaves it disabled. It has no multi-account isolation or session
management. Use HTTPS for owner access outside local tests. Cross-origin browser
mutations are blocked, but CORS is not authentication. Swagger is enabled only in
Development. See the App Platform guide for remaining operational requirements.

Paper fills use user-entered prices and simplified fees/slippage. There is no order book, exchange filter enforcement, automatic stop execution, liquidation model, or order idempotency key. A timed-out order may have committed: refresh history before resubmitting. Equity is a current quote snapshot, not a streamed valuation, and fails explicitly if required quotes are unavailable. Max equity is updated on account snapshots and fills.

Backtests are research simulations with fixed 25% cash allocation, a single long position, candle-level fills, and no risk-manager or intrabar stop model. The strategy engine does not claim profitability. There is no exchange WebSocket candle stream; SignalR carries application events. Public multi-user hosting remains future work.
