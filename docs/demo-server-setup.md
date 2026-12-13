# Setting up the public demo server

Once, before the first demo deployment. Afterwards every release is **Actions → Deploy** with `target` `demo` or `both`
([deployment.md](deployment.md)), and a new lead is `demo-load.sh` ([demo.md](demo.md#loading-a-lead)). How the demo
works is in [demo.md](demo.md).

The demo is set up like production ([server-setup.md](server-setup.md)): the same user, folder, Docker and keys, with its
own settings. The steps marked **(server)** are typed on the demo server over SSH; **(your PC)** in **cmd** on Windows.

## What you need first

- **A server of its own** (never production's): Ubuntu 24.04, at least **2 vCPU, 4 GB RAM and 40 GB of disk**. The
  demo keeps a second copy of the lead's data for resets, so give it the disk. Or room on a **shared server** whose own
  nginx already serves other sites: about 1.5 GB of RAM and 20 GB of disk free (see [On a shared server](#on-a-shared-server)).
- **The demo's domain:** an **A record** for it (e.g. `system.handliz.org`) pointing at the server's IP.
- **The lead's website domain** (optional, later): A records for it and its `www.`.
- **The AI keys, the demo's own:** an Anthropic key for Proton and one for Lead Search, each in its **own Console
  workspace with a monthly spend limit**; an OpenAI project key for Proton's voice (with a limit); an Exa key with
  auto top-up off. Never production's keys.
- **One SMTP account** for the single real email the demo sends: a new access code to you when you forget it. Production's
  account works, or any other (a Gmail app password, for one). All other demo mail stays in Mailpit.

## 1. The server (server)

Follow [server-setup.md](server-setup.md) steps **1 to 3** as they are, on the demo server: secure it, install Docker,
make the `deploy` user, `/opt/id-indetails`, and a deploy key. Use a new key for the demo
(`%USERPROFILE%\.ssh\idi_demo_deploy`), so the two servers never share one.

On a shared server, follow [On a shared server](#on-a-shared-server) instead of this step.

## 2. The demo's settings (server, as deploy)

```bash
cd /opt/id-indetails
nano .env          # paste deploy/.env.demo.example from the repository and fill it in
chmod 600 .env
mkdir -p incoming
```

- **`COMPOSE_FILE`:** keep it as the example has it: it is what makes this server the demo.
- **`PUBLIC_DOMAIN`, `ACME_EMAIL`:** the demo's domain and your email. `ROBOTS_TAG` keeps search engines out.
- **`MYSQL_DATABASE=id_indetails_demo`:** keep it: the API refuses to run as the demo on any other database.
- **Passwords and `JWT_SIGNING_KEY`:** long and random, new ones (`openssl rand -base64 48`; letters and digits only for
  `MYSQL_API_PASSWORD`: `openssl rand -hex 32`).
- **`DEMO_ACCESS_CODE`:** the code people type before the demo opens. Make it with

  ```bash
  openssl rand -hex 12
  ```

  and keep it in your password manager. Share it with each lead with the link.
- **`DEMO_ACCESS_CODE_EMAIL`:** your own address, where "Forgot the code?" sends a new one. It is a setting of this
  server only: never put it in the repository.
- **`DEMO_SMTP_*`:** the SMTP account above (host, port 587, STARTTLS, username, password, a sender address).
- **The AI lines:** the demo's own keys. `PROTON_MONTHLY_BUDGET_USD` caps Proton in the app too.
- **`WEBSITE_IMAGE`:** the lead's website image (`ghcr.io/mohammadrstm/bad-website` for BAD). Leave `WEBSITE_DOMAIN` and
  `WEBSITE_TAG` empty until its domain resolves.
- No R2, Meta, Google Analytics or push lines: the demo has none.

## 3. GitHub settings (browser)

In **ID-Indetails-api → Settings → Environments → New environment `demo`**, as `production` in
[server-setup.md](server-setup.md#5-github-settings-browser) step 5: required reviewers (you), deployment branch
`master`, and the secrets `DEPLOY_HOST`, `DEPLOY_USER` (`deploy`), `DEPLOY_SSH_KEY` (the demo key's private half) and
`DEPLOY_KNOWN_HOSTS` (the demo server's `ssh-keyscan` line). `CLIENT_REPO_TOKEN` is already there.

For the lead's website, the same `demo` environment in **bad-website → Settings → Environments**, with the same four
secrets.

## 4. The first deployment (browser)

**Actions → Deploy → Run workflow** with `target` **demo**, `master` and `main`. Approve it.

There is no lead yet, so the demo starts on an empty database. Open `https://<demo domain>`: it asks for the access code.

## 5. Loading the lead (your PC, then the server)

On your PC, from the API repository (BAD's data is the `bad_demo` database in the local MySQL container, and its
files are in the BAD demo copy's `App_Data`):

```bat
powershell -ExecutionPolicy Bypass -File deploy\demo-export-lead.ps1 -Database bad_demo -FilesPath "<BAD demo copy>\api\ID-Indetails.api\App_Data\files" -PortalPath "<BAD demo copy>\api\ID-Indetails.api\App_Data\portal-content"
scp -i "%USERPROFILE%\.ssh\idi_demo_deploy" -r demo-lead\incoming deploy@<demo server>:/opt/id-indetails/
```

It asks for the local MySQL root password. Then **(server)**:

```bash
cd /opt/id-indetails && ./demo-load.sh
```

That loads the lead, migrates it to the running version, makes it the reset point and restarts the API. Sign in with
the access code and pick anyone under **Sign in as**. The lead's presentation (its `files/demo/presentation.json`) plays
from the sign-in page; its last step opens the lead's website, so set that address in the file once the website has its
domain, and load the lead again.

## 6. The lead's website (browser)

When its domain resolves: set `WEBSITE_DOMAIN` in the demo's `.env`, run **Deploy** (`demo`) so Caddy gets its
certificate (on a shared server, certbot already has it), then run the website repository's **Publish** workflow, which
sets `WEBSITE_TAG` and starts it.

## Day to day

- **A release:** Deploy with `target` `both` (or `demo`). The lead's clean copy is migrated with it.
- **A reset:** the **Reset demo** button on the sign-in page, or wait for the night (`DEMO_RESET_HOUR_UTC`).
- **A new lead:** prepare its data locally, then step 5 again.
- **The demo's emails:** `https://<demo domain>/mail`, once the access code is entered.
- **A new access code:** "Forgot the code?" on the access page emails one to `DEMO_ACCESS_CODE_EMAIL`; the old one works
  until the new one is used. To go back to `DEMO_ACCESS_CODE`, delete `access.json` from the `demo_state` volume and
  restart the API.
- **Proton's spend:** the Console workspace's limit, and `PROTON_MONTHLY_BUDGET_USD` in the app.

## On a shared server

When the demo shares a server with other sites, that server's own nginx already holds ports 80 and 443, so the demo
brings no Caddy: its system, website and Mailpit answer on local ports only (`docker-compose.host-proxy.yml`), and the
server's nginx gives them their domains and certificates (`deploy/nginx-demo.conf.example`). The demo gets its own user,
folder, database and Docker networks; it never touches the other sites. The steps replace step 1 and add to step 2.

1. **Its own user (server, as root).** A user for the demo only, allowed to run Docker, with a key of its own. On your
   PC first (cmd), with no passphrase, as GitHub uses it:

   ```bat
   ssh-keygen -t ed25519 -f "%USERPROFILE%\.ssh\handlizSys" -C "handliz system demo deploy"
   ```

   Then on the server, pasting the `.pub` line:

   ```bash
   adduser --disabled-password --gecos "" handlizsys
   usermod -aG docker handlizsys
   install -d -m 700 -o handlizsys -g handlizsys /home/handlizsys/.ssh
   echo '<handlizSys.pub line>' > /home/handlizsys/.ssh/authorized_keys
   chown handlizsys:handlizsys /home/handlizsys/.ssh/authorized_keys && chmod 600 /home/handlizsys/.ssh/authorized_keys
   install -d -o handlizsys -g handlizsys /opt/apps/handliz-system
   ```

   Ubuntu refuses capitals in user names, hence `handlizsys`. Use `/opt/apps/handliz-system` wherever this guide says
   `/opt/id-indetails`, and `handlizsys` wherever it says `deploy`.
2. **The settings (step 2, as handlizsys).** In the `.env`, use the example's shared-server lines: the `COMPOSE_FILE` with
   `docker-compose.host-proxy.yml`, free local ports for `WEB_PORT`, `WEBSITE_PORT` and `MAILPIT_PORT`, and a
   `PROXY_SUBNET` no other Docker network uses (`ip -4 route` lists the ranges in use). Set `WEBSITE_DOMAIN` now: the
   certificate comes from certbot, not from the first deployment.
3. **DNS:** A records for the system's domain and the website's (e.g. `website.system.handliz.org`) to the server's IP.
4. **The nginx sites (server, as root),** once both domains resolve:

   ```bash
   nano /etc/nginx/sites-available/handliz-system   # paste deploy/nginx-demo.conf.example; set the domains and ports
   ln -s /etc/nginx/sites-available/handliz-system /etc/nginx/sites-enabled/
   nginx -t && systemctl reload nginx
   certbot --nginx -d system.handliz.org -d website.system.handliz.org
   ```

   `nginx -t` checks the file before anything changes; if it fails, nothing is reloaded and the other sites keep running.
5. **GitHub (step 3):** `DEPLOY_USER` is `handlizsys` and `DEPLOY_SSH_KEY` the `handlizSys` private key; add the
   environment variable `DEPLOY_PATH` = `/opt/apps/handliz-system`, in the API's `demo` environment and the website's.

Until the first deployment the two sites answer 502: nothing listens on their ports yet.
