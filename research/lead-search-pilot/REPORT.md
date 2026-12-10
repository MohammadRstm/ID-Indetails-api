# Lead Search, Stage 0: provider pilot report

Run on 8 December 2026 by the tool in this folder. It compared four ways of finding leads for the company's
markets, checked a sample of what each found against the page itself, and costed every call. The numbers come from
`results/metrics.md`, and every verified lead is in `results/labels.csv`.

**The labels were not checked by hand.** The owner chose (8 December 2026) to go on the verifier's judgement. The
verifier reads each page itself and quotes it, and rules then downgrade what it can't support, so a "qualified" lead
has a quote on its own page behind it. But no person has confirmed the labels, and each approach's sample is small
(11 to 18 leads).

## What was run

| | Planned | Run |
|---|---|---|
| A: Claude web search and fetch (Opus 5.5) | 72 objectives | 30 objectives, chosen in proportion by language and market, on leaner settings |
| B: Exa Search, then triage (Haiku 5.5) | 72 objectives | 72 objectives |
| C: Exa Agent at medium effort | 72 objectives, plus 6 at high | 72 objectives; high effort dropped |
| D: Exa Websets, 25 companies each | 6 Websets | 2 (Lebanese developers; Gulf hospitality groups) |
| Verification (Opus 5.5, its own fetch) | 30 leads per approach | 15 per approach: 53 leads |
| Spend | about $47, cap $50 | $34.37 (Anthropic $25.01, Exa $9.36) |

The cuts came from the smoke run: A cost about four times the plan, verification more than twice, and the Exa
account held $10 rather than $23. The owner chose to keep every approach and cut the scope. The client check did not
run, since no client list was supplied, so no lead was compared with existing clients.

## Results

| Approach | Qualified / verified | Precision | Could be verified | Results | Cost | Cost per qualified lead |
|---|---|---|---|---|---|---|
| A | 7 / 11 | 64% | 91% | 13 from 30 objectives | $17.06 | $2.70 |
| B | 5 / 18 | 28% | 44% | 1,260 | $0.88 | $0.55 |
| C | 5 / 15 | 33% | 73% | 205 | $7.20 | $1.77 |
| D | 2 / 15 | 13% | 60% | 43 companies | $1.27 | $1.62 |

The cost per qualified lead includes each approach's share of verification. 16 different leads qualified; 3 were found
by two approaches. Nothing was fabricated: every lead that the verifier could read pointed to a real page.

On A's 30 objectives alone, A qualified 7 of 11, B 2 of 7 and C 0 of 4.

- **A is precise and fresh but costly and thin.** Its qualified leads were a median 13 days old (B 82, C 76, D 292).
  It found nothing on 21 of its 30 objectives, and it cost $0.30 to $0.95 an objective even on the lean settings
  (3 searches, 2 fetches of 8,000 tokens). Each step reads every earlier search result and page again, so cost grows
  quickly with each search or fetch.
- **B is the cheapest broad net.** It costs under a cent a query, so a pass over all 72 objectives cost $0.88. But it is
  noisy: triage dropped 70% of what came back, and only 44% of the checked leads could be read and judged.
- **C sits between them.** Exa Agent runs cost a flat $0.10 and returned about 3 results each, mostly relevant
  (triage kept 86%), but its precision was a third.
- **D finds companies, not opportunities.** Websets build good lists of developers and hospitality groups (prospects),
  but few showed a current project. It belongs in a prospect-list feature, not in opportunity search.

### By language and market (qualified / verified)

| | A | B | C |
|---|---|---|---|
| English | 6 / 6 | 2 / 8 | 3 / 9 |
| French | 1 / 3 | 3 / 7 | 1 / 3 |
| Arabic | 0 / 2 | 0 / 5 | 1 / 4 |
| Ghana | 5 / 5 | 1 / 4 | 2 / 4 |
| Lebanon | 2 / 3 | 1 / 5 | 1 / 4 |
| Republic of the Congo | 0 / 2 | 2 / 3 | 0 / 0 |
| Gulf (SA, AE, QA, OM) | 0 / 1 | 1 / 5 | 2 / 5 |
| Liberia, Sierra Leone | 0 / 0 | 0 / 1 | 0 / 2 |

