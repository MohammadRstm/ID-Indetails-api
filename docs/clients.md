# Clients

A client belongs to one domain. The rules live in `Business/Clients/ClientRules.cs`.

## Endpoints

| Method and path | Needs | Purpose |
|---|---|---|
| `GET /api/clients?search=&archived=&includeArchived=&domain=&filter=&sort=name&page=1&pageSize=25` | `client:view` | Client list, A to Z unless sorted. Archived clients only with `archived=true`, or alongside the others with `includeArchived=true`. `search` matches name, organisation, label, note and contact details |
| `GET /api/clients/overview?domain=` | `client:view` | The client list's header figures: clients (not archived), archived, with active work, without projects, added this month, the newest client, and the last 13 months' growth (clients on the books at each month end, archived included, and who was added). The money figures come from `GET /api/finance/{domain}/clients` ([finance.md](finance.md)) |
| `GET /api/clients/{id}` | `client:view` | A client with its contacts and project count, and its work for callers with `work_entry:view_all` |
| `POST /api/clients` | `client:create` | Adds a client. `domainCode` is needed only by callers who see both domains |
| `POST /api/clients/check` | `client:view` | `{ domainCode, name, contacts: [{ kind, value }], exceptClientId }`: while the form is filled in, whether another client of the domain has the name (`nameTaken`, allowed) or holds one of the contacts (`contactTakenBy`, which saving would refuse with `409 contact_taken`). Nothing is saved |
| `PUT /api/clients/{id}` | `client:manage` | Replaces every field and the whole contact list |
| `POST /api/clients/{id}/archive`, `/restore` | `client:manage` | Hides or shows the client. Its projects and history are unchanged |
| `DELETE /api/clients/{id}` | `client:manage` | Only while no project uses the client (`422 client_has_projects`); archive it instead |

With `financial:view`, list rows and the client carry `money`, the client's money across their projects, and the client also carries `projectMoney`, each project's money. Without it these fields are left out. See [finance.md](finance.md).

A client of a domain the caller can't see reads as `404`. Adding one in such a domain is `403`.

## The client list and page

- **`filter`:** `active` (with an active or on-hold project), `owing` (still owing on a project, invoiced or not) or `empty` (no projects).
- **`sort`:** `name` (A to Z, the default), `projects`, `hours` and `activity` (most recent work first; a client without work counts from when it was added), or by money: `revenue`, `profit`, `margin` (unknown margins last) and `outstanding` (what they still owe, `billing.owed`), each highest first.
- **Money:** the money sorts and the `owing` filter need `financial:view` (`403` otherwise). They need every matching client's money, so those clients are loaded, sorted and paged together in one batched load.
- **`work`** on each row (`work_entry:view_all` only): the minutes logged on the client's projects and when the latest work started.
- **`work`** on the client page (`work_entry:view_all` only): all-time minutes, entries and contributors, the minutes of the last 12 months ending with this one, and the 8 people who logged the most time for the client. Only Design logs work, so an Execution client's are zero.

## Rules

- **Name** and **label** are required. The display name is the organisation when there is one, otherwise the name.
- **At least one contact** (email or phone), at most 20. Only phones can be WhatsApp contacts.
- **Primary contact:** exactly one. The one marked, or else the first.
- **A contact belongs to one client per domain**, archived clients included. Emails are compared ignoring case and spaces, phones by their digits only. A second client with the same contact is `409 contact_taken`.
- **The same name** is allowed (two people can share a name). The response's `nameSharedWithAnotherClient` flags it so the client can warn.

- **Lives in:** `countryCode`, optional, an ISO 3166 country code (`LB`, `AE`, `FR`...). It says where the client
  lives, not their nationality: Meta targets ads by country, and the boost suggestions offer the countries a type's
  clients live in ([social-media.md](social-media.md#worth-boosting)). Nationality and a bio are deliberately not kept.
- **How they found us:** `source`, optional: `referral`, `instagram`, `facebook`, `website`, `lead_ad`, `walk_in` or
  `other`. A client a lead is linked to gets `lead_ad` when it has no source yet. Like every client field, an edit
  replaces both: left out, they are cleared.

## Activity

`client_added`, `client_updated`, `client_archived`, `client_restored`, `client_deleted` (with the name in the payload). The client is the event's subject (`subject_type = 'client'`), and `activity_events.client_id` is left empty.

`activity_events.client_id` is a restricting foreign key.
- **Where it is set:** only on a deleted project's trace (`project_deleted`, see [projects.md](projects.md)). That is how the trace still shows under its client once the project row is gone.
- **When the client is deleted:** those events are unlinked (`client_id` set to null) first, in the same transaction. The activity stays, and the client can go. Before this, deleting a client whose project had been deleted failed with a 500.
