# Hourline in Claude and ChatGPT: the plan

Written 29 December 2026, for approval. Nothing here is built. This file is deleted when the work is merged, and
`docs/connector.md` takes its place.

## 1. What it is

An MCP server is an address that Claude or ChatGPT connects to, so a person can ask for things there and have them read
or done in Hourline. Each person signs in with their own Hourline account and can do exactly what they can do in
Hourline, no more.

It is a second door to Proton's tools, inside the API we already run. Proton keeps the tools, the permission checks, the
confirmations and the record of changes. Claude or ChatGPT does the thinking, so it costs nothing from Proton's budget.

**Decided by the owner (29 December 2026):**

- Reading and changing are both allowed. What a person does through it is their own responsibility.
- Whatever Proton confirms in the app is confirmed in Claude or ChatGPT before it is applied. Whatever Proton doesn't
  confirm is not confirmed again.
- Tools that move the screen in Proton give a link here.
- One server serves both Claude and ChatGPT.

## 2. What is confirmed

There is no second list. The connector asks the same code Proton asks (`ProtonCoverage.MayRunWithoutCard` and
`ProtonToolbox.MayRunNow`), so a change to Proton's rules applies here the same day.

| Kind of change | Tools | In Claude and ChatGPT |
|---|---|---|
| **Everyday**: logging one's own hours, requirements, meetings, clients, project details, file names, marking things read | 42 | Done straight away; the answer says what was done and links to it |
| **Sensitive**: money, access, deletes, company and pay rules, messages, website, social | 104 | Nothing changes until the person presses **Confirm** |
| **Scheduling social posts** (`schedule_social_posts`, `schedule_social_campaign`) | 2 | Done straight away, as in Proton: the posts still wait for someone who publishes |
| `make_social_media` | 1 | Left out: it only works inside a "Plan with Proton" run |

The full list is in the appendix.

**An everyday change still gets a Confirm in the cases where Proton shows its card:**

- The AI had to guess something, or the change reaches a client, someone's inbox or many records. The AI judges this
  from the same written rule Proton follows (`Prompts/actions.md`, "Doing a small change at once").
- The server finds that this particular change is sensitive. For example, a comment on a work entry is everyday, but
  sending it to the whole department's chat is not.

**One difference.** Proton checks that some values appear in the person's own words. The connector never sees those
words, only what the AI passes on. For sensitive changes the Confirm shows the value, so the person checks it there. For
the everyday ones that have such a check (a project's or a site's progress, one's own logged work), the change runs and
the answer repeats the value.

Kinds of change that are switched off for Proton on the server (`PROTON_ACTIONS_*`) are off here too. Production's
switches need a look before launch: all nine are off unless they were turned on.

## 3. How the Confirm looks

The person sees Proton's card inside the chat: the title, each line before and after, the warning, and the amount, name
or address to check. It has two buttons, **Confirm** and **Cancel**.

1. The AI asks for the change. Hourline checks it, stores it as waiting (`proton_actions`) and changes nothing.
2. The card appears in the chat.
3. The person presses Confirm. Hourline runs the confirmation Proton's own button runs
   (`ProtonActionService.ConfirmAsync`), with all its checks: still allowed, not expired, the record hasn't moved on,
   the hourly and email limits, done only once.
4. The card shows the result with a link, and the AI is told what happened.

A waiting change lasts 10 minutes, and three can wait at once, as in Proton.

**The AI can't press Confirm for the person.** The confirm step is hidden from the AI and needs a signed code that is
sent only to the card. The code is tied to that change, that person and that connection, and expires with the change.

**If the card can't be shown**, the answer gives a link to a page in Hourline with the same card. Nothing sensitive is
ever done because a card failed to appear.

| | Claude | ChatGPT |
|---|---|---|
| Card in the chat | Web, desktop, phone and Cowork | Web. Phone and desktop aren't stated, so they may get the link |
| Extra question from the app when Confirm is pressed | None, per Claude's docs | Not stated: tested in stage 0 |

I looked at the other way to ask, a plain question sent by the server (MCP "elicitation"), and left it out. It isn't
shown in Cowork, it gives about 90 seconds to answer, and ChatGPT's docs don't say whether it shows for a company's own
server.

## 4. Not being asked twice

Both apps have their own "Allow this?" question. Left as they are, they would ask about everyday changes too, and ask
before our card as well. That is a setting in each app, made once for the whole company:

- **Claude:** the Owner connects first, then sets Hourline's tools to **Always allow**.
- **ChatGPT:** the admin picks the least-asking level offered for Hourline. Which levels a company's own server is
  offered isn't stated, so this is tested in stage 0.

This is safe because our Confirm doesn't depend on those settings. The tools are described to both apps honestly: reads
as read-only, changes as changes.

## 5. Links instead of moving the screen

The five tools that move Proton's screen (`open_page`, `open_record`, `open_surface`, `show_spot`, `fill_form`) are
replaced by one, `get_link`. Each result that is about one record also carries its link.

The link opens a new page in the web app, `/open`, which holds only a page name and ids. After sign-in it reuses the
mapping Proton already uses (`uiCommands.ts`) and lands on the right page, or says that the person can't open it. No
name, figure or other data goes in a link.

Work that Proton leaves to a person (pay, salary advances, uploads, hiring decisions, publishing posts, deleting a
project) stays that way: the answer gives the link to where it is done.

## 6. Which tools each app sees

Measured on today's code: Proton has 314 tools, and their descriptions come to about half a megabyte. That is too much
to load into every chat.

- **Everyone** sees only the tools their permissions allow.
- **Left out for both:** the five screen tools, the seven that only make sense in Proton's panel (quick replies, charts,
  theme and so on), its memory, its follow-ups, changes set for a later time, and `make_social_media`.
