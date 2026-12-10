# Lead Search, Stage 0: provider pilot

A standalone tool that compares four ways of finding leads on the same 72 objectives: Claude web search and fetch
(A), Exa Search (B), Exa Agent (C) and Exa Websets (D). Every result is checked on its own page with the same verifier,
then reviewed by hand. The approved plan is the Claude Doc "Lead Search, Stage 0: provider pilot plan".

It is not part of `ID-Indetails.slnx`: CI, the Docker images and production never build it, and it touches no API
code, database or Proton tool.

## What lives where

| Path | What it is | In git? |
|---|---|---|
| `appsettings.json` | Models, efforts, tool versions, spending caps, sample sizes, scoring | Yes |
| `data/profile-assumptions.json` | The company profile every approach is given: no name, clients, money or contacts | Yes |
| `data/profile.json` | Written by `profile`: the assumptions, plus the public website's services and project types | Yes |
| `data/queries.json` | The 72 objectives, B's rewrites (written by `prepare`) and the 6 Websets | Yes |
| `data/clients.local.csv` | Your client list for the local check: `name,organisation,domain,phones` | No, git-ignored |
| `runs/` | Raw provider responses, candidates, logs and `ledger.csv` | No, git-ignored, deleted after the report |
| `results/` | The review sheet, labels and metrics | Yes |

Exa's terms don't allow keeping copies of its results, so `runs/` is deleted once the report is written. `results/`
keeps only URLs, our labels, and quotes of under 25 words from pages the verifier fetched itself.

The business contacts the verifier recorded (the review sheet's `business_contact` column and its quotes) were
removed from `results/` before it was merged, because this repository is public. `review-sheet` would write them
again.

## Keys

The two keys live in the API's own .NET user secrets (id `4a6fab00-4657-4867-8ccb-ab9ea741843f`), beside the API's
secrets, never in this folder:

```powershell
dotnet user-secrets set "Pilot:AnthropicApiKey" "<key>" --project ID-Indetails.api
dotnet user-secrets set "Pilot:ExaApiKey" "<key>" --project ID-Indetails.api
```

The API never reads the `Pilot:` keys.

- Anthropic: a key from its own Console workspace with a $27 spend limit. Web search and web fetch must be enabled.
- Exa: a key with a $23 limit, and auto top-up off.

The Claude desktop app reads a private copy of AppData, so when Claude runs the tool the secrets file must sit in the
app's copy (`...\Packages\Claude_...\LocalCache\Roaming\Microsoft\UserSecrets\<id>\secrets.json`).

`status` says whether each key is set, without showing it. Environment variables (`Pilot__AnthropicApiKey`,
`Pilot__ExaApiKey`) work too.

## Running it

From `research/lead-search-pilot` (build once with `dotnet build LeadSearchPilot.slnx`), with
`tool/bin/Debug/net10.0/lead-search-pilot`:

| Step | Command | Cost |
|---|---|---|
| Check keys, files and spend | `status` | Free |
| Profile | `profile` (set `Pilot:WebsiteBaseUrl` first to read the public website) | Free |
| B's rewrites | `prepare` | About $0.14 |
| Smoke run | `run --approach A,B,C,D --ids AR-01,AR-09,FR-09,EN-02,SP-EN-3 --websets WS-1`, then `triage`, then `verify --per-approach 3` | $6.37 (done 8 December 2026) |
| Phase 1 | `run --approach B,D --websets WS-1,WS-2`, then `run --approach C`, then `run --approach A` (each skips what the smoke run did), `triage`, `verify` | About $27 more |
| Client check | `match` | Free |
| Review sheet | `review-sheet`, then fill in `your_label` in `results/review.csv` | Free |
| Metrics | `metrics` | Free |

Add `--dry-run` to `run`, `prepare`, `triage` or `verify` to see what would be sent and what it would cost: requests go
to `runs/dry-run/` and nothing is sent. Every command takes `--run NAME` (default `phase1`).

### Phase 1, cut to the budget

The smoke run showed A costing about four times the plan ($0.76 to $1.31 an objective) and verification $0.14 a lead,
not $0.06, while the Exa account holds $10. The owner chose (8 December 2026) to keep every approach but cut:

- **A runs on 30 of the 72 objectives** (`ApproachA:Ids`): 10 per language, 8 regular objectives and 2 social probes
  each, markets in proportion to the full set, a spread of categories, and the 4 objectives the smoke run did. It is
  leaner: 3 searches, 2 fetches of up to 8,000 tokens. The metrics compare A with B and C on these 30.
- **Verification takes 15 leads per approach**, not 30.
- **C-high is dropped**, and **D runs 2 Websets** (WS-1 and WS-2): at Exa's measured prices B and C on every objective
  and a third Webset would pass the $9.50 cap. D runs before C so a Webset's hold fits under the cap.
- **A searches no Reddit**: Anthropic's crawler may not reach it, and naming it fails the request. The verifier can't
  fetch LinkedIn either, so a LinkedIn lead is always unverifiable. Exa Search found nothing on X or Reddit.

### Spending limits

Every paid call goes through `runs/ledger.csv`. Before a call, room for its estimate is held against the overall cap
($50) and its provider's cap (Anthropic $27, Exa $9.50: the Exa account holds $10); after it, the actual cost is recorded. The ledger is read back
at every start, so the caps hold across commands. Also:

- an approach A objective that passes $1 is stopped;
- an approach with more than 30% failed calls (after 10) is paused;
- a stopped run picks up where it left off: what was done is skipped.

### The review

`results/review.csv` lists every verified lead in the final sample (up to 15 per approach) without saying which
approach found it. Rows marked `must_review` are every qualified or fabricated lead, plus 40 others at random. Write one
of these in `your_label`:

`qualified_explicit`, `qualified_indirect`, `prospect_only`, `irrelevant`, `expired`, `unverifiable`, `fabricated`

Your label wins over the verifier's. Rebuilding the sheet keeps what you typed.

## Tests

```powershell
dotnet test research/lead-search-pilot/LeadSearchPilot.slnx
```

They cover the client matcher, the cost maths and caps, URL merging, the verification rules, scoring and the sample.
