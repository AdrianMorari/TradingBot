# DigitalOcean App Platform migration

## Deployment shape

Use one paid Web Service with the combined image in
`deploy/Dockerfile.app-platform`, plus a production Managed PostgreSQL database.
The .NET process serves the built React assets, REST API and SignalR on port 8080.
There is no second frontend host or cross-origin API configuration in this setup.
App Platform supplies HTTPS and a generated `*.ondigitalocean.app` address.

Keep `instance_count: 1`: notification checkpoints are not a distributed job queue.
Do not configure scale-to-zero or replace this service with a Static Site/Job.

Official references:
- [App specification](https://docs.digitalocean.com/products/app-platform/reference/app-spec/)
- [Persistent storage](https://docs.digitalocean.com/products/app-platform/how-to/store-data/)
- [Database bindings](https://docs.digitalocean.com/products/app-platform/how-to/manage-databases/)

## What is ready and what is not

Implemented: optional PostgreSQL provider, SQLite-only legacy upgrade guard,
transaction-scoped PostgreSQL locking for paper-account/risk writes, offline
import tool, combined container, same-origin UI routing, and optional owner access.
Local development still defaults to SQLite and does not require login.

The template enables HTTP Basic owner access. Browsers prompt for the configured
username/password before loading the site. This protects pages, API and SignalR;
`GET /health` is public. Use it only through HTTPS outside isolated local tests.
This is single-owner access, not multi-account authentication, password recovery,
or a logout/session system. Change the secret and redeploy to rotate credentials.
The app fails startup if the enabled gate has missing/short/placeholder credentials.

The PostgreSQL schema is created for a new database at startup. Existing PostgreSQL
schemas are not automatically upgraded: versioned schema migrations remain future
work. Database restoration, production alerts and actual cloud behavior must be
verified before calling a cloud deployment operational.

Local verification completed: 55 backend regression/configuration tests, three
PostgreSQL integration tests (concurrent risk enforcement, import/identity
preservation, rollback on occupied destination), and 21 frontend tests passed.
The combined production image built and passed authenticated HTTP routing and
SignalR checks. Chrome checks at 1440px and 390px confirmed owner access, assets,
page loading and live notifications. This is not a DigitalOcean deployment test.

## DigitalOcean setup

1. Create a production Managed PostgreSQL cluster in the same region as the app.
   Review the database and web service prices in the console before purchasing.
   An App Platform development database is not the production target here.
2. Commit and push the prepared code when you are ready. The files must exist in
   the selected GitHub branch before App Platform can build them.
3. In your project, choose App Platform > Create App and connect
   `AdrianMorari/TradingBot`, branch `main`.
4. Configure the component as a Web Service with source directory `/`, Dockerfile
   `deploy/Dockerfile.app-platform`, HTTP port `8080`, one instance, and health
   check path `/health`. The Dockerfile supplies build and run commands; do not
   enter `npm run dev` or `dotnet run` as the production command.
5. Alternatively import the template `.do/app.yaml`. Replace
   `REPLACE_WITH_YOUR_POSTGRES_CLUSTER_NAME` with the existing cluster name. Attach
   the database as component `db` so its binding variables resolve. Check the
   instance size/region availability in the console before confirming.
6. Set `Access__Password` as an encrypted **runtime** secret to a unique random
   password of at least 16 characters. Default username is `owner`. Never commit
   the real value in the YAML template. Set `Cors__Origins__0` to `${APP_URL}`.
7. Use the database bindings from the template (`Database__Host`, `Port`, `Name`,
   `Username`, `Password`) and set `Database__Provider=Postgres`. They are runtime
   values, not build-time secrets. Restrict database trusted sources to the app
   and any temporary migration client. TLS is required by default; for explicit
   CA/hostname verification configure `ConnectionStrings__Default` with
   `SSL Mode=VerifyFull;Root Certificate=...` and remove the individual host
   bindings after provisioning the CA certificate at runtime.
8. Leave `Telegram__Enabled=false` during initial deployment and data import.
   Automatic deploy-on-push is disabled in the template for controlled cutover.
9. Review the complete resource list and costs, then deploy. Check build/runtime
   logs, public `/health`, owner login, page refresh on `/strategies`, and live
   notification connection status.

No domain purchase is required. The generated URL remains the entry point for
that app; deleting and recreating the app can change it. The hosting service is
independent of your computer, but no single-instance deployment guarantees zero
downtime during restarts or outages.

## Choose fresh data or preserve local history

Fresh data: skip importing and let the cloud app create a new paper account.
This does not erase your local SQLite file.

Preserve history: import **before visiting account/settings endpoints or enabling
workers**. The importer only accepts an empty destination. Stop the cloud service
and old local API/Telegram worker during the final copy; otherwise rows or
checkpoints can change underneath the import. Back up both databases first.

The source must already have the current SQLite schema. The importer opens it
read-only, copies all ten entity tables in batches, normalizes timestamp offsets
to UTC, preserves IDs and checkpoints, verifies row counts, and resets PostgreSQL
identity sequences. Inserts commit in one destination transaction. Failed imports
roll back inserted rows; schema creation and sequence changes can remain. Do not
point it at an occupied production database.

Set these environment variables locally without putting credentials in Git or
command-line arguments (use your shell's hidden prompt or secret manager):

- `MIGRATION_SQLITE_PATH`: absolute path to the stopped SQLite database/backup.
- `MIGRATION_POSTGRES_CONNECTION`: Npgsql-format destination connection string,
  including host, database, username, password, and SSL mode. A PostgreSQL URL
  beginning `postgresql://` is not an Npgsql connection string.

Then run from the repository root:

```bash
dotnet run --project tools/TradingBot.Migrate
```

The destination connection may need a temporary database trusted-source rule for
your public IP. Remove that rule after importing. This command deliberately does
not edit the local database, stop services, or delete existing cloud rows for you.

After import, restart the cloud service and verify balances, positions, trade
counts and saved risk settings. Keep the SQLite backup for rollback. Do not run
both copies of the bot during cutover. Configure Telegram runtime secrets and
enable alerts only after checking account history. Disable alerts during rolling
deployments until dedicated worker ownership is implemented; one instance at
steady state does not exclude brief old/new process overlap during deployment.

## Repeatable local verification

The isolated test stack uses test-only passwords and fresh container storage:

```bash
docker compose -f deploy/compose.app-platform-test.yaml up -d --build
```

Open http://localhost:8181 with username `owner` and password
`local-browser-test-only-password`. Never use these credentials in DigitalOcean.
The PostgreSQL integration suite creates/drops uniquely named test databases.
Set `TEST_POSTGRES_CONNECTION` to the local test PostgreSQL connection on port
55432, username `postgres`, password `local-integration-test-only`, database
`postgres`, then run:

```bash
dotnet test tests/TradingBot.PostgresTests
```

Stop the test stack afterward:

```bash
docker compose -f deploy/compose.app-platform-test.yaml down
```

Only use this integration suite with a disposable database server. The production
database role should not have permission to create arbitrary databases.
