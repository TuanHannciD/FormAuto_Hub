# DEPLOYMENT_GUIDE — FormAuto Hub Production Deployment

**Last updated:** 2026-12-21 | **Phase:** Production CI/CD foundation

## Contents

- [Current server connection](#current-server-connection)
- [Architecture overview](#architecture-overview)
- [Prerequisites](#prerequisites)
- [Quick start (first-time deploy)](#quick-start-first-time-deploy)
  - [1. Prepare the repository on the VPS](#1-prepare-the-repository-on-the-vps)
  - [2. Create runtime secrets on the VPS](#2-create-runtime-secrets-on-the-vps)
  - [3. Generate the deploy SSH key on Windows/local](#3-generate-the-deploy-ssh-key-on-windowslocal)
  - [4. Install the public key on the VPS](#4-install-the-public-key-on-the-vps)
  - [5. Log in to GHCR on the VPS](#5-log-in-to-ghcr-on-the-vps)
  - [6. Fill GitHub Actions settings](#6-fill-github-actions-settings)
  - [7. Deploy](#7-deploy)
- [Production directory layout](#production-directory-layout)
- [Deploying updates](#deploying-updates)
- [Data Protection key persistence](#data-protection-key-persistence)
- [Health checks](#health-checks)
- [Logs](#logs)
- [Troubleshooting](#troubleshooting)
  - [GitHub Actions reports `ssh: handshake failed`](#github-actions-reports-ssh-handshake-failed)
  - [GitHub Actions reports missing production setting](#github-actions-reports-missing-production-setting)
  - [VPS cannot pull GHCR image](#vps-cannot-pull-ghcr-image)
  - [API is unhealthy](#api-is-unhealthy)
  - [API reports `The key {...} was not found in the key ring`](#api-reports-the-key--was-not-found-in-the-key-ring)
  - [Web cannot call API](#web-cannot-call-api)
  - [Port already in use](#port-already-in-use)
- [Rollback](#rollback)

## Current server connection

The current FormAuto Hub VPS address is `123.26.196.169`, confirmed by the user on 2026-12-18. Read-only access was verified using SSH user `deploy` on port `1122`. Local diagnostics resolve the existing Windows variables `CASHBACK_VPS_HOST`, `CASHBACK_VPS_USER`, `CASHBACK_VPS_SSH_PORT`, and `CASHBACK_VPS_SSH_KEY`; these legacy names are retained. Use `.agents/skills/formauto-server-debugger/SKILL.md` for bounded production reads.

The latest explicit user-confirmed endpoint takes precedence over stale local environment values. Report any mismatch and use a session-only host override as shown in the skill; do not silently change persisted Windows settings. This confirmation date does not indicate when the IP changed.

The first-time setup examples below use the documentation-only address `203.0.113.10`; substitute the configured host and SSH port for real commands. GitHub Environment `production` must separately have `DEPLOY_HOST=123.26.196.169` and `DEPLOY_PORT=1122`. Editing this document or a Windows variable does not update GitHub settings. Verify `DEPLOY_SSH_FINGERPRINT` for the new endpoint before deployment; do not disable host verification.

Ordinary diagnostics do not read secrets. Explicit application-configuration recovery to local uses `.agents/skills/formauto-server-debugger/references/LOCAL_CONFIGURATION_RECOVERY.md`. Keep production SQL/JWT/deploy credentials separate from local runtime, and never commit recovered secrets. See `ENVIRONMENT_SETUP.md` for local destinations and validation boundaries.

## Architecture overview

```text
Internet
  |
  v
nginx / reverse proxy :80/:443 on the VPS
  |---> 127.0.0.1:3000 -> formauto-web:3000  (Next.js standalone)
  |
  `---> 127.0.0.1:5100 -> formauto-api:8080  (ASP.NET Core .NET 9)
                                  |
                                  v
                         formauto-sql:1433 (SQL Server 2025 CU7)
                                  |
                                  v
                         Docker volume: formauto-sql-data

formauto-api
  `---> Docker volume: formauto-data-protection-keys
```

Application services bind to `127.0.0.1` on the host. Public traffic goes through the reverse proxy. SQL Server also binds only to localhost host port `1433`; it is not public.

The API persists its ASP.NET Core Data Protection key ring in `formauto-data-protection-keys`. The database stores encrypted provider secrets, while this separate volume stores the keys required to decrypt them after an API container replacement.

### Data Protection storage migration verification (2026-11-08)

The VPS Docker data root was moved to `/home/docker`. The production API still uses the same logical named volume, `formauto_hub_formauto-data-protection-keys`, mounted at `/var/lib/formautohub/data-protection-keys`; its current Docker volume mountpoint is `/home/docker/volumes/formauto_hub_formauto-data-protection-keys/_data`. Keep the logical volume name and container path stable across releases. Do not hard-code the host mountpoint in Compose or application configuration; it is derived from Docker's data root.

Post-migration verification on the production VPS found two `key-*.xml` files in the mounted key ring, each owned by `root:root` with mode `0600`. The API health endpoint returned `Healthy`, and the bounded API log review found no Data Protection key-ring or decryption failure. This verifies mount visibility and runtime health; it does not expose key contents or prove every encrypted record has been exercised.

Production does not build source on the VPS. GitHub Actions builds API/Web images, pushes them to GHCR with the full commit SHA tag, then SSHes into the VPS and pulls that exact release.

## Prerequisites

| Requirement | Recommended | Check |
|---|---|---|
| Ubuntu | 24.04+ | `lsb_release -a` |
| Docker Engine | 27+ | `docker --version` |
| Docker Compose | v2 plugin | `docker compose version` |
| Git | any | `git --version` |
| curl | any | `curl --version` |
| nginx | if self-managing reverse proxy | `nginx -v` |
| SSH user | `deploy` | `whoami` |

Domains should point to the VPS:

- Web: `https://formautohub.<domain>`
- API: `https://api-formautohub.<domain>`

## Quick start (first-time deploy)

### 1. Prepare the repository on the VPS

Run on the VPS:

```bash
sudo adduser deploy --disabled-password
sudo usermod -aG docker deploy
sudo mkdir -p /home/deploy/FormAuto_Hub
sudo chown -R deploy:deploy /home/deploy/FormAuto_Hub

sudo -iu deploy
cd /home/deploy/FormAuto_Hub
git clone https://github.com/<owner>/FormAuto_Hub.git .
```

If the repository already exists, just verify it:

```bash
cd /home/deploy/FormAuto_Hub
git remote -v
docker compose version
```

### 2. Create runtime secrets on the VPS

Run on the VPS:

```bash
sudo mkdir -p /etc/formauto
sudo nano /etc/formauto/sql.env
sudo nano /etc/formauto/api.env
sudo chown root:root /etc/formauto/sql.env /etc/formauto/api.env
sudo chmod 600 /etc/formauto/sql.env /etc/formauto/api.env
```

`/etc/formauto/sql.env`:

```env
ACCEPT_EULA=Y
MSSQL_SA_PASSWORD=<strong-sql-password>
MSSQL_PID=Express
```

`/etc/formauto/api.env`:

```env
ConnectionStrings__DefaultConnection=Server=formauto-sql,1433;Database=FormAutoHub;User Id=sa;Password=<same-sql-password>;TrustServerCertificate=True;Encrypt=True;

Auth__Issuer=FormAutoHub
Auth__Audience=FormAutoHub
Auth__SigningKey=<random-secret>
Auth__GoogleClientId=<google-client-id>
Auth__GoogleOAuthClientId=<google-oauth-client-id>
Auth__GoogleOAuthClientSecret=<google-oauth-client-secret>

AI__ProviderAdapter=OpenAICompatible
AI__RequestTimeoutSeconds=300
AI__BatchSize=10
AI__MaxParallelBatches=5
```

Generate `Auth__SigningKey`:

```bash
openssl rand -base64 48
```

### 3. Generate the deploy SSH key on Windows/local

Run in PowerShell on the administrator machine, not on the VPS:

```powershell
New-Item -ItemType Directory -Force ~/.ssh
Test-Path ~/.ssh/formauto_github_actions
ssh-keygen -t ed25519 -C "github-actions-formauto-production" -f ~/.ssh/formauto_github_actions
```

If `Test-Path` returns `True`, the key file already exists. Do not overwrite it unless you are sure; choose another name. When prompted for a passphrase, press Enter to leave it empty because the current workflow does not accept an SSH key passphrase.

This creates 2 files:

| File | Use |
|---|---|
| `formauto_github_actions` | Private key. Paste the complete content into the GitHub secret `DEPLOY_SSH_KEY`. |
| `formauto_github_actions.pub` | Public key. Install this on the VPS in `authorized_keys`. |

How to obtain `DEPLOY_SSH_KEY`:

```powershell
notepad ~/.ssh/formauto_github_actions
```

Copy the entire content in Notepad, from `-----BEGIN OPENSSH PRIVATE KEY-----` through `-----END OPENSSH PRIVATE KEY-----`. That complete text is the value for the GitHub secret `DEPLOY_SSH_KEY`.

### 4. Install the public key on the VPS

Assume the new VPS has example IP `203.0.113.10` and default SSH port `22`. For a real deployment, replace `203.0.113.10` with the VPS IP. If the VPS uses a different SSH port, replace `22` with that port.

Step 1 — open the public key on Windows/local:

```powershell
notepad ~/.ssh/formauto_github_actions.pub
```

Copy the full single line from the file. It starts with `ssh-ed25519`.

Step 2 — log in to the VPS as root/password for the first time:

```powershell
ssh root@203.0.113.10
```

If the VPS provider does not enable root SSH, open the provider console and log in with the user/password they provide.

Step 3 — create the `deploy` user on the VPS:

```bash
adduser deploy
usermod -aG sudo deploy
```

Step 4 — create `authorized_keys` for the `deploy` user:

```bash
mkdir -p /home/deploy/.ssh
nano /home/deploy/.ssh/authorized_keys
```

Paste the public key copied in step 1 into this file. The file only needs one line starting with `ssh-ed25519`. Save and exit nano.

Step 5 — fix owner and permissions on the VPS:

```bash
chown -R deploy:deploy /home/deploy/.ssh
chmod 700 /home/deploy/.ssh
chmod 600 /home/deploy/.ssh/authorized_keys
```

Step 6 — return to PowerShell on Windows/local and test the private key:

```powershell
ssh -i ~/.ssh/formauto_github_actions -p 22 -o IdentitiesOnly=yes deploy@203.0.113.10 "whoami"
```

Correct output:

```text
deploy
```

If it does not return `deploy`, fix SSH first. Do not paste the private key into GitHub while local SSH still fails.

### 5. Log in to GHCR on the VPS

If GHCR packages are private, create a GitHub classic token with `read:packages`, then run on the VPS as `deploy`:

```bash
printf 'GHCR token: '
read -s CR_PAT
echo
echo "$CR_PAT" | docker login ghcr.io -u '<github-user>' --password-stdin
unset CR_PAT
```

The GHCR token is not `DEPLOY_SSH_KEY`. It only lets Docker on the VPS pull private images.

### 6. Fill GitHub Actions settings

Go to GitHub repo -> Settings -> Environments -> create/select `production`.

Environment variables:

| Variable | Value |
|---|---|
| `DEPLOY_HOST` | VPS public IP or DNS |
| `DEPLOY_PORT` | SSH port, for example `1122` |
| `DEPLOY_USER` | `deploy` |
| `DEPLOY_PATH` | `/home/deploy/FormAuto_Hub` |
| `DEPLOY_SSH_FINGERPRINT` | Only the `SHA256:...` part of the SSH host fingerprint at the exact deploy IP/DNS and port |
| `PRODUCTION_URL` | `https://formautohub.<domain>` |

Environment secret:

| Secret | Value |
|---|---|
| `DEPLOY_SSH_KEY` | Complete private key content from `formauto_github_actions`, not the `.pub` file |

Get the host fingerprint from your Windows machine, not inside the VPS. Use the exact IP/DNS and SSH port configured in GitHub:

```powershell
ssh-keyscan -p 1122 203.0.113.10 > "$env:TEMP\formauto_host_key.txt"
ssh-keygen -lf "$env:TEMP\formauto_host_key.txt" -E sha256
```
Replace `203.0.113.10` and `1122` with the real server. If the output is `256 SHA256:... [203.0.113.10]:1122 (ED25519)`, paste only `SHA256:...`; do not paste `256`, host, port, or `(ED25519)`.
Go to GitHub repo -> Settings -> Secrets and variables -> Actions -> Variables.

Repository variables:

| Variable | Value |
|---|---|
| `NEXT_PUBLIC_API_BASE_URL` | `https://api-formautohub.<domain>` |
| `NEXT_PUBLIC_SITE_URL` | `https://formautohub.<domain>` |
| `NEXT_PUBLIC_GOOGLE_CLIENT_ID` | Google client id if used |
| `NEXT_PUBLIC_GOOGLE_OAUTH_CLIENT_ID` | Google OAuth client id if used |
| `NEXT_PUBLIC_GOOGLE_OAUTH_REDIRECT_URI` | `https://formautohub.<domain>/dashboard/nckh/callback` |

Do not create `apps/web/.env.production` on the VPS. `NEXT_PUBLIC_*` values are compiled into the Web image in GitHub Actions.

### 7. Deploy

After code is merged/pushed to `main`:

- CI runs API build/test, Web lint/build, and Docker build validation.
- The deploy workflow builds immutable images and SSHes into the VPS.
- The production environment may wait for a reviewer if protection is enabled.

Manual deploy: GitHub Actions -> `Release and Deploy Production` -> Run workflow -> enter a full commit SHA reachable from `main`.

## Production directory layout

```text
/home/deploy/FormAuto_Hub/
├── docker-compose.prod.yml       # Production Compose
├── Dockerfile.api                # API image
├── apps/web/Dockerfile           # Web image
├── scripts/deploy-production.sh  # Script GitHub Actions runs over SSH
├── sql/backups/                  # SQL backup mount if used
└── .deploy/
    ├── current-release           # Last successful deployed SHA
    └── docker-compose.prod.previous.yml

/etc/formauto/
├── api.env                       # API runtime secrets
└── sql.env                       # SQL Server env
```

## Deploying updates

```bash
git status
git push origin main
```

After CI passes, deployment runs automatically. Watch it in GitHub Actions.

View the current release on the VPS:

```bash
cat /home/deploy/FormAuto_Hub/.deploy/current-release
docker compose -f /home/deploy/FormAuto_Hub/docker-compose.prod.yml ps
```

The deploy script uses Compose from the exact release commit. Before replacing containers, it verifies volume mappings, tests decryption with the candidate API and writes an encrypted SQL and key-ring backup to the configured VPS backup directory. After replacing containers, the script checks API and web health and runs decryption again before writing `.deploy/current-release`.

On the current VPS, the workflow reads `.deploy/backup.env` under `DEPLOY_PATH` and writes archives to `/home/deploy/formauto-backups/predeploy/archives`. After one-time setup, `git push origin main` triggers CI and deployment without a running Windows machine or a per-release sudo prompt. Local VPS backups support recovery from deployment errors. Recovery from server or disk loss requires a separate off-server copy. See [backup setup and release evidence](tasks/FAH-PAYOS-001/INDEX.md).

## Data Protection key persistence

Production sets `DataProtection__KeysPath=/var/lib/formautohub/data-protection-keys` and mounts the named volume `formauto-data-protection-keys` at that path. Keep the API container content root (`/app`) and the configured key path unchanged across releases unless an approved key migration is performed. Do not introduce a new `SetApplicationName` value during this recovery because changing the Data Protection application discriminator can make existing ciphertext unreadable even when its key file is recovered.

Before the first deployment that introduces this volume:

1. Check whether the current API container or a secure backup still contains the existing Data Protection key ring.
2. Preserve and import that complete key ring into the persistent volume through an approved secret-handling runbook before replacing the container.
3. If the required old key no longer exists, deploy the persistent volume first, then re-enter affected AI/PayOS credentials and reconnect affected Google OAuth accounts.

The encrypted database values cannot be recovered from a database backup alone when the corresponding key ring is missing. Back up the database and Data Protection key ring as separate protected assets. Never commit key XML files, print their contents, or include them in ordinary application logs. The named volume provides durability, not key encryption at rest; restrict Docker/VPS access. Certificate- or external-KMS-based key-ring protection remains a separate security-hardening follow-up.

Read-only verification after deployment:

```bash
docker inspect --format='{{range .Mounts}}{{.Destination}} {{.Type}}{{println}}{{end}}' formauto_hub-formauto-api-1
docker exec formauto_hub-formauto-api-1 ls -1 /var/lib/formautohub/data-protection-keys
```

Expected: the mount includes `/var/lib/formautohub/data-protection-keys`, and the directory contains at least one `key-*.xml` file. Recreating the API container must retain the same usable key ring. Do not use `docker compose down -v` in the deployment workflow because it removes named volumes.

## Health checks

```bash
curl -i http://127.0.0.1:5100/health
curl -i http://127.0.0.1:3000/
docker compose -f /home/deploy/FormAuto_Hub/docker-compose.prod.yml ps
```

Expected: API returns `HTTP 200` with body `Healthy`, Web returns `HTTP 200`, and all three containers are healthy.

## Logs

```bash
cd /home/deploy/FormAuto_Hub

docker compose -f docker-compose.prod.yml logs --tail=120
docker compose -f docker-compose.prod.yml logs --tail=120 formauto-api
docker compose -f docker-compose.prod.yml logs --tail=120 formauto-web
docker compose -f docker-compose.prod.yml logs --tail=120 formauto-sql

docker compose -f docker-compose.prod.yml logs -f formauto-api
```

## Troubleshooting

### GitHub Actions reports `ssh: handshake failed`

Check in this order:

```powershell
ssh -i ~/.ssh/formauto_github_actions -p 22 -o IdentitiesOnly=yes deploy@203.0.113.10 "whoami"
```

If local SSH also fails:

- `DEPLOY_USER` is wrong.
- `DEPLOY_PORT` is wrong.
- The `.pub` key is not in `/home/deploy/.ssh/authorized_keys`.
- Permissions are wrong: `~/.ssh` must be `700`, `authorized_keys` must be `600`.
- The `.pub` file was pasted into GitHub secret instead of the private key.

### GitHub Actions reports missing production setting

Open Environment `production`, not only repository secrets. Verify:
- Environment variables contain `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_PATH`, `DEPLOY_SSH_FINGERPRINT`, `PRODUCTION_URL`.
- Environment secrets contain `DEPLOY_SSH_KEY`.

If it reports `DEPLOY_SSH_FINGERPRINT must be an SHA256 host-key fingerprint`, keep only the `SHA256:...` value; do not paste the hostname or `(ED25519)`.

If it reports `host key fingerprint mismatch`, collect all VPS fingerprints with `for f in /etc/ssh/ssh_host_ed25519_key.pub /etc/ssh/ssh_host_rsa_key.pub /etc/ssh/ssh_host_ecdsa_key.pub; do sudo ssh-keygen -lf "$f" -E sha256; done`, then update `DEPLOY_SSH_FINGERPRINT` with the `SHA256:...` part from each line; in practice `drone-ssh` may use `ECDSA` even when local SSH shows `ED25519`.

### VPS cannot pull GHCR image

Run on the VPS as `deploy`:
```bash
docker login ghcr.io -u '<github-user>'
docker pull ghcr.io/<owner>/formauto-hub-api:<sha>
```

If the package is private, the token needs `read:packages`.

### API is unhealthy

```bash
docker compose -f /home/deploy/FormAuto_Hub/docker-compose.prod.yml logs --tail=120 formauto-api
docker compose -f /home/deploy/FormAuto_Hub/docker-compose.prod.yml logs --tail=120 formauto-sql
```

Common causes: SQL password mismatch between `sql.env` and `api.env`, SQL is not healthy yet, migration failed, or a runtime secret is missing from `/etc/formauto/api.env`.

### API reports `The key {...} was not found in the key ring`

The encrypted database value references a Data Protection key that is absent from the mounted key ring. Do not clear the database value or delete the current key volume as a first response. Search approved backups and previous retained key-ring storage for the missing key. If it cannot be recovered, keep the persistent volume in place and re-enter only the affected provider credentials or reconnect the affected external account. Confirm the provider check and a bounded runtime smoke after recovery.

### Web cannot call API

Check repository variable:

```text
NEXT_PUBLIC_API_BASE_URL=https://api-formautohub.<domain>
```

After changing this value, build/deploy a new Web image. Do not edit `.env.production` on the VPS.

### Port already in use

```bash
sudo lsof -i :1433
sudo lsof -i :5100
sudo lsof -i :3000
sudo lsof -i :80
sudo lsof -i :443
```

## Rollback

Rollback the image by manually running the workflow with the previous good commit SHA:

```bash
git log --oneline -10
```

Then GitHub Actions -> `Release and Deploy Production` -> Run workflow -> `release_sha=<good-full-sha>`.

Important: database rollback is not automatic. If the new release ran a non-backward-compatible migration, review the database before rolling back the image.
