# DigitalOcean Droplet: SQLite and Docker Compose

This is the preferred low-cost setup for this single-owner test bot. No managed
PostgreSQL database, App Platform subscription or Vercel deployment is required.
One .NET container serves React, REST and SignalR and runs the Telegram worker.
SQLite stays in the `trading-data` Docker volume. The combined image uses
`deploy/Dockerfile.web` and supports both database providers.
`compose.droplet.yaml` explicitly selects SQLite.

## Create the Droplet

- Ubuntu 24.04 LTS, Basic/Regular, 1 vCPU and 1 GB RAM for initial light use.
  Prefer 2 GB for frequent backtests or server-side builds. Monitor memory;
  database size alone does not determine application memory usage.
- Choose a nearby region, for example Frankfurt, and SSH key authentication.
- Add a DigitalOcean Cloud Firewall: SSH (TCP 22) from your IP; for public HTTPS,
  TCP 80 and 443 from visitors. Keep 5000, 5173 and 8080 closed publicly.
- Install Docker Engine and its Compose plugin using the official Ubuntu guide.
  Enable Docker at boot. Docker access is effectively root access; use a trusted
  deployment user. Keep OS security updates enabled.

References: [Droplet setup](https://docs.digitalocean.com/products/droplets/getting-started/recommended-droplet-setup/),
[Docker on Ubuntu](https://docs.docker.com/engine/install/ubuntu/),
[Caddy HTTPS](https://caddyserver.com/docs/automatic-https).

## Configure on the server

Clone into `/opt/TradingBot` using your GitHub access. For a private repository,
prefer a read-only deploy key; never put an access token in the clone URL.
From the checkout:

```bash
cp .env.droplet.example .env.droplet
chmod 600 .env.droplet
```

Edit `.env.droplet` on the server:

- Set `OWNER_PASSWORD` to a unique random password of at least 16 characters.
  `openssl rand -hex 24` produces a password safe for dotenv syntax.
- Keep `OWNER_USERNAME=owner` or choose a username without a colon.
- Initially leave `APP_ORIGIN=http://localhost:8080` and `LOCAL_PORT=8080`.
- Leave Telegram disabled until the old backend has stopped and its database
  has been transferred, or until you choose a fresh account.

Owner access protects pages, assets, API and SignalR. Only `GET /health` is public.
Use HTTPS or SSH for credentials outside local testing. Real secrets belong in
`.env.droplet`, ignored by Git and Docker. Do not publish the output of
`docker compose config` or container environments; use `config --quiet`.

## Build on your computer (recommended for 1 GB)

Use a Linux/amd64 image for an Intel/AMD Droplet. On a matching Linux computer:

```bash
docker build -f deploy/Dockerfile.web -t tradingbot:local .
docker image save tradingbot:local | gzip > tradingbot.image.tar.gz
scp tradingbot.image.tar.gz user@DROPLET_IP:/tmp/
```

On ARM, use Docker Buildx with `--platform linux/amd64 --load` instead of the build
command above. On the Droplet, load the image:

```bash
gunzip -c /tmp/tradingbot.image.tar.gz | docker image load
```

Use versioned image tags for later releases and set `TRADINGBOT_IMAGE` in
`.env.droplet` to the loaded tag. Pull the matching source revision so Compose,
maintenance scripts and image belong to the same release. Keep a previous image
tag for rollback. The image contains no database or Telegram credentials.

Alternatively build on a server with enough free memory:

```bash
docker compose --env-file .env.droplet -f compose.droplet.yaml build app
```

## Start privately

```bash
docker compose --env-file .env.droplet -f compose.droplet.yaml config --quiet
docker compose --env-file .env.droplet -f compose.droplet.yaml up -d --no-build app
curl --fail --retry 10 --retry-all-errors --retry-delay 2 http://localhost:8080/health
```

From your computer:

```bash
ssh -N -L 8080:127.0.0.1:8080 user@DROPLET_IP
```

Open http://localhost:8080 and enter the owner credentials. Your computer only
needs to be on to use this tunnel, not for the bot to keep running. The
`unless-stopped` policy restarts the app after failure or Docker reboot;
intentional `stop` remains stopped until started again.

## Transfer existing SQLite data (optional)

Make a consistent portable SQLite snapshot on the old computer:

```bash
python3 scripts/droplet-db.py backup --database src/TradingBot.Api/tradingbot.db --directory backups
```

This uses SQLite's backup API and includes committed WAL data. Never copy only
the main `.db` file while the app is writing. Create `/opt/TradingBot/backups/`
on the Droplet and transfer the printed `.sqlite` snapshot there over SSH.
Backups contain private application data; restrict permissions. Stop the old
backend before the final cutover snapshot so its worker cannot advance
checkpoints or send alerts after the copy.

On the Droplet, restore using only the filename:

```bash
bash scripts/droplet-db.sh restore tradingbot-TIMESTAMP-ID.sqlite
docker compose --env-file .env.droplet -f compose.droplet.yaml up -d --no-build app
```

The wrapper stops the writer before restoring and leaves it stopped on completion
or failure. The tool validates integrity, saves a pre-restore backup if data
exists, restores through SQLite's backup API and sets ownership for the app user.
Backups are never automatically overwritten or deleted. Do not run a second
container/process against this volume during restore. Verify balances, history
and risk settings before enabling Telegram.

## Public HTTPS and a direct link

A Droplet gives an IP, not an `ondigitalocean.app` address. Use a DNS hostname you
control (a domain/subdomain or a hostname from a DNS provider). Point its A record
at the public IPv4. Only set an AAAA record if IPv6 is configured. Set in the env file:

```dotenv
APP_DOMAIN=bot.yourdomain.com
APP_ORIGIN=https://bot.yourdomain.com
```

Enable the HTTPS proxy:

```bash
docker compose --env-file .env.droplet -f compose.droplet.yaml --profile https up -d --no-build
```

Caddy obtains/renews certificates, redirects HTTP to HTTPS and proxies WebSockets.
Certificates persist in dedicated volumes. DNS must resolve correctly and ports
80/443 must be reachable. Open `https://bot.yourdomain.com`, enter credentials,
and verify direct page refreshes and the live connection. Do not send credentials
to plain public `http://DROPLET_IP`.

For a public IP without a domain, use the IP-specific configuration instead:

```dotenv
APP_DOMAIN=YOUR_PUBLIC_IP
APP_ORIGIN=https://YOUR_PUBLIC_IP
CADDY_CONFIG=deploy/Caddyfile.ip
```

Start with the same HTTPS-profile command. This explicitly requests a Let's
Encrypt `shortlived` certificate for the IP and lets Caddy automate renewal.
Ports 80/443 must be publicly reachable. Verify the certificate with ordinary
browser/curl trust checks; do not bypass certificate verification for login.
See [Let's Encrypt IP certificates](https://letsencrypt.org/2026/01/15/6day-and-ip-general-availability).

## Telegram

Set `Telegram__Enabled=true`, `Telegram__BotToken` and `Telegram__ChatId` in
`.env.droplet`, then recreate `app` with the same `up -d --no-build` command.
The local `.env.telegram` is not loaded automatically. Keep exactly one enabled
bot instance. Host downtime can miss alerts beyond the catch-up window;
single-instance hosting is not a zero-downtime guarantee.

## Backups and recovery

Create an online consistent snapshot:

```bash
bash scripts/droplet-db.sh backup
```

Snapshots appear in `backups/` on the host. For daily backups with the checkout at
`/opt/TradingBot` (adjust unit files for other paths):

```bash
sudo cp deploy/systemd/tradingbot-backup.* /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now tradingbot-backup.timer
sudo systemctl start tradingbot-backup.service
sudo systemctl status tradingbot-backup.service
```

Review `systemctl list-timers` and `journalctl -u tradingbot-backup`. Backups are
not automatically pruned: monitor disk usage and keep an off-server copy. A local
backup does not protect against losing the Droplet. Rehearse restore in a separate
test deployment before relying on the schedule.

Never use `docker compose down -v` for updates: it deletes SQLite and certificates.
Ordinary `down` retains volumes. Keep the Compose project name stable or Docker
will select a different, initially empty volume.

## Updates and rollback

1. Back up and copy the snapshot off-server.
2. Load the next versioned image and pull the matching source revision.
3. Set `TRADINGBOT_IMAGE` to the new tag.
4. Run `up -d --no-build` (with `--profile https` for public deployment).
5. Check health, owner login, data and live notifications.

Rollback: select the previous image and compatible source revision, then run the
same `up` command. Restore a pre-update snapshot only if a schema change requires
it; restoring discards data created after that snapshot. Disable Telegram during
rollback rehearsals to avoid duplicate alerts from old checkpoints.

Monitor `docker stats`, `df -h`, logs and an external `/health` uptime check.
Upgrade RAM if backtests cause memory pressure. Updates, backups and recovery
remain your responsibility. No cloud resources are created by this repository.

## Preparation checks completed

The combined SQLite image built and ran in an isolated Docker deployment.
Owner access, frontend routes, SignalR negotiation and settings writes passed.
An online backup was taken, the test setting changed, and the backup restored
with the wrapper. After restart the earlier setting was recovered and the
non-root app could write the restored database. All five Python script tests
passed, including the live-WAL and corrupt-restore cases. Compose, shell and
Caddy configuration checks passed. The disposable test stack was stopped.
The backup timer has not been installed on a server, and public DNS/certificate
issuance and actual 1 GB memory usage still need verification on the Droplet.
