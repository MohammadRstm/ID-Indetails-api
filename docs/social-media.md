# Social media

The company's posts on its own platforms, planned and published from one place: the app's **Social media** area.
Facebook and Instagram come first, straight through Meta's API. It is being built in phases
([What is built, and what comes next](#what-is-built-and-what-comes-next)); this page covers what the API does today.

Code:
- `Controllers/SocialController.cs`;
- `Services/Social/` (the settings, the connection, and `MetaGraphClient`, the only code that talks to Meta);
- `Business/Social/SocialRules.cs`;
- `Repositories/Social/`;
- the tables `social_settings` and `social_accounts`.

The website's footer links (`website_social_links`, "social links") are a different thing: they belong to the Website
area ([website.md](website.md)).

## Who

| Permission | Lets you |
|---|---|
| `social:view` | See the Social media area, read-only |
| `social:manage` | Add media to the library, write draft posts and send them for approval |
| `social:publish` | Approve, schedule and publish posts, check the connection to Meta and change the settings |

All three are limited to the `social` domain. Nothing reaches a platform without `social:publish`.

## The Social media domain

Social media is a domain of its own, a **service** like the website (`DomainCodes.Social`, in `DomainCodes.Services`):
it has no projects, clients or money.
- **Its staff** are admins whose home domain is `social`. It has no employees: inviting one, or making one of its
  admins an employee, is refused with `403 invitation_not_allowed` or `422 not_for_this_domain`.
  - Their defaults are `social:view` and `social:manage`: they draft, and someone else approves. They hold no project,
    client, team or Proton permission.
  - They see only social media (`visibleDomains: ["social"]`).
  - They are paid a fixed salary like any admin, and they aren't moved (moving is between Design and Execution only).
- **`social:publish` is the super admins' by default**, and given by hand to whoever should approve posts, the way
  `client_portal:manage` is (`PermissionCatalog.SocialPublishing`).
- **Anyone else** given one of the three keeps their business and also sees social media (`visibleDomains` gains
  `social`).
- The businesses' pages (dashboard, finance, domain settings) answer `404` for `social`.

## Settings

One row at most (`social_settings`); until it is saved, the defaults apply.

| Setting | Default | What |
|---|---|---|
| `keepOriginals` | `true` | Whether a picture or video is also kept exactly as it was uploaded, beside its working copy |
| `retentionDays` | `90` | How many days media stays in storage after its post was published, or after its upload if it was never used. From 30 to 730 (`SocialRules`, and a check on the table) |

Both take effect with the media library and its clean-up (the next phase). Until then they are only kept.

## The connection

Hourline publishes with **one access token set on the server**, the company's own. There is no "Connect" button, and
no token is ever stored in the database, returned by the API or logged.

A **check** (`POST /api/social/connection/check`) asks Meta three things and publishes nothing:
1. **The token** (`debug_token`, asked as the app): whether Meta still accepts it, what it may do and when it ends.
2. **The Page** set on the server: its name, the Instagram professional account linked to it, and whether the token can
   get the Page's own token, which publishing needs. That token is never kept.
3. **Instagram's allowance**: how many posts it took from the API in the last 24 hours, of how many it allows.

What it finds (`SocialRules.Check`, pure):
- **Each account** is kept in `social_accounts` with a status:

  | Status | Meaning |
  |---|---|
  | `ok` | Hourline can publish to it |
  | `needs_attention` | Something has to be fixed first; `statusNote` says what (a missing permission, a token that can't publish to the Page) |
  | `disconnected` | Meta no longer returns it: another Page was set, or the Instagram account was unlinked. It stays, because its posts will point to it |

  - Publishing to the Page needs `pages_manage_posts` and `pages_read_engagement`.
  - Instagram needs `instagram_basic` and `instagram_content_publish` on top, and whatever stops the Page stops
    Instagram too, since it is published through the Page.
- **Problems** that aren't one account's come back as `problems`, in words to show:
  - Meta no longer accepts the token;
  - Meta refused the app ID or secret;
  - Meta couldn't open the Page;
  - no Instagram account is linked;
  - the token ends within 14 days.

  With the token refused or the Page unreadable, the accounts already known become `needs_attention`.
- **A refusal from Meta is a finding, not a failure:** the check still answers `200`. Only a Meta that can't be reached,
  is failing or is limiting requests fails it (`503 social_unavailable`), and then nothing is changed.

`GET /api/social/connection` never asks Meta. It returns the stored accounts, with the last check's `problems`,
`tokenExpiresAt` and `instagramQuota`. Those three are the same for everyone who may see them, so they are kept in
memory from one check to the next and are empty after the API restarts, until the next check.

## Endpoints

| Endpoint | Permission | What |
|---|---|---|
| `GET /api/social/settings` | any of the three | `{ keepOriginals, retentionDays, minRetentionDays, maxRetentionDays, updatedAt }`; `updatedAt` is null while the defaults apply |
| `PUT /api/social/settings` | `social:publish` | `{ keepOriginals, retentionDays }`, both each time |
| `GET /api/social/connection` | any of the three | `{ configured, accounts, problems, tokenExpiresAt, instagramQuota, checkedAt }`. `configured` is false, and the rest empty, until Meta's settings are on the server. An account is `{ id, platform, externalId, name, username, status, statusNote, lastCheckedAt }` |
| `POST /api/social/connection/check` | `social:publish` | Asks Meta and answers the same shape. `503 social_not_configured` until the server's settings are in |

## Talking to Meta

`MetaGraphClient` (`IMetaClient`):
- Every call names the Graph API version (`Social:Meta:GraphVersion`).
- **The token travels in the `Authorization` header**, and every call made with it carries an `appsecret_proof` (the
  token's HMAC-SHA256 under the app secret), so a leaked token alone is refused once the app requires the proof (Meta
  app, App settings, Advanced, "Require app secret").
- **Nothing about its requests is logged by the HTTP client factory** (`RemoveAllLoggers`): the token inspection has
  the token in its address. The client logs Meta's status, error code, type and trace id only.
- **Failures:** a refusal (a `4xx` with Meta's error) is a `MetaRefusedException` for the service to explain. A `5xx`,
  a `429`, Meta's own limit codes (4, 17, 32, 613), a timeout or an answer that isn't JSON is
  `503 social_unavailable`. Nothing is retried.
- The integration tests use `FakeMeta` and never call Meta. `MetaGraphClientTests` checks the requests it builds and
  how it reads Meta's answers, against a stub.

## Configuration (`Social:Meta`)

| Setting | Default | Notes |
|---|---|---|
| `Enabled` | `false` | With it on, the API doesn't start without the four values below. `META_ENABLED` in the server's `.env` |
| `AppId` | empty | The Meta app's ID, a number. `META_APP_ID` |
| `AppSecret` | empty | **Secret.** User secrets locally, `META_APP_SECRET` in the server's `.env` |
| `AccessToken` | empty | **Secret.** The system user's access token (or a Page token that doesn't expire). User secrets locally, `META_ACCESS_TOKEN` in the server's `.env` |
| `PageId` | empty | The Facebook Page's ID, a number. The Instagram account is the one linked to it. `META_PAGE_ID` |
| `GraphVersion` | `v27.0` | The Graph API version every call names. Meta keeps a version for about two years |
| `TimeoutSeconds` | `15` | How long one call to Meta may take (1 to 60) |

### Setting it up

1. **In Meta** (once):
   - a business portfolio (business.facebook.com) that owns everything;
   - the company's Facebook Page, created inside it;
   - the Instagram account switched to a professional (Business) account and linked to the Page;
   - a Meta app of the portfolio, with the use cases "Manage everything on your Page" and "Manage messaging & content
     on Instagram" (the **Facebook Login** setup), and the permissions `pages_show_list`, `pages_read_engagement`,
     `pages_manage_posts`, `instagram_basic`, `instagram_content_publish` and `business_management`;
   - a **system user** (Business settings, System users) with the Admin role, given the app, the Page and the Instagram
     account, and a token generated for it with those permissions.

   Posting to the company's own Page and Instagram account needs no App Review: Standard Access covers people with a
   role on the app, and the system user has one.
2. **The API.** The secret and the token never go into a chat, an issue or the repository.
   - Locally (cmd):

     ```bat
     dotnet user-secrets set "Social:Meta:AppId" "<app id>" --project ID-Indetails.api
     dotnet user-secrets set "Social:Meta:AppSecret" "<app secret>" --project ID-Indetails.api
     dotnet user-secrets set "Social:Meta:AccessToken" "<access token>" --project ID-Indetails.api
     dotnet user-secrets set "Social:Meta:PageId" "<page id>" --project ID-Indetails.api
     dotnet user-secrets set "Social:Meta:Enabled" "true" --project ID-Indetails.api
     ```
   - On the server: `META_APP_ID`, `META_APP_SECRET`, `META_ACCESS_TOKEN`, `META_PAGE_ID` and `META_ENABLED=true` in
     `.env`, then `docker compose -f docker-compose.prod.yml up -d api` (or run Deploy).
3. **Check it:** Social media, Settings, "Check connection". Both accounts should read `ok`.
4. **Changing the token:** generate a new one, put it in `.env`, restart the API as above, check the connection, then
   revoke the old one in Meta.

## What Meta allows (for the phases to come)

Read from Meta's developer documentation on 3 December 2026. Its own pages disagree on some numbers, so the ones
marked "to settle" will be settings, not constants, and the first real posts settle them.

- **Instagram pictures** must be JPEG, at most 8 MB, 320 to 1440 px wide, with a shape between 4:5 and 1.91:1 (9:16 for
  a story). Meta downloads each from a public address, so Hourline will hand it a short-lived signed link.
- **Instagram reels:** MP4 or MOV, H.264 or HEVC with AAC sound, 23 to 60 fps, at most 1920 px wide, 3 seconds to 15
  minutes, at most 300 MB. **Facebook reels:** 9:16, at least 540 × 960, 3 to 90 seconds.
- **Instagram has no scheduling**, and a prepared post (a container) expires after 24 hours. Hourline schedules every
  platform itself.
- **Limits:** Instagram publishes 50 posts in 24 hours through the API (one guide says 100: to settle) and prepares
  400 containers; a carousel is one post of up to 20 items (older pages say 10: to settle). Facebook takes 30 reels in
  24 hours.
- **Captions on Instagram:** 2,200 characters, 30 hashtags, 20 mentions. Alt text on pictures, up to 1,000 characters.
- **Not available through the API:** filters, licensed music, shopping tags, and a story's link, poll and location
  stickers. Instagram's API can't delete a post.

## What is built, and what comes next

| Phase | What | State |
|---|---|---|
| 1. Foundations | The domain, its permissions, the settings and the connection to Meta | **Built** |
| 2. Library | Pictures and videos in the content store (originals, working copies, thumbnails), and the daily clean-up | Next |
| 3. Posts and publishing pictures | Posts, a target per platform, the checks, Publish now | |
| 4. Scheduling, approval and the Calendar | The publishing job, the approval steps, notifications | |
| 5. Image editor | Crop to each platform's shape, light and colour, text, the logo | |
| 6. Proton | Its read tools, describing media, planning a project's posts, its cards | |
| 7. Video | Reels and video stories, rendered with ffmpeg | |
| 8. Permission-request PDF | A letter asking a client's permission to share their project; never required | |
| 9. Analytics | Each platform's figures brought into Hourline, with a page and a Proton tool | |

**Proton** doesn't read or change anything here yet ([proton.md](proton.md), "Social media isn't covered yet").
