# DigitalOcean deployment preparation

For the generated HTTPS URL and managed hosting path, use the newer
[App Platform migration guide](APP_PLATFORM.md). The Droplet instructions below
remain available for the original Docker/SQLite alternative.

## Initial target

One Linux Droplet running Docker Engine and Docker Compose. Both frontend and API
run on this machine, with a single SQLite writer and Telegram worker. No Vercel
deployment is needed for this topology. This configuration is a private staging
deployment, not a public authenticated service.

Reference: [DigitalOcean SSH access](https://docs.digitalocean.com/products/droplets/how-to/connect-with-ssh/)
and [Docker volumes](https://docs.docker.com/engine/storage/volumes/).

## Run locally or on the Droplet

From a checkout with Docker and Compose installed:

```bash
cp .env.example .env
docker compose config --quiet
docker compose up -d --build
curl --fail http://localhost:8080/health
docker compose logs --tail=50
```

Open http://localhost:8080 locally. For a remote Droplet, keep port 8080 private
and run this on your computer (replace the user and IP with your SSH details):

```bash
ssh -N -L 8080:127.0.0.1:8080 user@DROPLET_IP
```

Then open http://localhost:8080 on your computer. The API has no published host
port. Nginx forwards `/api`, `/hubs` and `/health` within the Compose network;
client-side pages fall back to `index.html`. Keep the SSH tunnel port at 8080
unless you also update `APP_ORIGIN` in `.env` and recreate the API container.

For Telegram, set `Telegram__Enabled`, `Telegram__BotToken`, and
`Telegram__ChatId` in `.env` on the server. Compose does not automatically load
the development `.env.telegram` file. Restrict `.env` permissions to its owner.
Do not run a second copy of the Telegram worker against the same account during
migration; stop the old backend before enabling the new worker.

## Data and updates

The named `trading-data` volume contains `/data/tradingbot.db` and its SQLite
sidecars. A new server starts with an empty paper account. Existing local data
is never silently copied into an image. Moving existing data requires a consistent
backup and stopping the old writer before migration.

Updates:

```bash
git pull --ff-only
docker compose up -d --build
curl --fail http://localhost:8080/health
```

Take a consistent backup before updating. `docker compose down` stops containers
while retaining the volume. Do not use `docker compose down -v` for normal updates:
it deletes the data volume. Container restart policies recover exited processes
and start them after Docker restarts; they are not an uptime guarantee or a
replacement for monitoring and backups.

## Separately hosted frontend (optional)

For Vercel, Root Directory is `frontend`, framework Vite, build `npm run build`,
output `dist`. Set the build-time variable `VITE_BACKEND_URL` to the backend's
public HTTPS origin, without `/api`, for example `https://api.example.com`.
Redeploy after changing it. REST and SignalR both use that origin. Leave the
variable empty for same-origin Docker and Vite development.

Set `Cors__Origins__0` on the API to the frontend's exact HTTPS origin. Localhost
on a visitor's browser cannot reach the server on your computer. A public backend
also requires authentication and HTTPS; the checked-in Compose configuration
deliberately binds only to loopback pending that work.

The HTTP Basic owner gate in the App Platform setup is verified for same-origin
hosting. Do not mix that setup with a separate Vercel frontend without designing
and testing cross-origin authentication for both REST and SignalR first.

## Public launch gate

Finish Phase 2 in [the roadmap](REFACTORING_PLAN.md) before publishing ports or
connecting Vercel to a public backend: authentication including SignalR, HTTPS,
backup/restore rehearsal, domain/origin configuration, CI, and monitoring.
No cloud resources are created by the files in this repository.
