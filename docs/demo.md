# The public demo server

Setting one up: [demo-server-setup.md](demo-server-setup.md).

A second, separate server runs the same images as production with a lead's demo data, for pitching the system to new
companies. Every update deployed to production can go to the demo too; only the data differs. The first lead is BAD.

## The switch

`Demo:Enabled` (default off) is the one switch every demo behaviour checks. Only the demo server's `.env` turns it on,
through `deploy/docker-compose.demo.yml`; production's `.env` and compose file never mention it.

With it on:

- The API refuses to start unless the database is the demo's own: its name must be `Demo:DatabaseName`
  (`id_indetails_demo` by default). The switch can never run against real data by mistake.
- The client portal's files stay on the server's disk (`ContentStore:Provider` `Local`, the `portal_content` volume):
  no Cloudflare R2.
- All mail goes to Mailpit (the `mailpit` service), reachable only by the API: no real SMTP, so the production checks on
  `Email:*` don't apply. Pushes are off.
- Meta is answered by `DemoMetaClient`: the company's Facebook Page, Instagram account and ad account look connected,
  publishing and boosting give made-up ids and links, and figures carry on from the last ones stored, a little higher
  each day. The Page and the Instagram handle are named after the company. Leads campaigns bring about one made-up
  enquiry a day. Nothing calls Meta (the compose file's Meta and ad ids are made up).
- Google Analytics is answered by `DemoGoogleAnalyticsClient`: made-up visitors, the same for a given period, that follow
  the website's published projects and the company's name, with each project's views by region (`projectRegions`, for
  the Analytics page and Proton). `GoogleAnalytics:Enabled` stays off.
- `GET /api/demo` answers `{ "enabled": true }`, with no sign-in, so the client shows its demo-only parts. With the
  switch off its controller isn't part of the app and the address answers like one that doesn't exist.
- `GET /api/demo/presentation` answers the lead's self-playing presentation, a JSON script kept with its files at
  `demo/presentation.json` under the uploads folder (`FileStorage:RootPath`), so it is loaded and reset with them;
  `404` when the lead has none. The sign-in page starts it (or Alt+Shift+P anywhere). Its shape is the client's
  `src/demo/presentation/script.ts`.
- Caddy sends `X-Robots-Tag: noindex, nofollow` on the system and the website (`ROBOTS_TAG`).

The only outside services the demo uses are the AI ones, each with the demo's own key and spend limit: Anthropic for
Proton (with web search on, `PROTON_WEB_ENABLED`), OpenAI for Proton's voice, Exa and Lead Search's Anthropic key.

## Its settings

The demo server's `.env` starts from `deploy/.env.demo.example`. `COMPOSE_FILE` names both compose files, and
`WEBSITE_IMAGE` runs the lead's own website instead of the company's.

## Deploying

Actions → **Deploy** with `target` `demo` (or `both`): the same images as production, through the `demo` GitHub
environment (its own `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_SSH_KEY`, `DEPLOY_KNOWN_HOSTS` and `DEPLOY_PATH`). The
workflow copies the demo's own files too, and `deploy.sh` sees the demo by its `.env` (`COMPOSE_FILE`): it puts the
lead's clean copy back, migrates it, saves it again, and starts Mailpit and the reset container. The lead's website is
published by its own repository's workflow (`bad-website`), into `WEBSITE_TAG`.

## Access code

Anyone with the demo's link could otherwise sign in as a super admin and spend on Proton, so nothing answers until the
browser has entered the access code (`DemoAccessMiddleware`): every request gets `401 demo_access_required`. Open without
it: `/health`, `/api/health`, `GET /api/demo`, the code's own endpoints, the company's name and logo
(`/api/company/branding`, `/logo`, `/sign-in-picture`, `/background-mark`) for the access page, and the lead's website (`/api/public/website/`).

- `POST /api/demo/access` `{ "code" }` (the `auth` rate limit): right, it sets the `idi_demo_access` cookie (HttpOnly,
  Secure, SameSite=Strict, the whole site) for `Demo:AccessDays` (30); wrong, `401 demo_access_code_wrong`. Case, spaces
  and dashes don't matter. The cookie is an HMAC (the JWT signing key) over its end and the code in force, so when the
  code changes, every old cookie stops working; nothing is stored per browser.
- `GET /api/demo` says `access: true` once the cookie is valid. `GET /api/demo/access/check` answers 204 or 401, for Caddy.
- `POST /api/demo/access/forgot` (the `demo` rate limit, 5 an hour per address): emails a new code (`K7QP-2MXD-9TRA-HV4C`)
  to `Demo:AccessCodeMail:ToAddress` through that section's own SMTP account, the one real email the demo sends (`503
  demo_access_mail_unavailable` without it). The code in force keeps working until the new one is first entered, so a
  stranger clicking "Forgot" locks nobody out of a pitch.
- The first code is `Demo:AccessCode` (`DEMO_ACCESS_CODE`, at least 12 characters; the API refuses to start without it).
  Once a new code has been sent, `access.json` in `Demo:StatePath` holds the codes' hashes and wins; delete it to go back
  to `DEMO_ACCESS_CODE`. `Demo:StatePath` is its own volume (`demo_state`), so a reset never brings an old code back.
- Mailpit's inbox is at `/mail`, behind the same cookie (`deploy/caddy-demo/mail.caddy`, Caddy's `forward_auth` on
  `/api/demo/access/check`), so the demo's emails can be shown in a pitch.

## Sign in as

The development sign-in (`/api/dev/*`, `DevSignInController`) is part of the app in Development and on the demo server,
behind the access code: the sign-in page's picker signs in as any account of the lead's data without its password.

## Reset

The `demo-reset` container (`deploy/demo-reset.sh`, the `mysql` image) holds the schema owner's password and the lead's
clean copy (`demo_clean`: `db.sql`, `files/`, `portal-content/`). It puts the database and both folders back:

- on **Reset demo** (the sign-in page, beside "Sign in as"): `POST /api/demo/reset` (the `demo` rate limit) leaves
  `reset.request` in `Demo:StatePath`; the container takes it within two seconds and writes `reset.status`
  (`running`, then `done` or `failed`), which `GET /api/demo/reset` reads (`idle`, `queued`, `running`, `done`,
  `failed`). The sessions are put back with the data, so everyone is signed out; the client signs out and reloads.
- every night at `DEMO_RESET_HOUR_UTC` (01, 3 or 4 AM in Beirut), by the same code;
- on every deployment (`deploy.sh`): the clean copy is put back, migrated, and saved as the clean copy again, so a reset
  never brings back an old schema.

## Loading a lead

A lead is prepared locally like the BAD demo: a database, its uploads (with its presentation at
`files/demo/presentation.json`) and its client portal's files. Then:

1. On the PC: `.\deploy\demo-export-lead.ps1 -Database bad_demo -FilesPath <...\App_Data\files> -PortalPath
   <...\App_Data\portal-content>` dumps the database from the local MySQL container (no database name, so it loads into
   the demo's) and copies the folders into `demo-lead\incoming`.
2. Copy `incoming` to `/opt/id-indetails/incoming` on the demo server.
3. On the server: `./demo-load.sh` loads it, migrates it to the running version, saves it as the clean copy and
   restarts the API. `incoming` can be emptied after.

