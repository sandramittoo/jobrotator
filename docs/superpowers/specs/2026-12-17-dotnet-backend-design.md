# Job Rotator backend (.NET) design

Date: 2026-12-17
Status: approved by Kimani 2026-12-17 (Rust version); language switched to .NET by Kimani the same day.
Supersedes the stack choice in `2026-12-17-rust-backend-design.md`; everything else carries over.

## Intent

Job Rotator is going from a demo to a real product for Sandra Mittoo's company. Today the whole platform
(members, employers, openings, the rotation line, buyouts, sign-in) lives in each visitor's browser
(`src/lib/platform/store.ts`, localStorage). That means nothing is shared between people, anyone can read
anyone's data, and nothing survives a cleared browser. The backend makes every part of it real: one shared
database, real accounts, the rotation running on the server, and private data only reaching the people
allowed to see it.

Kimani wants everything done, not a slice: full parity with the demo plus the parts the demo only fakes
(file uploads, payments, saved form submissions).

## Goals

- A REST API, written by us in C# on .NET, that every dashboard and form talks to.
- Real accounts for members, employers and admins through Clerk.
- The rotation (queue building, offers, 48-hour expiry, accept/decline, buyouts) enforced on the server so
  it is the same for everyone and cannot be tampered with from a browser.
- Each role sees only what it should (see Privacy).
- CVs and credential proof stored as real files, readable only by the owner and admins.
- Every website form saved to the database as well as emailed.
- Payments recorded: advertising packages (one-off) and member plans (monthly), in Stripe test mode until
  Sandra's company finishes Stripe signup.
- The site's screens stay as they are; only the data layer underneath them changes.

## Non-goals

- No change to the look of the site or the dashboards beyond what real data needs (loading and error states).
- No mobile app, no JMD/USD currency, no public referral or commission earnings (all parked earlier).
- No real-time push (websockets). Dashboards refresh on load, on action, and on a short poll.
- No automated payouts. A buyout is paid by Sandra's team outside the app; an admin marks it paid, as today.

## Anti-goals (would be a failure even if it works)

- A member's fair-chance status, groups, phone, email or credential proof reaching an employer or another
  member through any endpoint.
- Paying more moving anyone up the line. Plans never affect queue order.
- Two people both holding the same offer, or one person accepting two placements, because of a race.
- The site and the API disagreeing about a data shape and failing silently.

## Approaches considered

1. **TypeScript with Hono on Railway.** Reuses `rotation.ts`, the types and the zod schemas as they are;
   fastest to build. Cons: types vanish at runtime, higher memory, npm churn.
2. **Go on Railway.** Small, cheap, fast to compile; official Clerk SDK; `sqlc` for typed SQL. Cons:
   rewrite the rotation rules and keep TypeScript types in step by hand.
3. **Rust with Axum on Railway.** Strictest, fastest. Cons: slowest to write and build, no official Clerk
   SDK. Kimani picked this first; Task 1 was built on the `backend` branch, then he switched.
4. **C# on .NET 11 with ASP.NET Core on Railway (chosen).** Official SDKs for every service we use (Clerk,
   Stripe, Resend, Svix, AWS S3); JWT bearer auth built in, pointed at Clerk's issuer; EF Core migrations
   and LINQ over Postgres; strong typing; the site's TypeScript types are generated from the API's OpenAPI
   document so they cannot drift. Cons: the rotation rules are rewritten in C#; a heavier container
   (~100 MB memory) than Go or Rust; .NET 11 is a standard-term release (supported to late 2028), so a
   move to .NET 12 LTS is due in about a year.

