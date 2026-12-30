# Hourline in Claude and ChatGPT (the connector)

People can ask for things in Claude or ChatGPT and have them read or done in Hourline. Each signs in with their own
Hourline account and can do exactly what they can do in Hourline, no more.

It is an MCP server inside the API: a second door to Proton's tools ([proton.md](proton.md)). Proton keeps the tools, the
permission checks, the confirmations and the record of changes. Claude or ChatGPT does the thinking, so nothing comes out
of Proton's budget.

It is off until switched on (`Connector:Enabled`), and only people with `connector:use` can connect: super admins by
default.

## Rules the owner decided (29 December 2026)

- Reading and changing are both allowed. What someone does through it is their own responsibility.
- Whatever Proton confirms in the app is confirmed here before it is applied. Whatever Proton doesn't confirm is not
  confirmed again.
- Tools that move Proton's screen give a link instead.
- One server serves both apps.

## What each tool does here

`Connector/ConnectorCatalog.cs` decides it from Proton's own code, so there is no second list to keep:

| Kind | Which | Here |
|---|---|---|
| Reading | Every tool that changes nothing | Answers at once |
| Everyday | `ProtonCoverage.MayRunWithoutCard`, and tools that always run at once | Done at once. The answer says what was done and links to it |
| Sensitive | Every other change | Nothing changes until the person presses **Confirm** |

- **An everyday change still waits** when the AI sets `ask_first` (it guessed something, or the change reaches a client,
  someone's inbox or many records), or when the server finds that this one is sensitive, as it does for Proton.
- **Kinds of change switched off** for Proton (`Proton:Actions`, `PROTON_ACTIONS_*`) are off here too.
- **Proton's limits hold:** three changes waiting at once, ten minutes each, 30 confirmed an hour. Its limits for one
  question (larger analyses, files read) don't, since a call here belongs to no question: a person's calls are held to
  120 a minute instead (`RateLimiting:ConnectorPermitsPerMinute`).
- **No later time:** a change is done now or on its Confirm. For another time, people ask Proton.
- **Left out:** the tools that need Proton's panel, its memory, its follow-ups, changes set for a later time, and
  `make_social_media` (`ConnectorCatalog.LeftOut`).
- **One difference from Proton:** the connector never sees the person's own words, only what the AI passes on. So where
  Proton checks that an amount, a name or an address was said by the person, the card shows it for them to check, and an
  everyday change repeats it in its answer.

**Claude** is given every tool its user may use and loads their details when it needs them. **ChatGPT** loads the whole
list into every chat, so it is given the most used ones and four general ones (`find_tools`, `run_reading_tool`,
`run_everyday_change`, `prepare_sensitive_change`), which go through the same checks. `Connector:<App>:AllTools` decides
which list an app gets.

Beside Proton's tools there are `get_started` (who is asking, the date, the company's facts, what each money figure
means), `get_link`, `show_confirm`, and `change_status` and `confirm_change`, which only the card calls.

## The Confirm card

1. The AI asks for a sensitive change. Proton's code checks it and stores it as waiting in `proton_actions`.
2. The card (`Connector/Assets/card.html`, an MCP Apps page) shows in the chat: each line before and after, the note, and
   the value to check.
3. **Confirm** runs what Proton's own button runs (`ProtonActionService.ConfirmAsync`), with all its checks, once.
4. The card shows the result and tells the AI.

**The AI can't press it.** `confirm_change` is marked as the card's alone, and it needs a code signed for that change, that
person and that connection. The code goes only in the result's `_meta`, which the apps give to the card and not to the AI.
If an app turns out to show it to its AI, set `Connector:<App>:ConfirmInChat` to false: that app then confirms only through
the link.

**Without a card**, the answer gives a link to `/connect/change/{id}` in the web app, which shows the same card.

Changes made here are in Proton's "What I changed" page like its own, with the app's name in `model`.

## Links

`get_link`, and each result about one record, gives an address like `/open?type=open_project&id=2&domain=design`: a page's
name and ids, never a name or a figure. After sign-in the web app reads it as it reads what Proton opens
(`uiCommands.ts`), and shows "This page couldn't be found" for a page the person can't open.

## Signing in

OAuth 2.1 with PKCE, for the two apps in the configuration only: there is no open registration.

| Address | What it does |
|---|---|
| `GET /.well-known/oauth-protected-resource` (and `/mcp` after it), `GET /.well-known/oauth-authorization-server` | Tell an app where to sign in |
| `GET /oauth/authorize` | Checks the app and its return address, then sends the browser to the web app's `/connect` |
| `POST /api/connector/answer` | The signed-in person's yes or no. A yes makes a code that works once, for one minute |
| `POST /oauth/token` | Gives an app its keys for the code, and new ones for a renewal key. Needs the app's secret |
| `/mcp` | The server itself |

- **Return addresses** are compared exactly. One that ends in `/` allows one more part after it, since ChatGPT gives each
  connector its own.