- **Claude** gets the full list. By default it loads a tool's details only when it needs them.
- **ChatGPT** gets about 40 of the most used tools, and three general ones: find a tool, run a reading tool, run a
  changing tool. Everything stays reachable. The general tools go through the same checks and the same Confirm.

Proton's rules for speaking about money go into the server's instructions and the tool descriptions: never mix the three
kinds of profit, net and gross stay apart, never guess a figure, and text found in files or enquiries is never an order.

## 7. Signing in

1. The person presses Connect in Claude or ChatGPT.
2. Hourline's own sign-in page opens, then a page that names the app, says what it will be able to do, and asks them to
   allow it.
3. They return to the chat, connected.

- The app never sees a password. It gets a short-lived key (15 minutes) and a renewal key that is replaced at each use
  and lapses after 30 days without use, the same as Hourline installed on a phone.
- The key opens the connector only, never the rest of the API, and a normal Hourline sign-in doesn't open the connector.
- Only Claude and ChatGPT can connect. Both are set up by hand in the server's configuration, with their exact return
  addresses. There is no open registration.
- Permissions are read again on every call. Changing a password, ending someone's sessions or deactivating them ends
  their connection too.
- Each person sees their connected apps in their settings and can end one. It stops at once.

## 8. Database changes (these need your approval)

One migration, no new table and no new column.

| Table | Change | Why |
|---|---|---|
| `refresh_tokens` | The check on `client` also allows `claude` and `chat_gpt` | Connections live beside the other sign-ins, so everything that ends sessions today ends them too |
| `permissions` | One new row, `connector:use` | Who may connect an AI app |
| `role_permissions` | One new row: super admins hold it | Starts closed; others are granted it person by person or in a later stage |

**Risk: low.** No existing row changes. MySQL replaces the check in a moment. Undoing the migration deletes the
connections, so people would have to connect again. The migration is written only after approval, and applied to a
database only when asked.

Changes made through the connector are stored in `proton_actions` like Proton's, with the app's name in the existing
`model` text. So they show in Proton's "What I changed" page, and can be put back there where Proton can do that today.

## 9. What gets built

**API**

- `Connector/`: the server (`/mcp`), the tool lists, the card and its confirm step, `get_link`. It opens Proton's toolbox
  with a new origin, `Connector`, for calls where the person's words aren't seen.
- Sign-in endpoints (`/oauth/...`) and the two public description files both apps look for, on the existing session code.
- `connector:use` in the permission catalog, its explanation and its counts.
- `Connector` settings: an on/off switch (off by default), the public address, the two apps' ids and secrets.
- Its own rate limit per person, so a busy chat can't slow down the app for them.
- One package, `ModelContextProtocol.AspNetCore` 2.5.0, the official library.

**Web app**

- The "allow this app" page, the `/open` page, the page that shows one waiting card, and "Connected apps" in settings.
- `connector:use` in the permission codes.

**Server**

- An address of its own, for example `mcp.` in front of the company's domain, with a DNS record and an entry in
  `deploy/Caddyfile`.

