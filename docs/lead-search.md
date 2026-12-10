# Lead Search

Lead Search looks for work for the company on the public web: tenders, calls for consultants, and organisations that
say they are planning a building. Each lead it keeps is a page it read and checked, with short quotes from that page
behind every claim. It never contacts anyone it finds. Returning no leads is better than returning made-up or
irrelevant ones.

Stage 1 (approved 8 December 2026) is being built in two API pull requests. The first, this one, holds the domain, the
permissions, the tables and the shared research layer ([research.md](research.md)). The second adds the search itself,
its endpoints, the notification and Proton's read tools; the client's pages come after. This doc grows with them.

Not in Stage 1: scheduled searches, tender feeds, social media listening, Proton acting on leads, outreach, the phone
app, and Talent Search.

## The Lead Search domain

Lead Search is a service like the website and social media: the domain `leads` ("Lead Search"). Its staff are admins
only, and they hold none of its permissions by default.

| Permission | What it allows | Held by default |
|---|---|---|
| `lead_search:view` | See the leads, their quotes and links, whether each matches an existing client, the searches and what each cost | Super admins |
| `lead_search:run` (money) | Start searches and deeper looks, which pay outside providers within the monthly cap, and cancel them; edit the profile and objectives; shortlist, dismiss or note leads | Super admins |

A super admin can grant either one to anyone, which opens Lead Search to them (a visible domain, as with any
domain-limited permission). Its endpoints, which come with the second pull request, check the permission and answer
`403 forbidden` without it, as the website's and social media's do.

## Data

All of it was added by the `LeadSearch` migration ([database.md](database.md#seed-data)).

- **`lead_search_settings`**: one row, the company profile every search is given (what the company offers, the kinds of
  project, its markets and their languages, the clients it looks for, what to leave out, the signs of work) and how many
  pages a search checks (50 by default, 1 to 100). It holds no client names, money, contacts or the company's own
  name, since it is sent to the providers.
- **`lead_objectives`**: what a search looks for, one kind of opportunity in one market and language, with its brief
  and queries. The 72 objectives of the Stage 0 pilot are seeded. The twelve social media probes (`SP-*`) are off, the
  three that also run Claude's own web search (approach A) are `EN-02`, `EN-19` and `FR-03`, and the Arabic ones are
  marked for a native speaker's review. Objectives are switched off, never deleted.
- **`lead_search_runs`**: each search, or deeper look at one lead: who started it, its status (`queued`, `running`,
  `completed`, `failed`, `cancelled`, `interrupted`), why it stopped early (`search_cap`, `month_cap`,
  `provider_unavailable`, `provider_refused`), what it was expected to spend, its cap and what it spent, and its counts.
  One runs at a time.
- **`leads`**: each page read and checked, once, even when it failed the check, so no page is paid for twice. It keeps
  the address, the organisation (never a private person's name), what is wanted, the market, city and language, the
  stage, the intent (`explicit`, `indirect`, `prospect`, `none`), the label, the published date and the deadline, a
  score out of 100, the company's decision (`new`, `shortlisted`, `dismissed`) and note, the existing client it
  matched, compared inside Hourline only, and the last deeper look. No contact details are stored.
- **`lead_evidence`**: the quotes behind a lead, each at most 25 words in the page's own language, with the field it
  supports, the page it came from and whether the page states it.
- **`lead_hits`**: which search, objective and approach found each lead, so each objective's yield can be measured.

**Labels**, in English with a reason: `qualified_explicit`, `qualified_indirect`, `prospect_only`, `expired`,
`irrelevant`, `unverifiable`, `fabricated`.
