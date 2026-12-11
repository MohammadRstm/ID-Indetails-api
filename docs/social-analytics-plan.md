# Social media analytics: the plan

Written 10 December 2026, for approval. Nothing here is built. It replaces the Analytics page described in
[social-media.md](social-media.md#analytics) with a six-tab workspace, a wider daily reading, a backfill, and Proton
tools that reason from the same figures. This file is deleted when the work is merged and the area's doc is updated.

## 1. What was checked, and what could not be

- **Meta's documentation**, Graph API v27.0 (the version Hourline names), read on 10 December 2026: Instagram media and
  account insights, the Instagram changelog, Page and post insights, the deprecated-metrics page, video and reels
  insights, Page stories, and the Marketing API's insights, breakdowns and best practices.
- **The real accounts could not be tested.** A read-only probe (GET requests only) was run with the token in the local
  user secrets. Meta refused every call, including the app's own token check, with
  `code 200, subcode 5258005: "API access blocked."` That is a block on the Meta **app**, not a missing permission:
  nothing can be read or published through it until it is lifted (section 9). So the matrix below is **verified against
  Meta's documentation, not against the accounts**. Phase 0 builds the same probe into Hourline, so the matrix is
  confirmed on the real accounts the day the app answers again.
- Meta's pages that could not be opened (404 or cut off), so their rows are marked "to confirm": the Marketing API's
  field reference (the list of `actions`, video and attribution fields), the ad creative fields that tie an ad to its
  post, the lead object's fields, and insights for Facebook stories.

### Faults found in what is read today

| Fault | Effect | Fix (phase 0) |
|---|---|---|
| Facebook reach asks `post_impressions_unique` and `page_impressions_unique`, both retired in 2025 | Facebook reach comes back empty on the real Page | Ask `post_total_media_view_unique` and `page_total_media_view_unique` |
| The token's permissions list has neither `read_insights` nor `instagram_manage_insights` | No insight metric would answer at all, only likes and comments | Add both to the system user's token (section 9) |
| A platform's reach is the posts' reach added up, and an account's reach is its days added up | The same person is counted many times: the figure is too high and means nothing | Reach is never added up (section 4) |
| Post figures include what a boost paid for | A boosted post looks like a strong organic post | Organic and paid are split (section 4) |
| Account views are never asked for | The Views figure is always a dash | Ask `page_media_view` and Instagram's `views` |
| Stories are read once a day | Instagram keeps a story's figures for 24 hours, so most are lost | Read live stories hourly |

## 2. Metric availability matrix

"Docs" means Meta's v27.0 pages list it and don't mark it retired. "Now" is whether Hourline reads it today.
Permissions: **RI** = `read_insights`, **IMI** = `instagram_manage_insights`, **AR** = `ads_read`. The token holds none
of the first two today; `ads_read` is asked for with the ad account. Everything needs the app unblocked first.

### Instagram account (`/{ig-user}/insights`, permission IMI, figures up to 48 hours late)

| Metric | Docs | Breakdowns | History Meta keeps | Read | Now |
|---|---|---|---|---|---|
| Followers (`followers_count` field) | yes | none | none: only today's number | daily | yes |
| `reach` | yes, daily series and a total over a span | post, reel, story, ad; follower or not | 90 days | daily, plus 7- and 28-day totals | daily only |
| `views` | yes ("in development") | the same two | 90 days | daily | no |
| `accounts_engaged`, `total_interactions` | yes | type of content | 90 days | daily | no |
| `likes`, `comments`, `shares`, `saves`, `reposts`, `replies` | yes | type of content | 90 days | daily | no |
| `follows_and_unfollows` | yes, 100+ followers | follower or not | 90 days | daily | no |
| `profile_links_taps` (website, call, email, directions taps) | yes | which button | 90 days | daily | no |
| `follower_demographics` | yes, 100+ followers, top 45 | country, city, age, gender | none: a picture of this week or this month | weekly snapshot | no |
| `engaged_audience_demographics` | yes, 100+ engagements | the same | none | weekly snapshot | no |
| `reached_audience_demographics` | **to confirm** (in the changelog, not in the table) | the same | none | weekly snapshot | no |
| `online_followers` (followers online by hour) | **to confirm**: named only in the limits text; 100+ followers | hour | 30 days | daily | no |
| `follower_count` (new followers a day) | **to confirm**: named only in the limits text | none | 30 days | daily | no |
| `impressions`, `profile_views`, `website_clicks` | retired | | | never | no |

### Instagram posts, reels and stories (`/{ig-media}/insights`, permission IMI, lifetime totals, kept 2 years)

| Metric | Post or carousel | Reel | Story | Now |
|---|---|---|---|---|
| `reach`, `views`, `shares`, `total_interactions`, `reposts` | yes | yes | yes | reach, views, shares |
| `likes`, `comments`, `saved` (organic only) | yes | yes | no | yes |
| `total_likes`, `total_comments`, `total_views` (organic **and** paid, and Facebook) | yes | yes | views only | no |
| `profile_visits`, `follows` | yes | **no** | yes | no |
| `profile_activity` (bio link, call, email, directions, text) | yes | no | yes | no |
| `ig_reels_avg_watch_time`, `ig_reels_video_view_total_time`, `reels_skip_rate` | no | yes | no | no |
| `facebook_views`, `crossposted_views` | when shared to Facebook | yes | when shared | no |
| `replies`, `navigation` (forward, back, exit, next story), `link_clicks` | no | no | yes | no |
| `impressions`, `plays`, `video_views` | retired | retired | retired | no |

- A carousel's own pictures have no figures: only the carousel as a whole.
- A story's figures can be read for **24 hours only**, and a story with fewer than 5 viewers answers an error.
- **Backfill:** `/{ig-user}/media` lists every post of the account, up to its 10,000 newest, **including posts never
  made in Hourline**. Each one's current totals can be read while it is under 2 years old. Past stories can't be
  listed or read.

### Facebook Page (`/{page}/insights`, permissions RI + `pages_read_engagement`, Page token, 100+ likes, updated daily)

| Metric | Docs | Breakdowns | History | Read | Now |
|---|---|---|---|---|---|
| Followers (`followers_count` field) | yes | none | none | daily | yes |
| `page_follows` (followers each day) | yes | none | 2 years | daily + backfill | no |
| `page_daily_follows_unique`, `page_daily_unfollows_unique` | yes | none | 2 years | daily + backfill | no |
| `page_total_media_view_unique` (viewers: Facebook's reach) | yes; also week and 28-day | none | 2 years | daily + backfill | no (asks the retired name) |
| `page_media_view` (views) | yes | from ads or not; from followers or not | 2 years | daily + backfill | no |
| `page_post_engagements`, `page_actions_post_reactions_total` | yes | none | 2 years | daily + backfill | no |
| `page_views_total`, `page_total_actions`, `page_video_views`, `page_video_view_time` | yes | none | 2 years | daily + backfill | no |
| Followers by country and city (`page_follows_country`, `page_follows_city`) | **to confirm**: named only as replacements | | none | weekly snapshot | no |
| Age and gender, fans online by hour | not in the v27.0 pages | | | not available | no |
| `page_impressions*`, `page_fans*`, `page_fan_adds*`, `page_fan_removes*` | retired 2025 | | | never | reach only |

History comes 90 days a request, so two years is nine requests a metric group.

### Facebook posts, reels and stories

| Metric | Picture, text or link post | Reel or video | Story | Now |
|---|---|---|---|---|
| Reactions, comments, shares (fields on the post) | yes | yes | to confirm | yes |
| `post_total_media_view_unique` (viewers), `post_media_view` (views; from ads or not, from followers or not) | yes | yes | to confirm | no (asks the retired name) |
| `post_clicks`, `post_clicks_by_type`, `post_reactions_by_type_total` | yes | yes | no | no |
| `post_video_views`, `post_video_avg_time_watched`, `post_video_view_time`, `post_video_retention_graph` | no | yes | no | no |
| Reels (`/{video}/video_insights`): `blue_reels_play_count`, `fb_reels_total_plays`, `fb_reels_replay_count`, `post_video_followers`, `post_video_social_actions` | no | reels | no | no |
| Saves | not given by Facebook | | | |

- All lifetime totals, kept 2 years. Meta's reels table still lists `post_impressions_unique` for a reel while the
  deprecated page retires it: the probe settles which answers.
- **Backfill:** `/{page}/published_posts` lists about 600 posts a year, including ones not made in Hourline.
  `/{page}/stories` lists stories, archived ones too if the Page's story archive is on.

### Paid media (Marketing API, permission AR; needs the ad account, which isn't set yet)

| What | Docs | Notes |
|---|---|---|
| Spend, impressions, reach, clicks, `actions` by day (`time_increment=1`) | yes | Read today, at campaign level. Refreshes every 15 minutes; a day keeps changing for 28 days |
| Results by objective (chats started, leads), cost per result | yes | Read today from `actions` |
| Link clicks, post engagement, video plays and watch time, frequency, quality rankings | **to confirm** (field reference page unavailable) | Standard fields for years; the probe confirms |
| Breakdowns: platform and position (feed, stories, reels), age and gender, country and region | yes | Reach with a breakdown only goes back 13 months |
| Breakdown by hour of day | yes, 13 months | May need switching on for the ad account since August 2026; no reach with it |
| Which post an ad shows (`effective_object_story_id`, `effective_instagram_media_id`) | **to confirm** | Hourline's own boosts already keep their post; this is for ads made in Ads Manager |
| Attribution | changed June 2025 | Follows each ad set's own setting; Hourline shows Meta's default and says so |
| Leads (`leads_retrieval`) | read today | |

## 3. What works with today's integration, and what needs setting up

| Needs | What it unlocks |
|---|---|
| **Nothing new** (figures already stored) | The six-tab layout, previous-period comparisons, post format, pillar and campaign comparisons, "against its usual" on every post, the history heatmap of our own posts, publishing consistency, Proton's insights from those |
| **The app unblocked** | Everything read from Meta, as today |
| **`read_insights` + `instagram_manage_insights` on the token** | Every insight metric in the matrix: reach, views, audience, watch time, stories, follower hours, the backfill |
| **100+ followers on Instagram, 100+ likes on the Page** | Demographics, follows and unfollows, follower hours, all Page insights |
| **The ad account + `ads_read`** (already planned) | Paid media, and paid figures taken out of organic ones on Facebook |
| **A public address for Meta's webhook + app review** (later, optional) | A story's last figures pushed to us at the moment it ends, instead of our hourly reading |

## 4. Getting the figures right

1. **Missing is not zero.** A figure Meta didn't give stays null in the tables and shows as a dash with a reason
   ("Facebook doesn't count saves", "not read yet", "too few viewers"). A real 0 shows as 0. Averages skip nulls.
2. **Reach is never added up.** People overlap between posts, days and platforms.
   - An account's reach over a period is Meta's own figure for that span (Instagram's total over the span; Facebook's
     7- and 28-day figures), stored daily. For any other span the page shows average daily reach and says so.
   - Across posts the page shows the **median reach per post**, never a sum. Views, likes, comments, shares and saves
     are counts of events and are added up.
   - Facebook and Instagram are never added together for reach. "All" shows them side by side.
3. **Posts are compared at the same age.** Every reading keeps the post's age in days. A post is judged against what
   similar posts (same platform and format) had **at that age**, from their own daily readings: day 1, 3, 7 and 28 are
   the checkpoints. Posts younger than 2 days are "still settling" and never ranked. Posts older than 28 days count as
   settled. Backfilled posts have only a settled figure, so they serve as peers for settled posts only.
4. **Each platform's own definitions.** Facebook's "viewers" and Instagram's "reach" are shown under one word (Reach)
   with a tooltip that says what each platform counts; Facebook reactions sit under Likes; Facebook has no saves.
   Format names are ours: picture, carousel, reel, story, text.
5. **Organic and paid apart.**
   - Instagram: `likes` and `comments` are organic; `total_likes`, `total_comments` and `total_views` include ads. Paid
     is the difference.
   - Facebook: `post_media_view` and `page_media_view` split by "from ads".
   - Reach can't be split on a post. A post that ran as an ad carries a "boosted" mark, its reach says "includes paid",
     and it is **left out of organic comparisons and medians**.
   - The ad's own spend and results come from the Marketing API and are shown beside the post, never mixed in.
6. **Freshness shown.** Every source keeps when it was last read; each tab's header says "Read 3 hours ago · Meta's
   figures can be 48 hours behind", and a section whose source is older than 2 days says so.
7. **Sample sizes and confidence.** Every comparison carries the number of posts behind it. Fewer than 5: not shown as
   a finding ("needs 3 more reels"). 5 to 14: "early signal". 15 or more: "reliable". Medians, not averages, so one
   viral post doesn't bend the picture.
8. **Interaction rate** = interactions ÷ reach, per post, organic. Hourline's own figure, labelled as such.
9. **Time.** Days and hours are company time. Meta's hourly follower figures and the ad account's days are converted
   and the conversion is tested.

All of it lives in pure rules (`Business/Social/SocialAnalyticsRules.cs`, `SocialInsightRules.cs`), unit tested. The
client displays; it computes nothing.

## 5. Database

One stacked set of migrations, generated and never applied to a real database. New tables are marked **new**; the
table-count test is updated on purpose.

| Table | What | Key columns |
|---|---|---|
| **new** `social_published_items` | Everything that went out on an account, **made in Hourline or not**: the unit all post figures hang from | `account_id`, `external_id` (unique together), `target_id` (null when it wasn't made in Hourline), `format` (picture, carousel, reel, story, video, text, link), `published_at`, `permalink`, `caption` (start), `thumbnail_key` (our own small copy, so cards don't depend on Meta's expiring links), `boosted` |
| `social_post_metrics` (changed) | One reading a day for each item, as today | Re-keyed from `target_id` to `item_id` (backfill SQL in the migration makes an item for each published target and moves the rows). New nullable columns: `age_days`, `reposts`, `profile_visits`, `follows`, `link_clicks`, `clicks`, `replies`, `nav_forward`, `nav_back`, `nav_exit`, `nav_next`, `watch_ms_avg`, `watch_ms_total`, `skip_rate`, `plays`, `paid_views`, `paid_likes`, `paid_comments`, `views_followers`, `views_non_followers`, `settled` (true on a backfilled or 28-day reading) |
| `social_account_metrics` (changed) | One reading a day for each account | New nullable columns: `interactions`, `accounts_engaged`, `follows_gained`, `unfollows`, `profile_link_taps`, `page_views`, `video_views`, `reach_7d`, `reach_28d`, `paid_views` |
| **new** `social_account_breakdowns` | A day's figure split one way | `account_id`, `day`, `metric` (reach, views, interactions), `dimension` (content type, follower or not, button), `key`, `value` |
| **new** `social_audience_snapshots` | Who the audience is, kept each week so it has a history Meta doesn't keep | `account_id`, `day`, `audience` (followers, engaged, reached), `dimension` (country, city, age, gender, age and gender), `key`, `value` |
| **new** `social_follower_hours` | Followers online by hour | `account_id`, `day`, `hour` (company time), `online` |
| `social_ad_metrics` (changed) | A campaign's day | New nullable columns: `link_clicks`, `post_engagements`, `video_plays`, `watch_ms_avg`, `frequency` |
| **new** `social_ad_breakdowns` | A campaign's day split one way | `campaign_id`, `day`, `dimension` (platform, position, age and gender, country), `key`, `spend`, `reach`, `impressions`, `clicks`, `results` |
| `social_ad_campaigns` (changed) | | `item_id`: the post an ad made in Ads Manager shows (Hourline's boosts are filled from `target_id`) |
| **new** `social_metric_checks` | The availability matrix as the real accounts answer it | `level`, `metric`, `status` (answers, refused, empty), `note`, `checked_at`. The reader skips what is refused, and the Accounts page shows the list |

- **Why typed columns and not one name/value table for posts:** the page sorts and compares on them, and a known
  column is checked by the compiler. The three breakdown tables are name/value because their keys are Meta's.
- **Size:** about 400 items a year × up to 90 daily readings, then one settled row. Tens of thousands of rows a year.
- **Kept for ever:** snapshots are the only history of audience, follower hours and stories that will exist.
- **Not in this plan's tables (section 8):** tagged links, stored website enquiries.

## 6. Reading and backfill

| Job | When | What |
|---|---|---|
| Daily reading (today's job, widened) | once a day | Accounts, account breakdowns, every item out in the last 90 days, follower hours, ads and their breakdowns (the last 28 days again, since Meta revises them) |
| Stories | every hour while a story is live | Its figures, the last reading before 24 hours marked settled |
| Audience | weekly | The three audiences by country, city, age and gender |
| Discovery | daily | Lists the account's newest media and posts, so one made outside Hourline becomes an item |
| **Backfill** | once, started by hand from the Accounts page (`social:publish`), resumable | Every Instagram media and Page post of the last 2 years with its settled totals; 2 years of the Page's daily figures; 90 days of Instagram's daily figures; 30 days of follower hours; ad days back to each campaign's start |
| Availability check | with the connection check, and before a backfill | Asks one of each metric and fills `social_metric_checks` |

The backfill paces itself under Meta's limits (it shares them with publishing, which always goes first), saves as it
goes, and says how far it got. What it can't bring back is said plainly on the page: follower counts before today on
Instagram, past stories, audience before the first snapshot, day-by-day history of old posts.

## 7. The workspace

`/social/analytics/{tab}`, built from the existing design system (`hourline.css`, the shared `LineChart`, `Columns`,
`Bars`, `StackedColumns`, `Heat` and KPI components). One sticky header for all tabs: period (7, 28, 90 days,
custom) with "against the previous period", platform (Both, Facebook, Instagram), organic / paid / both where it
applies, the freshness line and Refresh. Each tab fits in about two screens: at most four blocks, each answering one
question, each with its own empty state that says what is missing and when it will fill. Every chart has a tooltip
with the exact figure, what it counts and how many posts are behind it; every post, format, pillar and campaign is a
link to its detail.

### Overview: "How are we doing, and what should we do next?"
1. **Six KPI cards** with a sparkline and the change against the previous period: Followers, Reach, Views,
   Interactions, Interaction rate, Posts out. Side by side for the two platforms when "Both".
2. **Growth:** one chart, followers as a line and net new followers as columns, with a marker on each day a post went
   out, so growth can be seen against publishing.
3. **Proton's insights:** three to five findings, each one line of what happened, one of why it matters, one of what
   to do, with its figures, sample size and confidence chip, and a button (plan posts, open the post, boost it, ask
   Proton). Worked out by rules on the server, so the page costs no model call.
4. **Best and weakest post of the period**, as two cards.

### Content: "What kind of content works?"
1. **By format and by pillar:** two bar charts (median reach and interaction rate, number of posts on each bar), with a
   switch for the measure.
2. **Posts as cards:** thumbnail, format and platform marks, reach, interaction rate and an "against its usual" chip
   (×1.8 above, usual, below), a boosted mark. Sorted strongest or weakest; filters for format, pillar, campaign.
   A table view for those who want every column.
3. **A post's drawer** (also on the post page): its curve over its first 28 days against the usual curve of its
   format, the engagement breakdown (likes, comments, shares, saves, reposts, profile visits, follows, link taps),
   watch time and skip rate for a reel, taps forward, back and exit for a story, and organic against paid.

### Audience: "Who are we reaching, and are they the people we want?"
1. **Where they are:** top countries and cities as ranked bars (a map adds little for a handful of countries).
2. **Who they are:** age by gender, as paired bars.
3. **Followers, reached, engaged:** the same charts switched between the three audiences, so a gap shows ("followers
   are mostly in Lebanon; the people reached this month are 40% in the Gulf").
4. **Discovery:** reach and views from followers against non-followers over time, and by format.
   Empty states: "Needs 100 followers" with the count now; "First snapshot on Monday".

### Publishing: "When and how often should we post?"
1. **When followers are online:** a weekday × hour heatmap (Instagram).
2. **When our posts did well:** the same grid from our own posts' performance at equal age, cells with too few posts
   hatched.
3. **Recommended windows:** the three best slots where the two agree, each with its sample size and confidence, and
   "Use in the Calendar".
4. **Consistency:** posts a week against the average, the longest gap, and whether weeks with more posts grew faster.

### Campaigns: "Which campaigns earned their effort?"
1. **A table of campaigns:** posts out, median reach, interactions, interaction rate, followers gained on their days,
   against the account's usual, with the campaign's picture.
2. **One campaign opened:** its posts on a timeline with reach, its best post, organic against paid, and what Proton
   would do next with it.

### Paid media: "What did the money buy?" (`social_ads:manage` only; hidden from everyone else)
1. **KPI cards:** spend, reach, results and cost per result, by objective (Seen, Messages, Leads), against the
   previous period and the monthly cap.
2. **By campaign:** spend against results, sortable, with status.
3. **Where and who:** spend and results by platform and position, by age and gender, by country.
4. **Boosted posts:** each with its organic figures before the boost beside what the boost added, and the leads and
   clients that came of it.

**On `ui-ux-pro-max`:** that skill isn't installed in this session, so it can't be used as asked. The client's own
rules also say to keep to `hourline.css` and not invent a new look. The design will follow the existing system and
the chart and layout skills that are available; if you install `ui-ux-pro-max`, it will be used for the design pass
of phase 2.

## 8. Proton

Proton reads the same service the page does, so their figures can't differ, and it never does arithmetic.

| Tool | What it gives |
|---|---|
| `get_social_analytics` (reshaped) | The overview: KPIs with their changes, the findings with figures, sample sizes and confidence, freshness |
| `get_social_content_performance` (new) | Formats, pillars and campaigns compared; the strongest and weakest posts; one post's curve against its usual |
| `get_social_audience` (new) | Countries, cities, age and gender for followers, reached and engaged; followers against non-followers |
| `get_social_publishing_times` (new) | Recommended windows, follower hours, consistency |
| `get_social_ads`, `suggest_social_boosts` (extended) | Organic against paid; boost candidates scored on equal-age organic performance, with countries from the audience |

- Every figure comes with `sample` and `confidence` (`early_signal`, `reliable`), and the prompt tells Proton to say
  them, to say "not enough data yet" when a block is empty, and never to infer a cause the figures don't support.
- **Planning:** `Proton/Prompts/social-planning.md` and the request the server writes for Plan with Proton tell it to
  read the recommended windows, the format and pillar comparison and the weakest posts first, to schedule into the
  windows, and to say in each run's summary which finding each choice rests on.
- No new write endpoint except starting the backfill, which gets its `ProtonCoverage` entry (`Open`: a person's
  decision). The heavy-tool list and `docs/proton.md` are updated.

## 9. What is needed from you

| Need | Why | Who |
|---|---|---|
| **Lift the block on the Meta app** | Every call answers "API access blocked" (subcode 5258005). Look at the app's dashboard at developers.facebook.com (Alerts, and "App restrictions" or required actions such as business verification or data-use checkup). If the server uses the same app, publishing is failing there too | You, in Meta |
| `read_insights` and `instagram_manage_insights` on the system user's token | All insights | You, in Meta; then the new token on the server and in local user secrets |
| The ad account, with `ads_read`, `ads_management`, `leads_retrieval` | Paid media | Already planned with Ads |
| Whether to allow the read-only availability check and backfill against the real accounts once unblocked | Rule: nothing calls Meta without your say | You |
| One low-priority core, or normal, for builds and tests | CLAUDE.md | You |
| `ui-ux-pro-max` installed, or agreement to go without | Section 7 | You |

## 10. Phases

Each phase is one API PR and one client PR on stacked `MR-Social-Analytics-*` branches, with tests, docs and Proton's
wording in the same PRs. FakeMeta gains every new call; nothing in a test calls Meta.

| Phase | What | Depends on |
|---|---|---|
| **0. Foundations** | The retired metric names fixed; the availability check and `social_metric_checks`; the connection check warns about missing insight permissions | Nothing to build; the app unblocked to run for real |
| **1. Data** | The schema of section 5; the widened daily reading, hourly stories, weekly audience, discovery of outside posts; the backfill | Phase 0 |
| **2. Overview and Content** | The rules of section 4; the tab shell; Overview and Content; the post drawer; the reshaped `get_social_analytics` and `get_social_content_performance` | Phase 1 (works on stored figures before the new ones arrive) |
| **3. Audience and Publishing** | Both tabs; `get_social_audience`, `get_social_publishing_times`; the planning prompt reads the windows | Phase 1; 100+ followers |
| **4. Campaigns and Paid media** | Both tabs; ad breakdowns; organic against paid everywhere; boosts scored at equal age | The ad account |
| **5. Proton's findings** | `SocialInsightRules`: trends, underperformance, strategy, schedule and boost findings on the Overview and in the chat; Plan with Proton uses them | Phases 2 to 4 |
| **6. Business outcomes** (its own approval) | Below | |

### Phase 6, investigated: from engagement to enquiries

What exists: the website's GA4 reading already returns sessions by source, medium and campaign and the
`generate_lead` event (`GET /api/website/analytics`); clients carry a source (`Instagram`, `Facebook`, `Website`,
`LeadAd`); an ad lead links to the client it became. What is missing: posts have no link field and nothing is tagged;
the website's contact form is emailed and not stored, with no source; GA4 is read live and never kept.

The path to build: tagged links (a `utm_source`, `utm_medium` and `utm_campaign` Hourline writes for the bio link, a
Facebook post's link and every ad) → GA4 sessions by those tags, stored daily → website enquiries stored with the
tags they arrived with → leads → clients → agreed revenue. The Campaigns tab then shows reach → profile visits → link
taps → website visits → enquiries → clients for each campaign. It needs two new tables (tagged links, stored
enquiries), a change to the public website's form, and your decision on keeping enquirers' details (personal data).
