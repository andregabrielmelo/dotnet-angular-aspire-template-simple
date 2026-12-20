---
title: "Deploying to production"
weight: 40
---

# Deploying to production

The AppHost publishes a production deployment too: a Docker Compose file with a YARP gateway at its edge, for one server behind a reverse proxy on the host, such as nginx ([ADR 033]({{< relref "architecture-decisions/adr-033-compose-deployment" >}})). The AppHost itself never runs on the server: it runs where you build, and the server runs only Docker Compose. This page is the one home for production: the Compose deployment step by step, then what any production host needs, for another platform (a VM with a reverse proxy, containers behind an ingress, a PaaS). The short rules live in [Best practices: Production deployment]({{< relref "best-practices#production-deployment" >}}).

## The shape

```
                   Browser
                      │  HTTPS, one origin: https://app.example.com
                      ▼
          Reverse proxy / ingress  ── terminates TLS, sets the security headers
             │                 │
     /  (everything else)    /api/*  (strip /api)
             │                 │
             ▼                 ▼
   Angular build (static)   ASP.NET Core API (AppTemplate.Web)
                               │
             ┌─────────────────┼──────────────┬──────────────────┐
             ▼                 ▼              ▼                  ▼
         PostgreSQL       Redis (optional)   SMTP relay    OpenTelemetry collector
     (data + Data         (HybridCache L2)                 (logs, traces, metrics)
      Protection keys)
```

The SPA and the API share **one origin**. The session cookie is `SameSite=Strict` and the API has no CORS, so the browser must see `/api` on the same scheme, host and port as the app. The proxy strips `/api` before forwarding, exactly as the Angular dev server's proxy does (`frontend/proxy.conf.mjs`). The [best practices]({{< relref "best-practices#production-deployment" >}}) describe the same-site alternative (`app.` and `api.` subdomains) and why fully cross-site isn't supported.

## With Docker Compose, from the AppHost

The AppHost writes this shape as a Docker Compose deployment. Aspire runs only where you build (your machine or CI): it builds the images, pushes them to a container registry and writes the Compose file. The server runs nothing but Docker Compose, behind the nginx it shares with other sites, which terminates TLS.

```
            Internet ── 80/443 ──▶ nginx (shared, on the host: TLS, picks the site by host name)
                                     │  HTTP, 127.0.0.1:8080
                                     ▼
                         gateway (YARP: headers, routes)
                                  │                         │
                     /  (everything else)            /api/*  (strip /api)
                                  ▼                         ▼
                      angular (static site)          web (the API)
                                                            │
                     Compose network: postgres, cache, and migrations,
                     which runs to completion before web starts
     compose-dashboard: the Aspire dashboard, on a host port Docker picks
```

**Services:**