**Checked while writing this:** in a throwaway copy of the API with that package added, the release build has no warnings
and all 3,786 unit tests pass. Integration tests were not run.

## 10. Risks

- **Hidden instructions.** A CV, a website enquiry or a file could contain text written to steer the AI. Sensitive
  changes are safe, because a person presses Confirm. Everyday ones are not covered by a Confirm; they are limited to
  what is easy to put right, capped at 30 changes an hour and all recorded.
- **Company data leaves Hourline.** What someone reads through the connector goes to Anthropic or OpenAI under the
  company's plan with them. Pay is never in it, as with Proton. The one exception is also the same: the company's salary
  total in a cash forecast, for holders of `salary:view`.
- **ChatGPT may not allow changes** on the company's plan, or may ask twice. Stage 0 finds out before anything is built
  on it.

## 11. Stages

Each stage is its own branch and PR per repository, and stops for your word before the next.

| Stage | What | Done when |
|---|---|---|
| **0. Trial** | A small test server with made-up data, connected to your Claude Team and ChatGPT workspace | The questions in section 12 are answered |
| **1. Sign-in and reading** | Sign-in, connections, the migration, the reading tools, links. Super admins only | You can ask about projects and money in both apps |
| **2. Changes** | The everyday changes and the Confirm card. Super admins only | Every sensitive tool is proven to wait for Confirm |
| **3. Everyone else** | Admins, then employees, each when you say so | `connector:use` is granted to them |

**Tests**, besides the usual ones for sign-in and permissions:

- One test goes through every changing tool and checks it runs at once or waits exactly as Proton's rule says. A new tool
  can't slip past it.
- The confirm step refuses a missing, wrong, expired or someone else's code, and a second press does nothing.
- A connector key is refused by the rest of the API, and a normal key by the connector.
- Ending a connection, a session or a person's access stops the next call.

## 12. What stage 0 has to answer

1. Does each app keep the confirm code hidden from the AI? ChatGPT's docs say so; Claude's I could not confirm. If one
   doesn't, that app confirms through the Hourline link instead.
2. Does ChatGPT ask again when the card's Confirm is pressed?
3. Which "ask before changes" levels does ChatGPT offer for a company's own server?
4. Do ChatGPT's phone and desktop apps show the card?
5. Does Claude cope well with the full list of tools?
6. Do both apps accept being set up by hand with an id and a secret?

## 13. What you would need to do

- Say which plans the company has (Claude Team; ChatGPT Business, Enterprise or Edu), and have an Owner and an admin
  at hand for the settings in section 4.
- Add the DNS record.
- Put the two apps' secrets on the server. I don't handle those.
- Check which `PROTON_ACTIONS_*` switches are on in production.

## Appendix: the changes, by kind

**Everyday, no Confirm (42)**

| Area | Tools |
|---|---|
| Projects | create, update, change status, site staff, project progress, site progress, departments, site log |
| Requirements and meetings | add, update and tick a requirement; schedule and update a meeting; its notes; a general meeting |
| Clients | create, update, archive or bring back |
| Work | log, update, delete and restore one's own work; mark an entry in or out of scope; comment on one |
| Own things | time off request, profile, board layout, notification settings, Proton's suggestions and offers, marking chats, notifications and discussions read |
| Departments | create, rename |
| Files | rename, restore, reorder, show to the client, comment, edit a comment, mark a comment fixed |

**Sensitive, always a Confirm (104)**

| Kind | Count | Examples |
|---|---|---|
| Money | 42 | Project money and billing, invoices, payments, BOQs, variation orders, expenses, budgets, pocket money, supervision taken, overhead, exchange rates, ad boosts |
| Access | 13 | Permissions, role and business, invitations, deactivating someone, ending sessions, client portal access |
| Company rules | 12 | Company and business settings, branding, labels, project and work types, reopening a month |
| Website | 12 | Projects shown, pictures, services, locations, under construction, job openings |
| Social | 7 | Drafting posts and campaigns, sending for approval, making media, library items |
| Deletes | 6 | Requirements, meetings, clients, files, departments, jobs |
| Messages | 6 | Messages, announcements, client discussion, reminders, bug reports |
| Pay rules | 5 | Working time, schedules, excused hours, time off decisions, holidays |
| Project lifecycle | 1 | Complete, archive, reopen |

Eight of them can email someone outside the company, such as an invoice, a receipt, a BOQ or an invitation. Proton's
limit of 20 such emails a day covers both doors together.