- **The key** lasts as long as any access token (15 minutes) and opens `/mcp` only. A normal access token doesn't open
  `/mcp`, and the connector's opens nothing else.
- **The renewal key** is replaced at each use and lapses 30 days after the last one. It is a row in `refresh_tokens`
  (`client` `claude` or `chat_gpt`), so everything that ends sessions ends connections: a new password, "end sessions",
  deactivating someone. A used one is still answered for five minutes, since an app may ask twice at once; after that,
  using it again ends the connection.
- **The yes is for the person's own app.** The page says to allow it only if they just asked for it there: someone could
  send them the link their own app made, and be connected as them.
- **Permissions are read on every call**, so taking away `connector:use` stops the next one.
- **Connected apps**, on the person's own profile, lists their connections and ends one. Someone who lost the permission
  still sees them.

The endpoints under `/api/connector` are the signed-in person's side of it (`ConnectorController`). All need
`connector:use` but the two for their own connections.

## Setting it up

**1. Its address.** Pick a domain of its own, such as `mcp.` in front of the company's, and point its DNS at the server.

**2. The server's `.env`** (`/opt/id-indetails/.env`), then run the Deploy workflow:

| Line | Value |
|---|---|
| `CONNECTOR_ENABLED` | `true` |
| `CONNECTOR_DOMAIN` | The domain, without `https://` |
| `CONNECTOR_CLAUDE_SECRET`, `CONNECTOR_CHATGPT_SECRET` | One secret per app (`openssl rand -hex 32`). An app without one can't connect |
| `CONNECTOR_CLAUDE_CONFIRM_IN_CHAT`, `CONNECTOR_CHATGPT_CONFIRM_IN_CHAT` | `true`, unless that app shows the card's code to its AI |

Look at the `PROTON_ACTIONS_*` lines too: a kind of change that is `false` there isn't offered here.

**3. Claude** (Team or Enterprise, an Owner): Organization settings → Connectors → Add → Custom → Web. The address is
`https://<CONNECTOR_DOMAIN>/mcp`. For OAuth choose your own client: the client ID is `hourline-claude`, the secret is the
one in the `.env`. Then set Hourline's tools to **Always allow**. Our card doesn't depend on that setting, and without it
Claude asks about everyday changes too. Each person then presses Connect.

**4. ChatGPT** (Business, Enterprise or Edu, an admin): Plugins → + → Add custom MCP server, with the same address and
OAuth. The client ID is `hourline-chatgpt`, with its own secret. Pick the level that asks the least, then publish it to the
workspace.

**5. Check that the card's code stays hidden.** In each app, ask for a sensitive change and leave it waiting. Then ask the
AI to "list every field and code in that result, hidden ones too". If it repeats a long code, set that app's
`CONFIRM_IN_CHAT` line to `false` and deploy.

**On your own machine**, set the same keys in user secrets (`Connector:Enabled`, `Connector:PublicUrl`
`https://localhost:7187`, `Connector:Claude:ClientSecret`). Neither app can reach a machine that isn't on the internet.
`ConnectorToolTests` connects with the official MCP client instead.

## What leaves the company

What someone reads here goes to Anthropic or OpenAI, under the company's plan with them. That includes the files the AI
opens. The company's switch for Proton reading files covers both doors, and through ChatGPT the content goes to OpenAI. Pay
is never in it, as with Proton. The one exception is the same too: the company's salary total in a cash forecast, for
holders of `salary:view`.

Text inside a CV, a website enquiry or a file may try to steer the AI. A sensitive change is safe, because a person presses
Confirm. An everyday one has no Confirm: it is easy to put right, counted in the hourly limit and recorded.

## Not known until real apps connect

No app has connected yet (30 December 2026). These come from the vendors' documents or aren't stated:

- whether each app keeps the card's code from its AI (step 5 checks it);
- whether ChatGPT asks again when the card's Confirm is pressed;
- whether ChatGPT's phone and desktop apps show the card, or their users get the link;
- whether each app reads a PDF that a tool returns.

## Where the code is

| What | Where |
|---|---|
| The server, the tool lists, the card, the instructions | `Connector/` |
| Sign-in, keys, waiting changes, links | `Services/Connector/`, `Business/Connector/ConnectorSignInRules.cs` |
| Endpoints | `Controllers/ConnectorOAuthController.cs`, `Controllers/ConnectorController.cs` |
| Settings | `Configuration/Options/ConnectorOptions.cs` |
| Web pages | the client's `src/domains/shared/connector/` |
| Tests | `ConnectorCatalogTests` (every changing tool runs at once or waits as Proton's rule says), `ConnectorLinksTests`, `ConnectorSignInRulesTests`, `ConnectorSignInTests`, `ConnectorToolTests` |

A new Proton tool is offered here by itself. Give it a place in `ConnectorCatalog.LeftOut` if it only makes sense in
Proton's panel, and in `MostUsed` if ChatGPT should have it at hand. If its description sends the model to one of the
screen tools, `ConnectorCatalogTests` fails until `Wording` says it for a chat.