- **nginx** (not in this Compose file): the server's edge for every site on it, installed on the server itself. It owns ports 80 and 443, terminates TLS with a Let's Encrypt certificate per host name, which certbot renews, redirects HTTP to HTTPS, and proxies `app.example.com` to `127.0.0.1:8080`. Its files and setup are in `deploy/nginx/`.
- **`gateway`:** Aspire's YARP container, the only service with a fixed host port: plain HTTP on `127.0.0.1:8080`, for nginx. It routes `/api` (stripped) to `web` and everything else to `angular`, serves `index.html` for the app's routes (paths without a file extension), and sets the security headers on every response.
- **`web`:** the API, from .NET's container publishing. It listens on HTTP at `WEB_PORT`, inside the Compose network only.
- **`migrations`:** an EF Core migration bundle in a small runtime image (Aspire's `AddEFMigrations()`), which applies the migrations and exits. `web` waits for it to exit successfully (`depends_on: condition: service_completed_successfully`), so the API never starts on an old schema (section 4).
- **`angular`:** the `ng build` output in Aspire's static-site container (YARP, port 5000). It serves files and `index.html` at `/`, but answers 404 for Angular's routes (`/users`), which is why the gateway rewrites those to `/index.html`.
- **`postgres` and `cache`:** internal to the Compose network, with generated passwords.
- **`compose-dashboard`:** the Aspire dashboard, which receives the services' telemetry.

**Ports:** nginx listens on 80 and 443 on the host itself; the gateway publishes `127.0.0.1:8080`, on loopback only. Every other service is reached by its service name inside the Compose network, except the dashboard: Aspire publishes its port 18888 on a host port Docker picks, on every interface. Docker's published ports bypass ufw, so only the hosting provider's firewall ([step 1](#1-the-hosting-providers-firewall)) keeps it off the internet.

### Release (where you build)

Merging a release or hotfix into `main` does this in CI: `.github/workflows/publish.yml` pushes the three images to `ghcr.io/<owner>/<repository>/<name>:<commit SHA>`, attaches the Compose file and a blank `env.template` to the run (`deployment-<sha>`), and lists the image references in the run's summary. Its `Deploy` job then puts the release on the server, once [automatic deploys](#automatic-deploys) are set up; until then, run `~/apptemplate/deploy.sh <commit SHA>` on the server. By hand, from the repository's `backend/` (the Aspire CLI comes from the tool manifest, `dotnet tool restore`):

```bash
docker login ghcr.io                                         # or your registry
Deployment__ImageTag=$(git rev-parse HEAD) dotnet aspire do push   # builds and pushes web, migrations and angular
Deployment__ImageTag=$(git rev-parse HEAD) dotnet aspire publish -o deploy
```

- `aspire do push` asks for `registry-endpoint` (such as `ghcr.io` or `docker.io`) and `registry-repository` (such as `<owner>/<repository>`), or reads them as `Parameters__registry-endpoint` and `Parameters__registry-repository`. It tags the three images with `Deployment__ImageTag`, which publishing requires (it stops without one): a tag per commit is what makes a rollback possible.
- `aspire publish -o deploy` writes `deploy/docker-compose.yaml` and `deploy/.env`. Never commit them (the default output folder, `aspire-output/`, is gitignored); `.env` holds the secrets.
- The Angular image is built on `node:24-slim`: the lock file is npm 12's, which the npm 10 in Aspire's default `node:22` image refuses.

### `.env`

| Variable                                                                                                                                 | Notes                                                                                                                                                                |
| ---------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `WEB_IMAGE`, `MIGRATIONS_IMAGE`, `ANGULAR_IMAGE`                                                                                         | The pushed images, with their tag.                                                                                                                                   |
| `WEB_PORT`                                                                                                                               | The API's port inside its container, `8080` (the .NET image's default). The gateway's route to `web` uses it too.                                                    |
| `COMPOSE_SUBNET`                                                                                                                         | A free private subnet, such as `172.30.0.0/24`: the Compose network's, and the one the API trusts as its proxy's. Changing it needs `docker compose down` once.      |
| `WEBAPP_URL`                                                                                                                             | The app's public address, such as `https://app.example.com`, used for the links in emails.                                                                        |
| `MAILSERVER_HOSTNAME`, `MAILSERVER_PORT`, `MAILSERVER_FROM_ADDRESS`, `MAILSERVER_SECURITY`, `MAILSERVER_USERNAME`, `MAILSERVER_PASSWORD` | The SMTP provider (section 3). With a login, `MAILSERVER_SECURITY` must be `SslOnConnect` or `StartTls`.                                                             |
| `JWT_SIGNING_KEY`                                                                                                                        | Generated by `aspire do prepare-compose` when empty, or `openssl rand -base64 32`. Keep the server's: a new one invalidates every bearer token.                      |
| `POSTGRES_PASSWORD`, `CACHE_PASSWORD`                                                                                                    | Generated. Keep them: the volumes are initialized with them.                                                                                                         |

### Forwarded headers

nginx sets `X-Forwarded-For` to the client's address (overwriting whatever the client sent) and `X-Forwarded-Proto: https`. It reaches the gateway through Docker's port mapping, from the Compose network's gateway address, and the gateway appends that address and its own scheme, and sets `X-Forwarded-Prefix: /api`, on every request to the API. The API honors them only from the network in `ForwardedHeaders__KnownNetworks__0`, which the Compose file sets to `COMPOSE_SUBNET`, the subnet it also gives its network, and walks back through every hop in it to the client. Without it, the API sees every request as plain HTTP from the gateway's address: antiforgery refuses to issue tokens and every client shares one rate limit ([ADR 033]({{< relref "architecture-decisions/adr-033-compose-deployment" >}})).

### The server

Setting one up from scratch, or moving to another: see [A new server, step by step](#a-new-server-step-by-step). Day to day:

- **Start or update:** `docker compose pull && docker compose up -d`. Compose starts `postgres`, runs `migrations` to completion, then starts `web`. If a migration fails, `web` isn't started: read `docker compose logs migrations`.
- **Deploy a release:** `~/apptemplate/deploy.sh <commit SHA>` sets the three `*_IMAGE` lines in `.env` to that commit's images, pulls and starts them. `.env` changes only once the release is up; if it fails, the script starts the previous release again. The `Deploy` job runs the same script ([Automatic deploys](#automatic-deploys)).
- **Roll back:** `~/apptemplate/deploy.sh <an older commit SHA>`, as long as the schema still suits the older version (section 4: add before you remove). Each release's SHA is in its Publish run.
- **The dashboard:** `docker compose port compose-dashboard 18888` prints its host port; then `ssh -L 18888:127.0.0.1:<that port> <server>`, and open `http://localhost:18888`. Its login token is in `docker compose logs compose-dashboard`. The port changes when the container is recreated.
- **The certificate** is certbot's: its timer renews it and reloads nginx. `sudo certbot certificates` shows when it expires, and `sudo certbot renew --dry-run` tests the renewal.
- **Check** what listens: `sudo ss -tlnp` shows nginx on 80 and 443, `docker-proxy` on `127.0.0.1:8080` and on the dashboard's port, and nothing else of the deployment's.
- Back up the volumes (section 7).

### Automatic deploys

After `Publish` pushes a release, its `Deploy` job connects to the server over SSH and runs `deploy/server/deploy.sh` with the commit's SHA, sending the release's `docker-compose.yaml` on standard input. The job's key is good for nothing else: `authorized_keys` gives it the script as its forced command, with `restrict` (no shell, no forwarding, no terminal), and the script accepts only a commit SHA. The `deploy` user can run Docker, which is as good as root, so a CI key that could open a shell would put the server in the hands of anyone who reads the secret.

The script deploys only a release whose Compose file is the server's: when the AppHost's topology changes (a new service, a new variable), it prints the difference and fails the job. Put the new `docker-compose.yaml` from the run's `deployment-<sha>` artifact on the server, add any new variable from its `env.template` to `.env`, and run `~/apptemplate/deploy.sh <sha>` by hand. A release that changes the schema is migrated as it's deployed, so every migration must suit the release still running (section 4: add before you remove).

To set it up, once the server runs ([step 9](#9-start-the-data-and-the-api)):

1. **The script.** From the repository, copy it to the server and make it executable: `scp deploy/server/deploy.sh deploy@<server-ip>:~/apptemplate/`, then `chmod 755 ~/apptemplate/deploy.sh` there. Try it with the release that's running: `~/apptemplate/deploy.sh <its SHA>`.
2. **The Compose file.** The server's `docker-compose.yaml` must be the one CI writes: if you published it yourself, replace it with the one in the latest Publish run's `deployment-<sha>` artifact.
3. **A key for CI.** On your machine, make a key without a passphrase, used for nothing else:

   ```bash
   ssh-keygen -t ed25519 -N '' -C apptemplate-deploy -f apptemplate-deploy
   ```

   On the server, add its public half to `~/.ssh/authorized_keys` as one line, with the forced command in front:

   ```text
   restrict,command="/home/deploy/apptemplate/deploy.sh" ssh-ed25519 AAAA… apptemplate-deploy
   ```

4. **The host key**, so the job trusts only your server. On the server, over your own SSH session:

   ```bash
   echo "app.example.com $(cut -d' ' -f1,2 /etc/ssh/ssh_host_ed25519_key.pub)"
   ```

5. **GitHub.** In the repository's Settings → Environments, create `production` and add two secrets: `DEPLOY_SSH_KEY`, the private key file `apptemplate-deploy`, and `DEPLOY_KNOWN_HOSTS`, the line from step 4. Add required reviewers there to approve each deploy. Then, under Settings → Secrets and variables → Actions → Variables, add the repository variable `DEPLOY_HOST`, `app.example.com`: the job skips while it's unset. Delete `apptemplate-deploy` from your machine.
6. **SSH from GitHub.** GitHub's hosted runners connect from many changing addresses, so a provider firewall that allows port 22 only from your own address ([step 1](#1-the-hosting-providers-firewall)) blocks the job. Allow 22 from anywhere (keys only, with fail2ban: [step 3](#3-harden-ssh-fail2ban-and-ufw)), or use a self-hosted runner on another machine with a fixed address.

Check it by running the Publish workflow on `main` (Actions → Publish → Run workflow): the `Deploy` job's log ends with `docker compose ps` and `Deployed <sha>`. To stop automatic deploys, delete `DEPLOY_HOST`; to revoke the key, delete its line from `authorized_keys`.

### A new server, step by step

For an Ubuntu server, the domain `app.example.com` and a `deploy` user, with the deployment in `/home/deploy/apptemplate`. Run the steps in order: DNS must point at the server before certbot runs, and the certificate must exist before nginx loads the app's site.

#### 0. Moving from an old server

Skip this for a fresh start. On the old server, dump the database, then copy the dump to your machine:

```bash
cd ~/apptemplate && docker compose exec -T postgres pg_dump -U postgres -Fc apptemplate > apptemplate.dump
scp deploy@<old-server-ip>:~/apptemplate/apptemplate.dump .
```

The dump includes the `data_protection_keys` table, so sessions and emailed links keep working after the move. Redis needs no copy: it only holds cache entries. A day before, lower the DNS record's TTL to 300 seconds, so the switch is quick.

#### 1. The hosting provider's firewall

Allow inbound TCP 22 (only from your own address, if you can, unless you'll set up [automatic deploys](#automatic-deploys)), 80 (certbot's challenge and nginx's redirect to HTTPS) and 443, for IPv4 and IPv6, and nothing else. It's what keeps the dashboard's published port private, since Docker's published ports bypass ufw (step 4).

#### 2. First login as root

Update the system, turn on security updates, and create the user:

```bash
apt update && apt full-upgrade -y && apt install -y unattended-upgrades
adduser deploy && usermod -aG sudo deploy
```

From your own machine, copy your SSH key to it:

```bash
ssh-copy-id deploy@<server-ip>
```

Check that `ssh deploy@<server-ip>` works with the key, in a new terminal. Keep the root session open until step 3 is done.

#### 3. Harden SSH, fail2ban and ufw

The SSH settings live in their own repository, [ssh-hardening](https://github.com/andregabrielmelo/ssh-hardening), so every server gets the same ones. Logged in as `deploy`, with the root session still open:

```bash
sudo apt install -y git
git clone https://github.com/andregabrielmelo/ssh-hardening.git ~/ssh-hardening
sudo ~/ssh-hardening/install.sh --user deploy --permit-open '127.0.0.1:*' \
    --fail2ban --ufw --allow 80/tcp --allow 443/tcp
```

That allows keys only, no root, only `deploy`, and modern algorithms only; bans addresses after repeated SSH failures (fail2ban); and turns on ufw, denying everything incoming but SSH, 80 (certbot's challenge and the redirect to HTTPS) and 443. `--permit-open '127.0.0.1:*'` lets `deploy` forward to the server's loopback addresses and nowhere else, for the dashboard's tunnel (without it, the tunnel fails with `administratively prohibited`); Docker picks the dashboard's port, so any port. The script refuses to run if `deploy` has no key, and asks sshd for the settings it actually applies (`sshd -T`): if another file overrides one, such as a `Match` block in `sshd_config` or Ubuntu's `50-cloud-init.conf`, it names the file and puts the old settings back.

Log in again from a new terminal before closing the old one. If you can't, `sudo ~/ssh-hardening/uninstall.sh` from the open session undoes it. Its [README](https://github.com/andregabrielmelo/ssh-hardening#readme) explains every setting, how to check them, and the host key prompt your machine shows on the next login.

#### 4. The server's firewall

Step 3 turned on ufw. nginx runs on the server itself, so ufw's rules for 80 and 443 apply to it. Docker's published ports bypass ufw: the gateway's is on loopback only, but the dashboard's is on every interface, so only the provider's firewall (step 1) drops it. See the bans with `sudo fail2ban-client status sshd`.

#### 5. Shell and tools

```bash
sudo apt install -y btop ncdu jq curl dnsutils tmux git unzip
```

`btop` shows CPU, memory and processes, `ncdu` what fills the disk, `dig` (dnsutils) DNS answers, and `tmux` keeps a session alive if SSH drops.

**GPG over SSH:** anything that asks GPG for a passphrase in an SSH session (`docker login` storing its credentials through `pass`, signing, decrypting) fails with `gpg: signing failed: Inappropriate ioctl for device`, or waits for a prompt that never shows, because GPG can't tell which terminal to ask on. Tell it, in every new shell:

```bash
echo 'export GPG_TTY=$(tty)' >> ~/.bashrc && source ~/.bashrc
```

In fish, add `set -gx GPG_TTY (tty)` to `~/.config/fish/config.fish`.

#### 6. Docker Engine

From Docker's own apt repository, not Ubuntu's `docker.io`:

```bash
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo $VERSION_CODENAME) stable" | sudo tee /etc/apt/sources.list.d/docker.list
sudo apt update && sudo apt install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo usermod -aG docker deploy
```

Log out and back in for the group to apply. Membership of `docker` is as good as root, so keep `deploy` its only member. If the images are private, log in with a read-only token (`docker login ghcr.io`); if it asks for a GPG passphrase and fails, `GPG_TTY` (step 5) is missing.

#### 7. DNS

Point the `A` record (and `AAAA`, with IPv6) at the server. Wait until `dig +short app.example.com` answers the new address: certbot (step 10) can't get the certificate until it does.

#### 8. Copy the Compose files

From the folder where you ran `aspire publish -o deploy`:

```bash
ssh deploy@<server-ip> 'mkdir -p ~/apptemplate'
scp deploy/docker-compose.yaml deploy/.env deploy@<server-ip>:~/apptemplate/
```

Adjust the paths if you published elsewhere. On the server, `chmod 600 ~/apptemplate/.env`, then check it:

- `WEB_PORT` is `8080`.
- `COMPOSE_SUBNET` is a private subnet no other Docker network on the server uses, such as `172.30.0.0/24` (`docker network inspect $(docker network ls -q) --format '{{.Name}} {{range .IPAM.Config}}{{.Subnet}}{{end}}'` lists the taken ones).
- `WEBAPP_URL` is the public address, `https://app.example.com`.
- `MAILSERVER_*` is the SMTP provider; with a login, `MAILSERVER_SECURITY` is `SslOnConnect` on port 465 or `StartTls` on 587.
- `WEB_IMAGE`, `MIGRATIONS_IMAGE` and `ANGULAR_IMAGE` carry the tag you mean to run.

#### 9. Start the data and the API

With a dump from step 0, start Postgres alone and restore it before the migrations and the API run:

```bash
cd ~/apptemplate && docker compose pull && docker compose up -d postgres
docker compose exec -T postgres pg_restore -U postgres -d apptemplate --clean --if-exists < ~/apptemplate.dump
```

Then start everything; `migrations` applies whatever is newer than the dump:

```bash
docker compose up -d && docker compose ps
```

`migrations` should have exited with 0 and `web` and `gateway` be running. If not, read `docker compose logs migrations web gateway`. `curl -sI http://127.0.0.1:8080/` on the server answers 200 from the gateway.

#### 10. The edge: nginx

The server's shared nginx terminates TLS for the app and any other site on it. `deploy/nginx/` has the files, and its README the commands:

1. Copy the folder to the server: `scp -r deploy/nginx deploy@<server-ip>:~/`, from the repository's root.
2. Install nginx (1.25.1 or later, for `http2 on`; `nginx -v` shows it) and certbot, and replace Ubuntu's default site with `00-default.conf`, once per server.
3. Get the certificate, `sudo certbot certonly --nginx -d app.example.com`, before enabling the app's site: `nginx -t` fails while its files are missing. Certbot's timer renews it and reloads nginx.
4. Install `app.example.com.conf` with your host name in `server_name` and the certificate's paths, then `sudo nginx -t && sudo systemctl reload nginx`.

If nginx is already running for other sites, only steps 3 and 4 are this app's.

#### 11. Verify

- `sudo ss -tlnp`: nginx on 80 and 443, `docker-proxy` on `127.0.0.1:8080` and on the dashboard's port, and nothing else of the deployment's on a public address.
- `curl -I https://app.example.com/` answers 200 with the CSP and HSTS headers; `/users` answers 200 (index.html); `/missing.js` answers 404.
- `curl -i https://app.example.com/api/auth/antiforgery-token` answers 204 with `Set-Cookie`, and `/api/nonexistent` the API's 404.
- In a browser: registering sends an email with a button.
- The dashboard: `docker compose port compose-dashboard 18888`, then `ssh -L 18888:127.0.0.1:<port> deploy@<server-ip>` and `http://localhost:18888`, with the token from `docker compose logs compose-dashboard`. From another machine, the dashboard's port must not answer.
- A 502 means a proxy can't reach its upstream: `/var/log/nginx/error.log` names `127.0.0.1:8080` when the gateway is down, and `docker compose logs gateway` names the service the gateway can't reach; `docker compose ps` shows whether it's running.

#### 12. Afterwards

- Set up [automatic deploys](#automatic-deploys), if you want each release deployed as it's published.
- Schedule the database backups (section 7), off the server.
- Raise the DNS TTL again.
- Retire the old server once the new one has served for a few days.
- Update anything that still points at the old address, such as CI secrets or SSH configs.


## Any other platform

The Compose deployment above follows these steps; on another platform, apply them yourself.

## 1. Build the artifacts

- **The API:** `dotnet publish backend/src/AppTemplate.Web -c Release -o out/api`, or a container image (`dotnet publish ... /t:PublishContainer`). It listens on HTTP behind the proxy (`ASPNETCORE_URLS=http://+:8080`); the proxy speaks HTTPS to the browser.
- **The SPA:** `npm ci && npm run build` in `frontend/`. Serve `frontend/dist/frontend/browser/` as static files, falling back to `index.html` for client-side routes.
- Build both from the same commit: the Angular types are generated from the API's committed OpenAPI document (`npm run api:generate`).

## 2. Configure the reverse proxy

- **Routes:** `/api/*` goes to the API with the `/api` prefix removed; everything else goes to the static files.
- **TLS** ends at the proxy. Redirect HTTP to HTTPS there, and send `Strict-Transport-Security`.
- **Forwarded headers:** the proxy sets `X-Forwarded-For` and `X-Forwarded-Proto`, and `X-Forwarded-Prefix: /api`, which becomes the API's `PathBase`, so the API reference links under `/api`. The API honors them only from the addresses in `ForwardedHeaders__KnownProxies__0`, `__1`, ... (the proxy's IPs as the API sees them), or from the networks in `ForwardedHeaders__KnownNetworks__0`, ... (CIDRs, for a proxy whose address isn't fixed). Without that, every client shares one rate-limit partition, and the API thinks requests arrived over HTTP.
- **Security headers** for both the SPA and `/api`: the CSP from `angular.json` (`frontend/angular.json`, the dev server's `headers`), `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `X-Frame-Options`/`frame-ancestors`. The API sends none of its own.
- **Never set `FastEndpoints:ExposeTestUrlCache`.** It maps `/_test_url_cache_`, which lists every route to anyone; the template leaves it off ([ADR 012]({{< relref "architecture-decisions/adr-012-jwt-authentication-fastendpoints" >}})).

## 3. Settings and secrets

Everything is an environment variable (`Section__Key`); `appsettings.json` only holds log levels. Required settings are validated at startup, so a missing one stops the API with the setting's name in the error.

| Setting | Required | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | yes | `Production`. Never `Development`: it seeds demo accounts and maps the health probes and API reference without protection. |
| `ConnectionStrings__apptemplate` | yes | Postgres. A secret: keep it in your platform's secret store, not in an image or a file in the repository. |
| `ConnectionStrings__cache` | no | Redis for HybridCache's L2. Without it, each instance caches in memory only. With several instances, set it, or another instance may serve a stale entry for up to the local lifetime. |
| `Mailserver__Hostname`, `Mailserver__Port`, `Mailserver__FromAddress` | yes | The SMTP server and the sender of every email. |
| `Mailserver__Username`, `Mailserver__Password` | with a provider that needs a login | Both or neither. The password is a secret (with Resend: user name `resend`, an API key). |
| `Mailserver__Security` | with a login | `SslOnConnect` (port 465) or `StartTls` (port 587); startup refuses a login over anything that can fall back to plain text. `Auto` by default, for a relay without a login. |
| `WebApp__Url` | yes | The public URL of the app (`https://app.example.com`). Confirmation and reset links open it. |
| `Authentication__Jwt__SigningKey` | yes | Signs the bearer tokens of `POST /auth/token` ([ADR 018]({{< relref "architecture-decisions/adr-018-bearer-tokens-for-non-browser-clients" >}})). At least 32 random bytes (`openssl rand -base64 32`), the same on every instance. A secret: anyone holding it can sign a token for any user. Rotating it invalidates every token. Through the AppHost it's the `jwt-signing-key` parameter, generated when none is set, so set it to keep tokens valid across deployments. |
| `Authentication__Jwt__TokenLifetimeMinutes` | no | 15 by default. Tokens can't be revoked before they expire, so keep it short. |
| `ForwardedHeaders__KnownProxies__0`, ... | behind a proxy | The proxy's addresses. |
| `ForwardedHeaders__KnownNetworks__0`, ... | behind a proxy without a fixed address | The proxy's network, as a CIDR (`172.30.0.0/24`). |
| `RateLimiting__*` | no | Defaults: 600/min per user, 120/min per address, 5/min on the account endpoints. They count per instance. |
| `Caching__Expiration`, `Caching__LocalExpiration`, `Caching__Profiles__{Name}__*` | no | Cache lifetimes ([ADR 017]({{< relref "architecture-decisions/adr-017-hybrid-cache" >}})). |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | no | Sends logs, traces and metrics to an OpenTelemetry collector (`ServiceDefaults`). |
| `Database__ApplyMigrationsOnStartup` | no | Leave it off in production (next step). |

## 4. Migrate the database

Migrations run on startup only in Development, or when `Database__ApplyMigrationsOnStartup=true`. In production, apply them as a **separate deployment step, before the new API version starts**. The Compose deployment's `migrations` service does it ([ADR 034]({{< relref "architecture-decisions/adr-034-migrations-as-a-bundle" >}})); elsewhere:

- A migration bundle, built with the release:
  ```bash
  dotnet ef migrations bundle --project backend/src/AppTemplate.Infrastructure \
    --startup-project backend/src/AppTemplate.Web -o out/migrate --self-contained
  ```
  Run `out/migrate --connection "<connection string>"` from your pipeline.
- Or an idempotent SQL script for a DBA to review and apply: `dotnet ef migrations script --idempotent ...`.

Write migrations so the previous API version still works against the new schema (add before you remove), because old and new instances overlap during a rolling deployment. Seed data never runs outside Development.

## 5. Health probes

The probes (`/alive`, `/health`) are mapped only in Development. To use them for your platform's liveness and readiness checks, map them in production on purpose: mark them `AllowAnonymous()`, add them to `EndpointAuthorization`'s anonymous routes, and keep them on an internal port or path that the proxy doesn't expose ([Best practices: Health checks]({{< relref "best-practices#health-checks" >}})). Redis has no health check: it's optional, and the API keeps serving reads without it.

## 6. Observe it

- **Logs** go to the console (Serilog) and, with `OTEL_EXPORTER_OTLP_ENDPOINT`, to your collector. Nothing is redacted, which is why the code never logs request or response contents.
- **Traces and metrics** (ASP.NET Core, HttpClient, EF Core, Npgsql, runtime) go to the same collector.
- **Per user:** a signed-in request's trace carries a `user.id` tag, and its logs a `UserId` property (`UserContextEnrichmentMiddleware`), so you can follow one user's requests. It's the profile id, not the email or the name.

## 7. Back up

- **Postgres** holds everything that matters: profiles, accounts, and the `data_protection_keys` table. Back it up on a schedule (`pg_dump`, or your provider's point-in-time recovery) and test a restore.
- **The Data Protection keys** protect session cookies and the emailed codes. Losing them signs everyone out and invalidates outstanding links. Anyone who can read them can forge both, so restrict access to the table and its backups.
- **Redis** needs no backup: it only holds cache entries, which rebuild themselves.

## Before going live

- [ ] `ASPNETCORE_ENVIRONMENT=Production`, and every required setting is set (startup fails otherwise).
- [ ] The SPA and `/api` are served from one origin over HTTPS, with the security headers.
- [ ] `ForwardedHeaders__KnownProxies__*` or `ForwardedHeaders__KnownNetworks__*` lists the proxy.
- [ ] Migrations ran before the API started.
- [ ] `FastEndpoints__ExposeTestUrlCache` is not set.
- [ ] Postgres backups run, and a restore has been tested.
