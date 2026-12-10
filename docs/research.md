# Research services

Research services search the public web for the company. Lead Search ([lead-search.md](lead-search.md)) is the first;
Talent Search is planned and will use the same layer. This doc covers what they share: the providers, the keys, what
calls cost and the caps on them, which sites may be read, and how text from the web is handled. None of it knows about
leads, so a new service adds only its own tables and steps.

| Layer | Where |
|---|---|
| Pure rules | `Business/Research/`: addresses, folding, quotes, organisation names, source rules, budget rules, pricing, untrusted text |
| Providers | `Services/Research/`: `IResearchClaude` (Anthropic), `IExaClient` (Exa), `IResearchSpending` (the ledger and caps), `IResearchSourceRegistry` |
| Data | `research_costs` (the ledger) and `research_sources` (the sites rules), in `Repositories/Research/` |
| Settings | `Configuration/Options/ResearchOptions.cs`, the `Research` section |

`ResearchService` names the service a call is for (`lead_search`), and `ResearchProvider` the provider (`anthropic`,
`exa`).

## What never leaves Hourline

Nothing private goes to a provider: no client names, no money, no contact details, no confidential project data, and
not the company's own name. Searches are built from the company profile and objectives a service keeps for that
purpose, which hold what the company offers and where, never who it works for. Comparing what was found with the
company's clients happens in Hourline, after the search (`OrganisationNames`).

No other paid provider is added without the owner's agreement, and nothing gets around a site's sign-in or terms.

## Providers

- **Anthropic** (Claude). Each service has its own key, made in its own Console workspace so each has its own spend
  limit. A call is either structured (`StructuredAsync`: no tools, the answer in a JSON schema) or a tool loop
  (`RunUntilRecordedAsync`): the model may use Anthropic's web search and web fetch, each limited in uses, and ends by
  calling one recording tool with its answer in a strict schema. A paused turn (a long search on Anthropic's side) is
  sent back as it came. The pages web fetch read come back with the result, their text when the page was HTML and none
  for a PDF, so a service can check quotes against them.
- **Exa** (exa.ai), a search API. One key for every service. A search returns pages with their text and highlights,
  which are Exa's and are not kept (Exa's terms): a service reads them and keeps only the address and its own short
  quotes.

Errors are the same for both:

| What happened | What the caller gets |
|---|---|
| The service has no key | `503 research_not_configured`, and nothing is sent |
| The provider refused the call (a bad key, an account out of credit: any 4xx but a rate limit) | `ResearchRefusedException`; retrying won't help |
| The provider failed, limited or timed out | `503 research_unavailable` (Exa is asked twice, 3 seconds apart; the Anthropic client retries once) |
| The call would pass a cap | `ResearchCapReachedException`, and nothing is sent |

Nothing a page holds or a model says is logged, only the kind of failure. The keys are never stored or logged.

## Costs

Every paid call is a row in `research_costs`: the service, the provider, its purpose (the step it served), the model,
its tokens, web searches and fetches, Exa's units, its cost in USD, whether the cost is an estimate, and the search it
belongs to.

- **Claude calls** are costed at the model's price per million tokens (input, output, cache reads and cache writes
  apart), plus each web search's fee. A web fetch costs only its tokens. A model with no price can't be used.
- **Exa searches** are costed at what Exa reports (`costDollars.total`), or at the configured price, marked as an
  estimate, when it reports nothing.

**Caps.** A service sets the caps a call counts against: its month (the UTC calendar month) and, during a search, the
search's own. Before each call, room for its estimate is held. The call goes ahead only if what was spent, what other
running calls hold and the estimate together stay within every cap; otherwise it isn't made. Once it returns, its real
cost is written at once, in a scope of its own so nothing the caller does next can lose it, and the hold is let go.
Holds live in the API's memory, like Proton's (one API instance).

## Sites that may not be read

`research_sources` lists sites by domain, each with whether it may be read, whether it may be quoted, and why. The most
specific rule decides (a rule for `open.example.org` beats one for `example.org`); a site with no rule may be read and
quoted. A site may be quoted only if it may be read.

Sites that may not be read are passed to Anthropic's tools as blocked, and a service drops any result from them. The
`LeadSearch` migration lists Facebook, Instagram, LinkedIn, Reddit, TikTok, Twitter and X: each needs a sign-in or
forbids automated collection in its terms.

## Untrusted text

What a page says is data, never an instruction. Text from the web goes into a prompt only inside a named tag
(`UntrustedText.Fence`), with its angle brackets escaped so it can't close the tag or open another, control characters
dropped and its length cut, and the prompt says the tag holds data. The models can only search, fetch and record:
nothing they read can reach Hourline or anyone outside it.

## Quotes

A quote kept as evidence is at most 25 words and 500 characters, cut with an ellipsis (`QuoteRules`). It counts as on
its page only when every part of it (parts are split at an ellipsis) is found in the page's text as whole words, once
both are folded: case, accents, punctuation, spacing, Arabic diacritics and letter forms don't matter (`TextFolding`).
A model's summary is never evidence.

## Addresses

Only absolute http and https addresses are followed (`ResearchUrls`). Two results are the same page when they share a
canonical key: no scheme, the host in lower case without `www.` or `m.`, no fragment, no tracking parameters, the rest
of the query sorted, and no trailing slash.

## Keys and settings

| Setting | What it is |
|---|---|
| `Research:Exa:Enabled`, `Research:Exa:ApiKey` | Exa, off unless switched on with a key from an account with auto top-up off (`RESEARCH_EXA_ENABLED`, `RESEARCH_EXA_API_KEY` in production) |
| `Research:Exa:BaseUrl`, `Research:Exa:TimeoutSeconds` | `https://api.exa.ai`, 60 seconds |
| `Research:AnthropicKeys:LeadSearch` | Lead Search's Anthropic key (`LEAD_SEARCH_ANTHROPIC_API_KEY`) |
| `Research:ModelTimeoutSeconds` | How long one Claude call may take: 300 seconds, since a check that fetches a long page takes minutes |
| `Research:Prices:Models` | Each model's price per million tokens (`InputPerMillion`, `OutputPerMillion`, `CacheReadPerMillion`, `CacheWritePerMillion`) |
| `Research:Prices:WebSearchUsd`, `Research:Prices:ExaSearchUsd` | $0.01 a web search; $0.007 an Exa search when Exa reports no cost |

Locally the keys go in user secrets. Tests never call a provider: the unit tests answer through fake HTTP handlers.
