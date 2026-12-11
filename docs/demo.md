# The public demo server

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
- `GET /api/demo` answers `{ "enabled": true }`, with no sign-in, so the client shows its demo-only parts. With the
  switch off its controller isn't part of the app and the address answers like one that doesn't exist.
- Caddy sends `X-Robots-Tag: noindex, nofollow` on the system and the website (`ROBOTS_TAG`).

The only outside services the demo uses are the AI ones, each with the demo's own key and spend limit: Anthropic for
Proton (with web search on, `PROTON_WEB_ENABLED`), OpenAI for Proton's voice, Exa and Lead Search's Anthropic key.

## Its settings

The demo server's `.env` starts from `deploy/.env.demo.example`. `COMPOSE_FILE` names both compose files, and
`WEBSITE_IMAGE` runs the lead's own website instead of the company's.