Database: Railway Postgres (picked over Supabase-as-database to keep one dashboard and one bill).
Auth: Clerk (Kimani's call).

## Decided by Kimani

- C# / .NET API (ASP.NET Core), hosted on Railway.
- Railway Postgres.
- Clerk for sign-in.
- Our own REST API (not Supabase's).
- Scope: everything.

## Architecture

```
Browser (Next.js site on Vercel)
  │  Clerk session (cookie) ──► Clerk
  │
  └── fetch  https://api.<domain>/v1/...   Authorization: Bearer <Clerk session token from getToken()>
        │
        ASP.NET Core API on Railway ──► Railway Postgres (EF Core + Npgsql)
        │                           └─► Railway storage bucket (S3-compatible) for CVs and proof
        │                           └─► Resend (team and member emails)
        │                           └─► Stripe (checkout sessions, webhooks)
        │
        Same image, started as `worker` on a Railway cron every 5 minutes:
          expire offers, free members whose placement ended, re-run open queues
```

### Repo layout (my call)

The API lives in the same repo under `api/` so one PR can change the API and the screens together.
Railway builds from `api/` with its own Dockerfile. One web project plus one test project; the same
assembly runs as the web server, the cron worker (`worker`) or the admin CLI (`grant-admin`, `seed`)
depending on its first argument.

```
api/
  JobRotator.slnx
  Directory.Build.props        net11.0, nullable, warnings as errors
  src/JobRotator.Api/
    Program.cs                 host + command dispatch (serve | worker | grant-admin | seed)
    Config/                    options classes, validated on start
    Http/                      envelope, ApiException, problem mapping, endpoint filters
    Domain/                    enums + records mirroring src/lib/platform/types.ts
    Rotation/                  the rules from rotation.ts, pure static functions, unit tested
    Data/                      AppDbContext, entity configs, EF migrations
    Engine/                    transactional actions that change lines
    Auth/                      Clerk JWT setup, role policies, current-user accessor
    Endpoints/                 one static class per resource (MapGroup)
    Services/                  Storage (S3), Mail (Resend), Payments (Stripe), ClerkClient
  tests/JobRotator.Tests/      xUnit; unit tests + WebApplicationFactory against real Postgres
```

Generated TypeScript types land in `src/lib/api-types/` (checked in, regenerated by `npm run api:types`
from the OpenAPI document with `openapi-typescript`; a check script fails if stale).

### Auth (Clerk)

- The site uses `@clerk/nextjs` for sign-up/sign-in screens. Our existing sign-in, join and register pages
  keep their look; the password step is handed to Clerk components styled to match (or Clerk's hosted pages
  if styling fights us: builder's call after a spike).
- Role lives in Clerk `publicMetadata.role` (`member` | `employer` | `admin`) and is also stored on our
  `accounts` row, which is the source of truth for the API. The Clerk session token template includes the
  role so the API can reject early, but every handler re-checks against the database.
- The API verifies the bearer token with ASP.NET Core's JWT bearer handler, `Authority` = the Clerk issuer
  (keys from Clerk's OIDC metadata, cached and refreshed by the handler), checking `iss`, `exp`, `nbf`, and
  `azp` against the site's origins (a custom check on token validation).
- First sign-in after Clerk sign-up calls `POST /v1/members` or `POST /v1/employers`, which creates the
  profile row and links it to the Clerk user id, then sets the role in Clerk via the Clerk Backend API.
- Admins: Sandra and Kimani. Admin role is set by hand in the Clerk dashboard and mirrored by a one-off
  `POST /v1/admin/sync-role` or a seed migration (my call: a small CLI subcommand `api grant-admin <email>`).
- Clerk webhook (`user.deleted`, `user.updated` email change) keeps our email copy current; verified with
  Svix signatures.

### Data model (Postgres)

Mirrors `src/lib/platform/types.ts`, normalised where the demo nests arrays.

- `accounts` (clerk_user_id PK, role, member_id?, employer_id?, created_at)
- `members` (id uuid, name, email, phone, location, any_location, headline, about, kinds text[], hours,
  available_from date, groups text[], referred_by, plan, status, joined, last_placed)
- `member_skills` (member_id, rank 0..2, field, title, years), unique (member_id, rank)
- `credentials` (id, member_id, kind, name, issuer, year, verified bool, proof_key?, proof_name, proof_type,
  proof_size, uploaded_at)
- `placements` (id, member_id, opening_id?, title, employer_name, start, end?, reference bool, hired bool)
- `employers` (id, name, contact, email, location, joined)
- `openings` (id, employer_id, title, field, kind, cover_reason?, location, workplace, hours, start, end?,
  pay_amount?, pay_period?, summary, requirements text[], required_credentials text[], spots, status,
  posted, origin)
- `queue_entries` (opening_id, member_id, tier, same_city, state, offered_at?, respond_by?, responded_at?,
  position), PK (opening_id, member_id)
- `buyouts` (id, member_id, employer_id, opening_id?, role, amount_cents, message, status, created_at,
  responded_at?, paid_at?)
- `subscriptions` (member_id, plan, stripe_customer_id, stripe_subscription_id, status, current_period_end)
- `payments` (id, kind 'advert' | 'membership', stripe_session_id, amount_cents, currency, status,
  employer_id?, member_id?, plan_id, created_at)
- `submissions` (id, kind 'contact' | 'sponsor' | 'startup' | 'talent' | 'subscribe' | 'apply', payload
  jsonb, file_key?, email_sent bool, created_at)
- `applications` (id, job_id, name, email, phone, cover_note, cv_key?, built_cv jsonb?, created_at)

Enums (status, state, kind, plan, role) are Postgres enums matching the C# enums. Money is integer cents.
Times are `timestamptz`; dates are `date`.

### The rotation on the server

`rotation.ts` is ported to `api/src/JobRotator.Api/Rotation/` as pure static functions with the same names and the same tests
(port every case from the existing behaviour; write the tests first from the TypeScript as the oracle).

Every action that changes the line runs in one database transaction with `SELECT ... FOR UPDATE` on the
affected opening rows (and the member row for accept), so two accepts or a decline racing the worker cannot
both win. Actions:

- post opening → build queue, advance (offer to the first `spots` eligible people)
- respond to offer → accept: place member, withdraw their other offers, re-run; decline: next person
- set opening status → pause/close withdraws open offers back to waiting
- update member / set member status → re-run open queues that the member could join or leave
- respond to buyout → accept: member hired, leaves every line, their offers pass on
- worker tick → expire offers past `respond_by`, free members whose last placement ended, re-run

"Re-run all open openings" (the demo's `rerun`) is fine at this size but is scoped to openings the change
can affect where that is cheap to know (same field or a member's skills). Builder's call on the exact scope,
as long as the result equals a full re-run (test this).

### API surface (v1, JSON, `{ ok, ... }` envelope like today's routes)

Public (no sign-in):
- `GET /v1/jobs` — open posted openings as job-board listings (employer name, no queue)
- `GET /v1/jobs/:id`
- `POST /v1/forms/{contact,sponsor,startup,talent,subscribe}` — saved + emailed
- `POST /v1/applications` — multipart with CV file or built CV JSON
- `POST /v1/checkout/advert` — Stripe Checkout for advertising packages
- `POST /v1/webhooks/stripe`, `POST /v1/webhooks/clerk` — signature verified

Member:
- `POST /v1/members` (create own profile after Clerk sign-up), `GET/PATCH /v1/me/member`
- `POST /v1/me/member/status` (pause / available)
- `POST /v1/me/credentials`, `DELETE /v1/me/credentials/:id`, `POST /v1/me/credentials/:id/proof`
  (multipart, PDF/JPEG/PNG, 5 MB)
- `GET /v1/me/offers`, `POST /v1/me/offers/:openingId` `{ accept }`
- `GET /v1/me/lines` (my place in each line I am in)
- `GET /v1/me/buyouts`, `POST /v1/me/buyouts/:id` `{ accept }`
- `POST /v1/me/subscription/checkout` (Stripe subscription for the chosen plan; volunteer plan is free)

Employer:
- `POST /v1/employers`, `GET/PATCH /v1/me/employer`
- `GET/POST /v1/me/openings`, `PATCH /v1/me/openings/:id/status`
- `GET /v1/me/openings/:id/line` — the line for my opening, with member **first name, skills, tier,
  city match, state** only
- `GET /v1/me/placed` — people placed with me (name, role, dates) for buyouts
- `POST /v1/me/buyouts`, `GET /v1/me/buyouts`

Admin:
- `GET /v1/admin/overview` (counts, activity feed)
- `GET /v1/admin/members`, `GET /v1/admin/members/:id`, `PATCH /v1/admin/members/:id`
- `POST /v1/admin/credentials/:id/verify` `{ verified }`, `GET /v1/admin/credentials/:id/proof` (short-lived
  signed URL)
- `GET /v1/admin/employers`, `GET /v1/admin/openings`, `POST /v1/admin/openings` (post for an employer),
  `PATCH /v1/admin/openings/:id/status`
- `GET /v1/admin/buyouts`, `POST /v1/admin/buyouts/:id/paid`
- `GET /v1/admin/submissions`, `GET /v1/admin/applications` (+ CV signed URL), `GET /v1/admin/payments`

The builder may rename paths; the rules (who can call what, what each returns) are the contract.

### Privacy

- Employers never receive: email, phone, groups (incl. fair-chance), referred_by, credential proof, plan,
  or anyone outside their own openings' lines and placements. Employer line views are built from a
  dedicated DTO, not by trimming the member struct.
- Members see only their own data, their place in lines, and their own offers and buyouts.
- Admins see everything. Every admin read of credential proof or a CV is logged (`audit_log` table:
  who, what, when).
- Files are private in the bucket; only the API hands out signed URLs valid for 5 minutes.
- CORS allows only the site's origins.

### Site changes

- Replace `src/lib/platform/store.ts` internals with an API client that keeps the same `platform.*` names
  and arguments where it can, plus SWR (or React Query: builder's call) for reads, so screens change little.
  `usePlatform()` gives way to per-screen hooks (`useMyMember`, `useMyOpenings`, ...) since no one
  downloads the whole state any more.
- Sign-in/join/register move to Clerk underneath; our page shells stay.
- Forms post to the API instead of Next.js routes; the Next.js routes are deleted once the API serves them.
- The demo store is kept behind `NEXT_PUBLIC_DEMO=1` for a demo deployment (my call: so Sandra can still
  show prospects a filled-in system without touching real data). `resetDemo` exists only there.
- Job board: sample listings from `src/data/jobs.ts` stay, labelled as sample, alongside real posted
  openings from `GET /v1/jobs` (my call; Sandra can ask to drop them).

### Payments

- Advertising packages: Stripe Checkout (one-off) created by the API; `checkout.session.completed` webhook
  records a `payments` row and marks the employer's listing as featured/standard for 30 days.
- Member plans: Stripe subscription (monthly, CAD). Webhook updates `subscriptions`. Kimani decided no paid plan is
  needed to receive offers: subscription status only affects billing, never the line.
- Test mode keys only until Sandra's Stripe account is live; switching is env vars only.

### Email

Resend, as today (`src/lib/email.ts` behaviour ported): team inbox gets every form and application. A send
failure does not lose the submission: the row is saved first and `email_sent` records the result.
Member-facing emails (an offer arrived, an offer is about to expire, a buyout offer) are in scope: plain
text + simple HTML, sent from the worker and actions.

### Environments and deploy

- Railway project `jobrotator` with two environments: `production` and `staging`. Each has Postgres, the
  API service, the worker cron service, and a bucket.
- API domain: `api.jobrotator.com` once Sandra's GoDaddy DNS points at Vercel/Railway; Railway's generated
  domain until then.
- EF Core migrations run on API start inside a Postgres advisory lock.
- Staging gets a seed command that loads the demo's sample members/employers/openings.

### Testing

- xUnit. Integration tests use `WebApplicationFactory` against a real Postgres (Testcontainers), reset
  between tests with Respawn.
- Rotation: unit tests ported case-by-case from the TypeScript behaviour, written first.
- Every endpoint: integration tests against real Postgres covering the role rules (an employer asking for
  another employer's line gets 404; a member asking for another member gets 404).
- A concurrency test: two accepts on the last spot, exactly one wins.
- Privacy test: serialise every employer-facing response and assert none of the forbidden fields appear.
- Site: type-check against generated types; one Playwright run through join → offer → accept against
  staging.

### Constraints

- Copy rules on the site still apply: no em dashes, no invented facts about the company.
- No Claude credit in commits on this repo.
- Stripe production waits on Sandra's company signup; Clerk production instance needs a real domain.

## Answered

- No paid plan is needed to receive offers (Kimani, 2026-12-17). Billing never touches the rotation.

## Left to the builder

Exact paths and DTO names, SWR vs React Query, Clerk components vs hosted pages, the precise re-run scope,
package choices beyond those named (keep the list small), log format.