Arabic was the weakest language for every approach. English tenders in Ghana and Lebanon were the strongest seam.

### What none of them can do

- **Social media posts.** No approach found anything on Facebook, Instagram, X, Reddit or TikTok, and Exa Search
  returned nothing at all on those platforms. Anthropic's crawler may not reach Reddit (naming it fails the request).
  Exa found 64 LinkedIn results, but Anthropic's fetch refuses LinkedIn, so none could be checked. Finding people who
  ask for an architect on social media needs a different, licensed route; scraping is ruled out.
- **Pages that refuse automated reading.** 17 of the 20 unverifiable leads were pages the verifier could not open:
  LinkedIn, tender aggregators and some company sites. Those stay "unverifiable" whatever they say.
- **Location hints for our markets.** Anthropic's web search rejects a location hint for Lebanon, Congo and Ghana, so
  A searched with the market named in the prompt instead.

### Why verification is not optional

Of the 53 leads checked, 16 qualified, 9 were prospects only, 4 had expired (real tenders, deadline passed), 4 were
irrelevant (one was in Chad, not Congo) and 20 couldn't be verified. Without the check, about two thirds of what the
providers returned would have reached the owner as leads.

## Recommendation for Stage 1

1. **B, triage and verification as the backbone.** A full pass over 72 objectives costs about $0.90 in searches,
   $0.15 in triage and about $2 to verify the best 15 leads: about $3, inside the $4 per search budget. A weekly pass
   is about $13 a month.
2. **A only where it pays.** Use Claude search for a short list of high-value objectives, such as tenders in Lebanon
   and Ghana, at about $0.50 each. Sonnet 5.5 would halve that, but it was not tested.
3. **Leave C and D out of the first build.** Websets could later power a prospect-list feature.
4. **Verification on every lead shown**, with the quote and the page beside it, and expired tenders hidden.
5. **No social listening in Stage 1.** Discuss a licensed source first.
6. **Arabic needs work.** Write the Arabic objectives and rewrites with a native speaker before relying on them.
7. **Ask Exa in writing** whether its results may be stored before Stage 1 keeps any. Until then only URLs, labels
   and short quotes from our own fetch are kept.

## Live leads found

The pilot turned up real tenders, some due soon. No one was contacted.

| Organisation | Market | Deadline | Page |
|---|---|---|---|
| Council for Development and Reconstruction: four public hospitals in south Lebanon | Lebanon | 16 December 2026 | https://libnanews.com/sud-liban-lappel-doffres-pour-quatre-hopitaux-publics-repousse-au-16-decembre/ |
| Oman tourism development tender (Omran Group) | Oman | 20 December 2026 | https://freetender.net/tender/tender-tenderboard-om-202634-34 |
| Université Denis Sassou N'Guesso: rehabilitation works | Republic of the Congo | 24 December 2026 | https://freetender.net/tender/travaux-de-rehabilitation-des-batiments-administratifs-avis-dappel-doffres-sans-pre-qualif-cg-t-aon-003udsnprcgmp2026 |
| Council for Development and Reconstruction procurement | Lebanon | 7 January 2027 | https://www.cdr.gov.lb/en-US/Procurment.aspx |
| Rachid Karami International Fair, Tripoli | Lebanon | 14 January 2027 | https://www.ppa.gov.lb/ar/tenders/details/12867 |
| Tema Metropolitan Assembly: architectural services | Ghana | not given | https://tenders.com.gh/tenders/categories/details/14 |

## Data kept

Raw provider responses were in the git-ignored `runs/` folder and were deleted after this report, as Exa's terms
require. `results/` keeps only URLs, labels and quotes of under 25 words from pages the verifier fetched itself. The
spend ledger (`runs/ledger.csv`) holds no provider content and was kept.
