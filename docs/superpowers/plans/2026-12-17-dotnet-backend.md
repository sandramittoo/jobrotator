# Job Rotator .NET Backend Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the browser-only demo store with a real C#/.NET REST API, Postgres database, Clerk sign-in, file storage, payments and email, with the site's screens unchanged.

**Architecture:** One ASP.NET Core project in `api/src/JobRotator.Api` runs as the web server, the 5-minute cron worker (`worker`) or an admin CLI (`grant-admin`, `seed`), chosen by its first argument. Data lives in Railway Postgres through EF Core + Npgsql. The rotation rules from `src/lib/platform/rotation.ts` are ported to pure static C# functions, and every line-changing action runs in one transaction with row locks. The Next.js site on Vercel signs people in with Clerk and calls the API with the Clerk session token; its TypeScript types are generated from the API's OpenAPI document.

**Tech Stack:** .NET 11 (`net11.0`, SDK 11.0.101), ASP.NET Core Minimal APIs, EF Core 11 + `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.OpenApi` + `Microsoft.Extensions.ApiDescription.Server` (OpenAPI file at build), FluentValidation, `AWSSDK.S3`, `Stripe.net`, `Resend`, `Svix`, `Clerk.BackendAPI`; tests: xUnit v3, `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers.PostgreSql`, Respawn. Site: Next 16, `@clerk/nextjs`, SWR, `openapi-typescript`.

**Spec:** `docs/superpowers/specs/2026-12-17-dotnet-backend-design.md`

## Global Constraints

- Every response uses the envelope `{ "ok": true, ... }` or `{ "ok": false, "message": string, "errors"?: { field: string } }`, matching `src/lib/api.ts`. This includes 404, 405, 401, 403, 413 and model-binding failures.
- JSON is camelCase; enums serialise as the exact strings used in `src/lib/platform/types.ts` and `src/data/jobs.ts` (e.g. `"fair-chance"`, `"On-site"`, `"Customer Service"`, `"Sick day"`).
- Money is integer cents (`long`) in the database and API; currency `CAD`.
- Times are `timestamptz` / `DateTimeOffset` (UTC, ISO 8601 in JSON); dates are `date` / `DateOnly` (`YYYY-MM-DD`).
- Business timezone is `America/Toronto` for anything that turns a date into a moment (the TS rule uses `${start}T08:00:00` local).
- `OfferHours = 48`. Offer window: 2 hours if the work starts within 12 hours, else `min(48, max(4, floor(hoursUntilStart / 2)))`.
- The membership plan never changes anyone's place in a line. No paid plan is needed to receive offers.
- Employers never receive a member's email, phone, groups, referredBy, plan, credential proof, or any member outside their own openings' lines and placements.
- Uploads: PDF, JPEG or PNG only (DOCX also allowed for CVs), 5 MB max, checked by magic bytes not file name.
- Signed file URLs are valid for 5 minutes. Every admin read of a CV or proof writes an `audit_log` row.
- CORS allows only origins in `ALLOWED_ORIGINS`.
- Secrets never appear in logs (no logging of config objects or connection strings).
- Site copy: no em dashes, no invented facts about the company.
- Commits on this repo carry no Claude attribution or Co-Authored-By lines.
- Stripe stays on test keys until Sandra's company finishes signup; switching is env vars only.
- Nothing in production may run on the in-memory Storage or Mailer: startup fails if their real settings are missing outside Development/Testing.

## Review Focus

1. **Server clock vs Toronto:** Railway runs in UTC. An opening starting tomorrow must get the same answer window as the demo, computed from 08:00 Toronto time. Test pinned in Task 4.
2. **Accepting an offer that has already run out:** accepting after `respondBy` but before the worker runs returns 409 "This offer has ended." and the line moves on. Test pinned in Task 11.
3. **Pausing while holding an offer:** a member who pauses (or is paused by an admin) has their offers passed to the next person at once. Test pinned in Task 11.
4. **A renamed file:** a `.exe` renamed to `cv.pdf`, or a 6 MB PDF, gets a clear 422/413 envelope and nothing is stored. Tests pinned in Tasks 9 and 16.
5. **Onboarding twice:** a Clerk user who already has a member profile calling `POST /v1/members` again, or then `POST /v1/employers`, gets 409 and no second profile. Tests pinned in Tasks 8 and 10.

---

## File structure

```
api/
  JobRotator.slnx  Directory.Build.props  Dockerfile  .dockerignore  global.json
  src/JobRotator.Api/
    JobRotator.Api.csproj  Program.cs  appsettings.json  appsettings.Development.json
    Config/AppOptions.cs           options + validation
    Http/Envelope.cs  ApiException.cs  ErrorHandling.cs  ValidationFilter.cs
    Domain/Enums.cs  Models.cs  Dtos.cs
    Rotation/Eligibility.cs  Queue.cs  BusinessClock.cs
    Data/AppDbContext.cs  Entities/*.cs  Migrations/*
    Engine/RotationEngine.cs  OfferEvent.cs
    Auth/ClerkAuth.cs  CurrentUser.cs  Policies.cs
    Endpoints/{Health,Public,Members,Credentials,Employers,Offers,Buyouts,Admin,Forms,Payments,Webhooks}Endpoints.cs
    Services/Storage.cs  Mail.cs  MailTemplates.cs  Payments.cs  ClerkClient.cs  FileSniffer.cs
    Commands/Worker.cs  GrantAdmin.cs  Seed.cs
  tests/JobRotator.Tests/
    JobRotator.Tests.csproj
    Infrastructure/ApiFactory.cs  TestTokens.cs  Fixtures.cs  PostgresFixture.cs
    Rotation/*.cs  Api/*.cs
scripts/export-seed.ts  scripts/api-types.sh
src/lib/api-types/api.d.ts       generated
src/lib/apiClient.ts  src/lib/platform/remote.ts  src/lib/platform/index.ts  src/proxy.ts
```

Tests need Docker running (Testcontainers starts `postgres:17` itself). Run everything with `cd api && dotnet test`.

---

### Task 1: Solution skeleton, config, envelope, health

**Files:**
- Create: `api/JobRotator.slnx`, `api/Directory.Build.props` (`net11.0`, `Nullable enable`, `TreatWarningsAsErrors true`, `ImplicitUsings enable`), `api/global.json` (SDK 11.0.101, rollForward latestFeature), `api/src/JobRotator.Api/{JobRotator.Api.csproj,Program.cs,appsettings.json}`, `Config/AppOptions.cs`, `Http/{Envelope.cs,ApiException.cs,ErrorHandling.cs}`, `Services/{Storage.cs,Mail.cs}` (interfaces + in-memory impls only), `Endpoints/HealthEndpoints.cs`, `api/Dockerfile`, `api/.dockerignore`, `api/tests/JobRotator.Tests/{JobRotator.Tests.csproj,Infrastructure/PostgresFixture.cs,Infrastructure/ApiFactory.cs,Api/HealthTests.cs}`
- Modify: `.gitignore` (`api/**/bin`, `api/**/obj`)

**Interfaces:**
- Produces:
  - `AppOptions` bound from env (double-underscore or flat names): `DATABASE_URL` (Railway style `postgres://user:pass@host:port/db`, converted to an Npgsql connection string), `ALLOWED_ORIGINS` (comma list, each must parse as an absolute http(s) URI or startup fails naming it), `CLERK_ISSUER`, `CLERK_AUTHORIZED_PARTIES`, `CLERK_SECRET_KEY`, `CLERK_WEBHOOK_SECRET`, `S3_BUCKET`, `S3_ENDPOINT`, `S3_REGION`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`, `RESEND_API_KEY`, `EMAIL_FROM` (default `Job Rotator <onboarding@resend.dev>`), `CONTACT_INBOX`, `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`, `SITE_URL`, `PORT` (default 8080). Validated with `ValidateOnStart`; a missing required value fails startup with its name. `AppOptions.ToString()` never prints secrets.
  - `Envelope.Ok(object? body = null) -> IResult` (merges `ok: true` into the body's properties), `Envelope.Fail(int status, string message, IDictionary<string,string>? errors = null) -> IResult`.
  - `ApiException(int status, string message, IDictionary<string,string>? errors = null)` with factories `BadRequest`, `Validation`, `NotFound()`, `Conflict(msg)`, `Forbidden()`, `TooLarge(msg)`, `Upstream(msg)`.
  - `ErrorHandling`: exception handler + `UseStatusCodePages` so every non-2xx (including 401/403/404/405/413 and `BadHttpRequestException`) is an envelope; unhandled exceptions log and return 500 "Something went wrong. Please try again."
  - `IStorage { Task PutAsync(string key, Stream content, string contentType, CancellationToken ct); Task<string> SignedGetUrlAsync(string key, TimeSpan ttl, CancellationToken ct); Task DeleteAsync(string key, CancellationToken ct); }` + `MemoryStorage` (inspectable `Count`, `Get(key)`).
  - `record MailAttachment(string FileName, byte[] Content)`, `record MailMessage(IReadOnlyList<string> To, string Subject, string Html, string Text, string? ReplyTo, IReadOnlyList<MailAttachment> Attachments)`, `IMailer { Task SendAsync(MailMessage m, CancellationToken ct); }` + `MemoryMailer` (`Sent` list).
  - `Program` exposes `public partial class Program;` for `WebApplicationFactory`. Request body limit 6 MB. CORS policy from `ALLOWED_ORIGINS`. Routes under `/v1`.
  - Tests: `PostgresFixture` (one Testcontainers `postgres:17` per test run, xUnit assembly fixture), `ApiFactory : WebApplicationFactory<Program>` (environment `Testing`, test connection string, `MemoryStorage` and `MemoryMailer` registered as singletons and exposed as properties, Respawn reset per test).

- [ ] **Step 1: Write the failing tests** `Api/HealthTests.cs`:

```csharp
[Fact] public async Task Health_reports_ok()      // GET /v1/health → 200, body == {"ok":true,"db":"up"}
[Fact] public async Task Unknown_route_is_enveloped_404() // GET /v1/nope → 404, body.ok == false, body.message non-empty
[Fact] public async Task Wrong_method_is_enveloped_405()  // DELETE /v1/health → 405, body.ok == false
[Fact] public async Task Cors_allows_only_configured_origins() // Origin listed → ACAO header echoes it; other origin → no ACAO
```
plus unit tests in `Config` for: missing `DATABASE_URL` fails naming it; bad origin fails naming it; `postgres://u:p@h:5432/db` converts to `Host=h;Port=5432;Username=u;Password=p;Database=db`.

- [ ] **Step 2: Run** `cd api && dotnet test` — Expected: build fails (types missing).
- [ ] **Step 3: Implement.** `Program.cs`: if `args[0]` is `worker`, `grant-admin` or `seed`, run that command (stubs printing "not implemented" until their tasks) and exit; otherwise build and run the web host. Production guard: outside `Development`/`Testing`, startup fails if S3 or Resend settings are missing (memory impls only in those two environments). Dockerfile: `mcr.microsoft.com/dotnet/sdk:11.0` publish → `mcr.microsoft.com/dotnet/aspnet:11.0`, `ENTRYPOINT ["dotnet","JobRotator.Api.dll"]`, `ENV ASPNETCORE_HTTP_PORTS=8080`.
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass, no warnings. `docker build -t jr-api api` — Expected: image builds.
- [ ] **Step 5: Commit** `git add api .gitignore && git commit -m "api: .NET skeleton, config, envelope, health"`

---

### Task 2: Domain types and TypeScript generation

**Files:**
- Create: `Domain/{Enums.cs,Models.cs,Dtos.cs}`, `scripts/api-types.sh`, `src/lib/api-types/api.d.ts` (generated), `tests/.../Domain/JsonShapeTests.cs`
- Modify: `JobRotator.Api.csproj` (OpenAPI document generated on build to `api/openapi/v1.json`), `package.json` (`api:types`, `api:types:check`; devDependency `openapi-typescript`)

**Interfaces:**
- Produces:
  - Enums with exactly the TS values via `[JsonStringEnumMemberName("...")]` and `JsonStringEnumConverter` registered globally: `Role`, `Category` (from `CATEGORIES` in `src/data/jobs.ts`), `Location` (`LOCATIONS`), `PayPeriod`, `WorkKind`, `Group`, `CredentialKind`, `Hours { Full, Part, Either }`, `OpeningHours { Full, Part }`, `Workplace`, `CoverReason`, `MemberStatus`, `OpeningStatus`, `QueueState`, `BuyoutStatus`, `MembershipId`, `Origin`.
  - Records mirroring `src/lib/platform/types.ts` field-for-field: `Skill`, `ProofMeta`, `Credential`, `Placement`, `Member`, `Employer`, `Pay(long Amount, PayPeriod Period)`, `QueueEntry`, `Opening`, `Buyout`. Ids `Guid`, timestamps `DateTimeOffset`, dates `DateOnly`.
  - Employer-facing DTOs: `LineEntry(string FirstName, IReadOnlyList<Skill> Skills, int Tier, bool SameCity, QueueState State, DateTimeOffset? OfferedAt, DateTimeOffset? RespondBy)`, `PlacedPerson(Guid MemberId, string FirstName, string Title, DateOnly Start, DateOnly? End)`.
  - `api:types`: `dotnet build api` (writes `api/openapi/v1.json`) then `npx openapi-typescript api/openapi/v1.json -o src/lib/api-types/api.d.ts`. `api:types:check`: runs it, fails if `git diff --exit-code src/lib/api-types` is non-empty.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] public void Enums_serialise_like_the_site()
// JsonSerializer.Serialize(Group.FairChance, Json.Options) == "\"fair-chance\""
// Workplace.OnSite → "\"On-site\"", Category.CustomerService → "\"Customer Service\"", CoverReason.SickDay → "\"Sick day\"", PayPeriod.Placement → "\"placement\""
[Fact] public void Member_round_trips_in_camel_case() // serialise a Member, assert keys "availableFrom", "referredBy", "lastPlaced"; deserialise back equal
```
- [ ] **Step 2: Run** `dotnet test --filter JsonShapeTests` — Expected: FAIL.
- [ ] **Step 3: Implement** (expose one shared `Json.Options` used by the host and tests).
- [ ] **Step 4: Run** tests (PASS), then `npm run api:types && npx tsc --noEmit` — Expected: generated file compiles.
- [ ] **Step 5: Commit** `git add api src/lib/api-types scripts package.json package-lock.json && git commit -m "api: domain types and generated TypeScript"`

---

### Task 3: Rotation eligibility

**Files:**
- Create: `Rotation/Eligibility.cs`, `tests/.../Rotation/EligibilityTests.cs`, `tests/.../Infrastructure/Fixtures.cs` (`Fixtures.Member(...)` and `Fixtures.Opening(...)` builders returning an eligible pair: available, primary skill Culinary, kinds [Cover], hours Either, Toronto, pay 2000 cents/hour, start in 7 days)

**Interfaces:**
- Produces (static class `Eligibility`):
  - `int? MatchTier(Member m, Opening o)` (0, 1, 2)
  - `IReadOnlyList<string> MissingCredentials(Member m, Opening o)`
  - `bool IsEligible(Member m, Opening o)`
  - `bool EligibleButForCredentials(Member m, Opening o)`

Port `rotation.ts` lines 33–85 exactly: loose name match (lowercase, strip non `[a-z0-9]`, equal or either contains the other, `have.Length > 2`), credential current when `Expires` is null or `>= opening.Start`.

- [ ] **Step 1: Write the failing tests** (each asserts the stated outcome):

```csharp
[Fact] Tiers_follow_skill_order()            // skills [Culinary, Tech, Finance]; Tech → 1; Healthcare → null
[Fact] Loose_certificate_names_match()       // holds "Food handler cert."; requires "Food Handler Certificate" → empty
[Fact] Expired_certificate_does_not_count()  // expires day before start → ["Food Handler Certificate"]
[Fact] Two_letter_names_never_match()        // holds "FH" → still missing
[Fact] Paused_member_is_not_eligible()
[Fact] Hours_must_fit_unless_either()        // member Part, opening Full → false; Either → true
[Fact] Not_available_yet()                   // AvailableFrom after Start → false
[Fact] Unpaid_roles_only_for_volunteers()    // Pay null + plan Standard → false; Groups [Volunteer] → true
[Fact] Volunteer_plan_never_gets_paid_roles()
[Fact] Reachability()                        // Ottawa vs Toronto on-site → false; AnyLocation → true; Remote → true
[Fact] Eligible_but_for_credentials_only_when_certs_missing()
```
- [ ] **Step 2: Run** `dotnet test --filter EligibilityTests` — Expected: FAIL (build).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — Expected: 11 passed.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: rotation eligibility rules"`

---

### Task 4: Rotation queue

**Files:**
- Create: `Rotation/{Queue.cs,BusinessClock.cs}`, `tests/.../Rotation/QueueTests.cs`

**Interfaces:**
- Produces:
  - `BusinessClock.Zone` = `TimeZoneInfo.FindSystemTimeZoneById("America/Toronto")`; `BusinessClock.StartOfWork(DateOnly d) -> DateTimeOffset` (08:00 Toronto); `BusinessClock.Today(DateTimeOffset now) -> DateOnly` (Toronto date).
  - Static class `Queue`: `const int OfferHours = 48`; `int OfferWindowHours(Opening o, DateTimeOffset now)`; `IComparer<Member> Compare(Opening o)` (tier, same city first, `LastPlaced ?? Joined` oldest first, `Joined` oldest first); `IReadOnlyList<QueueEntry> Build(Opening o, IReadOnlyList<Member> members)`; `Opening Advance(Opening o, DateTimeOffset now)`; `Opening Respond(Opening o, Guid memberId, bool accept, DateTimeOffset now)`; `Opening WithdrawOffers(Opening o, Guid memberId, DateTimeOffset now)` (= decline); `int? PlaceInLine(Opening o, Guid memberId)`; `QueueCounts Counts(Opening o)` with `record QueueCounts(int Waiting, int Offered, int Accepted, int Passed)`.
  - All functions are pure: they return new `Opening` records (`with` expressions), never mutate inputs.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Window_is_two_hours_for_same_day_cover()  // start today, now 07:00 Toronto → 2
[Fact] Window_caps_at_48()                       // start in 10 days → 48
[Fact] Window_is_half_the_time_left()            // start tomorrow, now today 08:00 Toronto → 12
[Fact] Window_uses_toronto_not_utc()             // now 2026-12-17T13:00Z (08:00 EST), start 2026-12-18 → 12
[Fact] Order_is_tier_then_city_then_wait_then_joined()
[Fact] Plan_never_changes_order()                // identical members on Student and Standard → ordered by Joined only
[Fact] Settled_entries_keep_their_place_and_new_matches_join_behind()
[Fact] Deleted_members_drop_from_settled()
[Fact] Advance_offers_up_to_spots()              // spots 2, 5 waiting → 2 offered
[Fact] Advance_expires_late_offers_and_offers_next() // RespondBy < now → Expired, RespondedAt == RespondBy; next Offered
[Fact] Filled_when_accepted_reaches_spots()
[Fact] Advance_ignores_non_open()
[Fact] Decline_moves_to_next()
[Fact] Place_in_line_counts_waiting_and_offered_only()
```
- [ ] **Step 2: Run** `dotnet test --filter QueueTests` — Expected: FAIL.
- [ ] **Step 3: Implement** per `rotation.ts` lines 18–183.
- [ ] **Step 4: Run** `dotnet test --filter Rotation` — Expected: all pass.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: rotation queue, offers and answer window"`

---

### Task 5: Database schema

**Files:**
- Create: `Data/AppDbContext.cs`, `Data/Entities/*.cs`, `Data/Migrations/*` (`dotnet ef migrations add Init`), `tests/.../Api/SchemaTests.cs`
- Modify: `Program.cs` (register `AppDbContext`; on `serve` start, apply migrations inside `pg_advisory_lock(4241)`)

Tables, columns and constraints exactly as the spec's Data model, plus:
- `queue_entries.reminded_at timestamptz null`, `queue_entries.position int not null`.
- `openings.featured_until timestamptz null`.
- `audit_log (id uuid pk, actor_clerk_id text, action text, target text, at timestamptz default now())`.
- `stripe_events (id text pk, received_at timestamptz default now())`.
- Postgres enums via Npgsql `MapEnum<T>("snake_case_name")` with the same string values as the JSON names (use `[PgName("...")]` on members).
- Snake_case table and column names (`UseSnakeCaseNamingConvention` from `EFCore.NamingConventions`).
- Unique index on `lower(email)` for members and employers; `accounts.clerk_user_id` primary key; check constraint: role admin, or exactly one of member_id/employer_id; `member_skills unique (member_id, rank)`, `rank between 0 and 2`; `buyouts.amount_cents > 0`; `openings.spots >= 1`; cascade deletes from skills/credentials/placements/queue_entries to their parent.
- Indexes: `queue_entries (member_id, state)`, `queue_entries (state, respond_by)`, `openings (status)`, `buyouts (member_id)`, `buyouts (employer_id)`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Emails_are_unique_ignoring_case()          // insert "Ana@x.com" then "ana@X.com" → DbUpdateException
[Fact] Deleting_a_member_removes_their_lines()    // member + opening + entry; delete member → 0 entries
[Fact] Enum_columns_store_site_strings()          // raw SQL select of a member's status returns "available"
```
- [ ] **Step 2: Run** `dotnet test --filter SchemaTests` — Expected: FAIL.
- [ ] **Step 3: Implement** entities, configuration, and the `Init` migration (`dotnet tool install --global dotnet-ef` if missing).
- [ ] **Step 4: Run** — Expected: PASS. Once committed, `Init` is frozen; later schema changes are new migrations.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: database schema"`

---

### Task 6: Data access and the engine

**Files:**
- Create: `Data/Mapping.cs` (entity ⇄ domain record), `Engine/{RotationEngine.cs,OfferEvent.cs}`, `tests/.../Api/EngineTests.cs`

**Interfaces:**
- Produces:
  - `record OfferEvent(Guid MemberId, Guid OpeningId, DateTimeOffset RespondBy)`.
  - `enum EngineError { NotFound, OfferEnded, NotOffered, AlreadyAnswered }` and `class EngineException(EngineError error)`.
  - `class RotationEngine(AppDbContext db, TimeProvider clock)` (scoped). Every public method opens a transaction, takes row locks with `FromSql($"SELECT * FROM openings WHERE id = ANY({ids}) ORDER BY id FOR UPDATE")` (and `members ... FOR UPDATE` for accept/status/buyout), runs the pure `Queue` functions, saves, commits, and returns the new offers:
    - `Task<IReadOnlyList<OfferEvent>> RerunAsync(CancellationToken ct)`
    - `Task<(Opening Opening, IReadOnlyList<OfferEvent> Offers)> PostOpeningAsync(NewOpening input, Origin origin, CancellationToken ct)`
    - `Task<IReadOnlyList<OfferEvent>> RespondToOfferAsync(Guid openingId, Guid memberId, bool accept, CancellationToken ct)` — throws `OfferEnded` (after marking expired and advancing, committed) when `RespondBy < now`; `NotOffered`/`AlreadyAnswered` otherwise.
    - `Task<IReadOnlyList<OfferEvent>> SetMemberStatusAsync(Guid memberId, MemberStatus status, CancellationToken ct)` — paused or hired withdraws their offers first.
    - `Task<IReadOnlyList<OfferEvent>> SetOpeningStatusAsync(Guid openingId, OpeningStatus status, CancellationToken ct)`
    - `Task<IReadOnlyList<OfferEvent>> RespondToBuyoutAsync(Guid buyoutId, Guid memberId, bool accept, CancellationToken ct)`
    - `Task<TickReport> TickAsync(CancellationToken ct)` with `record TickReport(int Expired, int Freed, IReadOnlyList<OfferEvent> Offers)` — free placed members whose last placement `End < BusinessClock.Today(now)`, then rerun.
  - `RerunAsync` is a full re-run of all open openings in this task.

- [ ] **Step 1: Write the failing tests** (use `FakeTimeProvider` from `Microsoft.Extensions.TimeProvider.Testing`):

```csharp
[Fact] Posting_offers_first_in_line()                       // 3 eligible, spots 1 → one OfferEvent for the best-ranked
[Fact] Accept_places_member_and_withdraws_other_offers()    // offered on A and B; accept A → Placed, placement row, B offered to next
[Fact] Two_accepts_on_last_spot_one_wins()
    // spots 1 with two Offered entries set up via SQL; two engines on two DbContexts run RespondToOfferAsync(accept) concurrently (Task.WhenAll)
    // exactly one succeeds, the other throws EngineException(NotOffered or AlreadyAnswered); accepted count == 1
[Fact] Tick_frees_members_whose_placement_ended()
[Fact] Pausing_opening_returns_offers_to_waiting()
[Fact] Engine_matches_full_rerun()                          // after a sequence of actions, RerunAsync returns no new offers and changes nothing
```
- [ ] **Step 2: Run** `dotnet test --filter EngineTests` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — PASS. Then `for i in $(seq 20); do dotnet test --no-build --filter Two_accepts_on_last_spot_one_wins -v q || break; done` — Expected: never fails.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: locked rotation engine"`

---

### Task 7: Clerk authentication

**Files:**
- Create: `Auth/{ClerkAuth.cs,CurrentUser.cs,Policies.cs}`, `tests/.../Infrastructure/TestTokens.cs`, `tests/.../Api/AuthTests.cs`

**Interfaces:**
- Produces:
  - `AddClerkAuth(this IServiceCollection, AppOptions)`: JWT bearer with `Authority = CLERK_ISSUER`, `ValidIssuer = CLERK_ISSUER`, `ValidateAudience = false`, `ValidAlgorithms = ["RS256"]`, `ClockSkew = 5s`; `OnTokenValidated` rejects a present `azp` not in `CLERK_AUTHORIZED_PARTIES`.
  - Policies `"member"`, `"employer"`, `"admin"`: authenticated and an `accounts` row with that role (looked up once per request via `CurrentUser`).
  - `class CurrentUser` (scoped): `string ClerkId`, `string? Email` (from the `email` claim), `Task<Guid> MemberIdAsync()`, `Task<Guid> EmployerIdAsync()`, `Task<Role?> RoleAsync()`.
  - Tests: `TestTokens.For(string clerkId, string? email = null, string? azp = null, DateTimeOffset? expires = null, string alg = "RS256")` signed with a test RSA key; `ApiFactory` overrides `JwtBearerOptions` to trust that key and issuer `https://clerk.test`.
  - Stub endpoints `GET /v1/me/member` (policy member) and `GET /v1/admin/members` (policy admin) returning `Envelope.Ok()` so tests can run before Tasks 8 and 13.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Missing_token_is_401()               // GET /v1/me/member → 401 envelope
[Fact] Expired_token_is_401()
[Fact] Wrong_issuer_is_401()
[Fact] Hs256_token_is_401()                 // alg confusion
[Fact] Foreign_azp_is_401()
[Fact] Member_token_on_admin_route_is_403()
```
- [ ] **Step 2–4:** `dotnet test --filter AuthTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: Clerk token verification and role policies"`

---

### Task 8: Member onboarding and profile

**Files:**
- Create: `Endpoints/MembersEndpoints.cs`, `Services/ClerkClient.cs` (`IClerkClient { Task SetRoleAsync(string clerkId, Role role, CancellationToken ct); Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct); }` + `ClerkHttpClient` using `Clerk.BackendAPI`, + `FakeClerkClient` in tests), `Http/ValidationFilter.cs` (FluentValidation → 422 envelope with field errors, camelCase keys), `tests/.../Api/MembersTests.cs`

**Interfaces:**
- Produces routes:
  - `POST /v1/members` body `NewMemberInput` (Member minus id/status/joined/lastPlaced/placements/email; email from the token) → creates account + member, `SetRoleAsync(Member)`, `RerunAsync`. 201 `{ ok, member }`.
  - `GET /v1/me/member` → `{ ok, member, lines: [{ openingId, title, employer, place, state }] }`
  - `PATCH /v1/me/member` body `MemberPatchInput` (no status) → rerun.
  - `POST /v1/me/member/status` `{ status: "available" | "paused" }` → `SetMemberStatusAsync`.
- Validation: name 2–80, phone `^\+?[\d\s().-]{7,20}$`, 1–3 skills with distinct fields, headline ≤ 120, about ≤ 2000, groups subset of `Group`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Joining_creates_profile_and_sets_role()   // FakeClerkClient recorded (clerkId, Member)
[Fact] Joining_twice_is_409()                    // Review Focus 5
[Fact] Employer_cannot_also_join_as_member()     // 409
[Fact] Bad_phone_is_422_with_field_error()       // errors.phone present
[Fact] Joining_enters_matching_lines()           // an open opening exists → lines.Count == 1
[Fact] Changing_plan_never_changes_place()
```
- [ ] **Step 2–4:** `dotnet test --filter MembersTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: member onboarding and profile"`

---

### Task 9: Credentials and proof uploads

**Files:**
- Create: `Services/FileSniffer.cs`, S3 implementation in `Services/Storage.cs` (`S3Storage`, path-style, endpoint from config), `Endpoints/CredentialsEndpoints.cs`, `tests/.../Api/CredentialsTests.cs`

**Interfaces:**
- Produces:
  - `FileSniffer.Detect(ReadOnlySpan<byte> head) -> string?` → `application/pdf` (`%PDF-`), `image/jpeg` (`FF D8 FF`), `image/png` (`89 50 4E 47 0D 0A 1A 0A`), `application/vnd.openxmlformats-officedocument.wordprocessingml.document` (`50 4B 03 04`; only accepted where the caller allows DOCX).
  - `POST /v1/me/credentials` (JSON) → credential; `DELETE /v1/me/credentials/{id}`; `POST /v1/me/credentials/{id}/proof` (multipart field `file`) → stored at `proof/{memberId}/{credentialId}/{guid}`, `Verified = false`, rerun.
  - Oversized uploads → 413 "Files must be 5 MB or smaller."; wrong type → 422 "Proof must be a PDF, JPEG or PNG."

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Upload_pdf_proof()                       // 200, storage.Count == 1, credential.proof.type == "application/pdf"
[Fact] Renamed_exe_is_rejected()                // bytes "MZ..." named proof.pdf → 422, storage empty
[Fact] Six_megabytes_is_413()
[Fact] Cannot_touch_another_members_credential() // 404
[Fact] New_proof_clears_verified()
```
- [ ] **Step 2–4:** `dotnet test --filter CredentialsTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: credentials and private proof uploads"`

---

### Task 10: Employers, openings and the employer's view of the line

**Files:**
- Create: `Endpoints/EmployersEndpoints.cs`, `tests/.../Api/EmployersTests.cs`

**Interfaces:**
- Produces routes:
  - `POST /v1/employers` `{ name, contact, location }` (email from token) → 201; `SetRoleAsync(Employer)`.
  - `GET /v1/me/employer`, `PATCH /v1/me/employer`
  - `GET /v1/me/openings` → `[{ opening (no queue), counts }]`
  - `POST /v1/me/openings` `NewOpeningInput` → `PostOpeningAsync(.., Origin.Posted)`
  - `PATCH /v1/me/openings/{id}/status` `{ status }`
  - `GET /v1/me/openings/{id}/line` → `[LineEntry]` (first name = text before the first space)
  - `GET /v1/me/placed` → `[PlacedPerson]`
- Validation: title 2–120, spots 1–50, end ≥ start when present, coverReason present iff kind Cover, pay amount > 0 when present, requiredCredentials ≤ 10.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Posting_goes_live_and_offers()
[Fact] Line_view_never_leaks_private_fields()
    // member with email "ana@x.com", phone "416 555 0100", groups ["fair-chance"], referredBy "Ms Lee", a proof, plan "student"
    // var body = await res.Content.ReadAsStringAsync(); foreach (var s in new[]{"ana@x.com","416 555 0100","fair-chance","Ms Lee","proof","student","referredBy","plan"}) Assert.DoesNotContain(s, body);
[Fact] Other_employers_line_is_404()
[Fact] Member_cannot_register_as_employer()      // 409
[Fact] Cover_without_reason_is_422()
```
- [ ] **Step 2–4:** `dotnet test --filter EmployersTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: employers, openings and a private line view"`

---

### Task 11: Offers

**Files:**
- Create: `Endpoints/OffersEndpoints.cs`, `tests/.../Api/OffersTests.cs`

**Interfaces:**
- Produces routes:
  - `GET /v1/me/offers` → `[{ openingId, title, employer, location, start, end, pay, respondBy }]` (Offered only)
  - `POST /v1/me/offers/{openingId}` `{ accept: bool }` → `{ ok, message }`; `OfferEnded` → 409 "This offer has ended."; `NotOffered`/`AlreadyAnswered` → 409 "You have already answered this offer."

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Accept_places_member()
[Fact] Accepting_after_deadline_is_409_and_line_moves() // Review Focus 2: next member Offered
[Fact] Pausing_passes_offers_on()                       // Review Focus 3
[Fact] Answering_twice_is_409()
[Fact] Cannot_answer_someone_elses_offer()              // 409, their entry unchanged
```
- [ ] **Step 2–4:** `dotnet test --filter OffersTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: members answer offers"`

---

### Task 12: Buyouts

**Files:**
- Create: `Endpoints/BuyoutsEndpoints.cs`, `tests/.../Api/BuyoutsTests.cs`

**Interfaces:**
- Produces routes:
  - Employer `POST /v1/me/buyouts` `{ memberId, openingId?, role, amount (cents), message }` → only for a member placed with this employer (else 404); amount 1–10,000,000.
  - Employer `GET /v1/me/buyouts`; Member `GET /v1/me/buyouts`.
  - Member `POST /v1/me/buyouts/{id}` `{ accept }` → `RespondToBuyoutAsync` (accept: status Hired; last placement at that employer gets `Hired = true`, or a new open-ended placement; every outstanding offer passes on).
  - Admin `POST /v1/admin/buyouts/{id}/paid` → only from Accepted (else 409), sets `PaidAt`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Employer_can_only_buy_out_people_placed_with_them()
[Fact] Accepting_hires_and_frees_their_offers()
[Fact] Declined_buyout_cannot_be_paid()   // 409
[Fact] Second_answer_is_409()
```
- [ ] **Step 2–4:** `dotnet test --filter BuyoutsTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: contract buyouts"`

---

### Task 13: Admin

**Files:**
- Create: `Endpoints/AdminEndpoints.cs`, `Commands/GrantAdmin.cs`, `tests/.../Api/AdminTests.cs`

**Interfaces:**
- Produces routes (policy admin):
  - `GET /v1/admin/overview` → counts (members by status, open openings, offers out, buyouts by status) + `activity: [{ at, text }]` (last 30 events from placements, buyouts, new members, new openings).
  - `GET /v1/admin/members?status=&q=` (q matches name, email or skill title, case-insensitive), `GET /v1/admin/members/{id}`, `PATCH /v1/admin/members/{id}` (status via engine)
  - `POST /v1/admin/credentials/{id}/verify` `{ verified }`
  - `GET /v1/admin/credentials/{id}/proof` → `{ ok, url }` signed 5 min; audit_log `("proof.read", credentialId)`
  - `GET /v1/admin/employers`, `GET /v1/admin/openings`, `POST /v1/admin/openings` (NewOpeningInput + employerId), `PATCH /v1/admin/openings/{id}/status`, `GET /v1/admin/buyouts`
- `grant-admin <email>`: `FindUserIdByEmailAsync`, insert admin account, `SetRoleAsync(Admin)`; exits 1 with a message if no Clerk user has that email.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Proof_url_is_logged()           // audit_log has 1 row with the admin's clerk id
[Fact] Admin_pause_passes_offers_on()
[Fact] Search_finds_by_skill_title()
[Fact] Employer_token_is_403()
```
- [ ] **Step 2–4:** `dotnet test --filter AdminTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: admin views, verification and audit log"`

---

### Task 14: Worker

**Files:**
- Create: `Commands/Worker.cs`, `tests/.../Api/WorkerTests.cs`

**Interfaces:**
- Produces: `static Task<TickReport?> Worker.RunOnceAsync(IServiceProvider sp, CancellationToken ct)` — takes `pg_try_advisory_lock(4242)` (returns null and logs "skipped: already running" if not acquired), runs `RotationEngine.TickAsync`, hands offers to `IOfferNotifier` (an interface defined here; a no-op implementation until Task 18), logs the report as JSON. `Program` runs it for `args[0] == "worker"` and exits 0.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Tick_expires_and_reoffers()               // report.Expired == 1, next member Offered
[Fact] Overlapping_ticks_do_not_double_work()    // hold lock 4242 on another connection → RunOnceAsync returns null
```
- [ ] **Step 2–4:** `dotnet test --filter WorkerTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: rotation worker"`

---

### Task 15: Public job board

**Files:**
- Create: `Endpoints/PublicEndpoints.cs`, `tests/.../Api/PublicTests.cs`

**Interfaces:**
- Produces: `GET /v1/jobs` → `[JobListing]`, `GET /v1/jobs/{id}`. `JobListing` mirrors `Job` in `src/data/jobs.ts`, built like `openingToJob` in `src/lib/platform/postedJobs.ts` (type from kind/hours; salary from pay; requirements = required credentials with " (required)", then requirements). Only `Origin.Posted` and `OpeningStatus.Open`; featured (`FeaturedUntil > now`) first, then newest. `Cache-Control: public, max-age=60`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Lists_only_open_posted()
[Fact] Listing_has_no_queue()      // body has no "queue" key and no member ids
[Fact] Featured_first()
```
- [ ] **Step 2–4:** `dotnet test --filter PublicTests` FAIL → implement → PASS; `npm run api:types`.
- [ ] **Step 5: Commit** `git add api src/lib/api-types && git commit -m "api: public job listings"`

---

### Task 16: Forms, applications and team email

**Files:**
- Create: `Services/Mail.cs` (add `ResendMailer`), `Services/MailTemplates.cs`, `Endpoints/FormsEndpoints.cs`, `tests/.../Api/FormsTests.cs`

**Interfaces:**
- Produces:
  - `ResendMailer` (Resend SDK; `RESEND_API_KEY` missing in Development/Testing → log and succeed).
  - `MailTemplates.TeamNotification(string subject, IReadOnlyList<(string Label, string? Value)> fields, string? replyTo) -> MailMessage` rendering the same table as `src/lib/email.ts`, sent to `CONTACT_INBOX`.
  - Routes, validated with the same rules as `src/lib/schemas.ts` (contact, subscribe, talent request, sponsor, startup) and honeypot `jr_hp` (filled → 200 with the success message, nothing saved): `POST /v1/forms/{contact|subscribe|talent|sponsor|startup}` → save a `submissions` row, then email, then set `email_sent`.
  - `POST /v1/applications` (multipart): `applySchema` fields + `cvSource = upload|builder`; upload → PDF or DOCX by magic bytes, ≤ 5 MB, stored at `cv/{guid}`, attached to the team email; builder → `builtCv` JSON stored in `applications.built_cv`.
  - Admin: `GET /v1/admin/submissions?kind=`, `GET /v1/admin/applications`, `GET /v1/admin/applications/{id}/cv` → signed 5-min URL + audit_log `("cv.read", applicationId)`.
  - Success messages copied verbatim from `src/app/api/*/route.ts`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Startup_form_saves_then_emails()          // 1 submission, email_sent true, subject starts "Startup help: "
[Fact] Submission_kept_when_email_fails()        // failing IMailer → 200, row with email_sent false
[Fact] Honeypot_saves_nothing()
[Fact] Application_with_renamed_exe_is_422()     // Review Focus 4
[Fact] Cv_read_is_logged()
```
- [ ] **Step 2–4:** `dotnet test --filter FormsTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: forms and applications saved and emailed"`

---

### Task 17: Payments (Stripe)

**Files:**
- Create: `Services/Payments.cs`, `Endpoints/PaymentsEndpoints.cs`, `tests/.../Api/PaymentsTests.cs`

**Interfaces:**
- Produces (Stripe.net; webhook verification with `EventUtility.ConstructEvent`, tolerance 300 s):
  - `POST /v1/checkout/advert` `{ planId: "standard" | "featured", openingId? }` (9900 / 24900 cents from `src/lib/plans.ts`, tax code `txcd_10000000`) → `{ ok, url }`.
  - `POST /v1/me/subscription/checkout` (member) → subscription mode, CAD monthly at the plan price from `src/lib/platform/membership.ts` (student 500, standard 1000, senior 500); volunteer → 422 "The volunteer plan is free."
  - `POST /v1/webhooks/stripe` → verify; skip if `stripe_events` has the id; `checkout.session.completed` → payments row (and `FeaturedUntil = now + 30 days` on the opening for `featured` with `openingId`); `customer.subscription.created|updated|deleted` → subscriptions row. Never touches lines.
  - `GET /v1/admin/payments`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Webhook_with_bad_signature_is_400()
[Fact] Webhook_is_idempotent()                 // same signed event twice → 1 payments row
[Fact] Lapsed_subscription_keeps_place()       // subscription.deleted → member still Available, same place
[Fact] Volunteer_checkout_is_422()
[Fact] Featured_payment_features_the_opening()
```
(Sign test payloads with the test webhook secret using Stripe's `t=..,v1=HMAC-SHA256("{t}.{payload}")` scheme.)
- [ ] **Step 2–4:** `dotnet test --filter PaymentsTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: Stripe checkout and webhooks"`

---

### Task 18: Member emails

**Files:**
- Modify: `Services/MailTemplates.cs`, `Commands/Worker.cs`, endpoints from Tasks 8–13 (send after the engine call returns, i.e. after commit)
- Create: `Services/OfferNotifier.cs` (real `IOfferNotifier`), `tests/.../Api/MemberMailTests.cs`

**Interfaces:**
- Produces:
  - `OfferNotifier.NotifyAsync(IReadOnlyList<OfferEvent> events, CancellationToken ct)` — "You have an offer: {title}" with employer, start date, pay, "Answer by {respondBy in Toronto time, e.g. Fri 18 Dec, 3:00 pm}" and a link to `{SITE_URL}/account`.
  - Reminder in the worker: Offered entries where `RespondBy - now <= 2h` (or ≤ half the window for windows under 4 h) and `RemindedAt is null` get "Your offer ends soon", then `RemindedAt = now`.
  - Buyout offered → "{employer} would like to hire you".
  - A send failure is logged and never undoes the action. Copy: plain, no em dashes.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Offer_sends_one_email()
[Fact] Reminder_sent_once()                    // two ticks inside the window → 1 reminder
[Fact] Mail_failure_does_not_undo_accept()
```
- [ ] **Step 2–4:** `dotnet test --filter MemberMailTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api && git commit -m "api: offer, reminder and buyout emails"`

---

### Task 19: Clerk webhook and staging seed

**Files:**
- Create: `Endpoints/WebhooksEndpoints.cs` (Clerk part), `Commands/Seed.cs`, `scripts/export-seed.ts`, `tests/.../Api/ClerkWebhookTests.cs`

**Interfaces:**
- Produces:
  - `POST /v1/webhooks/clerk`: verify with the `Svix` package (`Webhook(CLERK_WEBHOOK_SECRET).Verify(body, headers)`); `user.updated` → update member/employer email from the primary email; `user.deleted` → withdraw their offers through the engine, then delete the account and member/employer.
  - `npx tsx scripts/export-seed.ts > seed.json` writes `seedState()` (members, employers, openings without queues, buyouts) with ids mapped to deterministic UUIDs (v5, namespace fixed in the script); money converted to cents.
  - `seed <file>` inserts them, refusing when `RAILWAY_ENVIRONMENT_NAME == "production"`, then `RerunAsync`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] Bad_svix_signature_is_400()
[Fact] Deleted_clerk_user_frees_their_offers()
[Fact] Seed_refuses_production()
```
- [ ] **Step 2–4:** `dotnet test --filter ClerkWebhookTests` FAIL → implement → PASS.
- [ ] **Step 5: Commit** `git add api scripts && git commit -m "api: Clerk webhook and staging seed"`

---

### Task 20: Railway infrastructure and staging deploy

**Files:**
- Create: `api/railway.json` (Dockerfile builder, healthcheck `/v1/health`), `docs/backend-runbook.md` (env vars, deploy, rollback, grant-admin, seed)

Needs from Kimani before this task: a Clerk application (publishable key, secret key, issuer, webhook secret) and a yes to creating the Railway resources (about $10–20/month for staging and production together).

- [ ] **Step 1:** `railway init -n jobrotator`; environments `staging` and `production`; in each: Postgres, a bucket, service `api` (root `api/`), service `worker` (same Dockerfile, start command `dotnet JobRotator.Api.dll worker`, cron `*/5 * * * *`).
- [ ] **Step 2:** Set variables per `AppOptions` in each environment, `ALLOWED_ORIGINS` = the Vercel production and preview URLs.
- [ ] **Step 3:** Deploy staging, then `curl https://<staging-api>/v1/health` — Expected: `{"ok":true,"db":"up"}`.
- [ ] **Step 4:** Run `seed` on staging; `grant-admin` for Kimani (and Sandra once she has a Clerk account).
- [ ] **Step 5: Commit** `git add api/railway.json docs/backend-runbook.md && git commit -m "Railway setup and runbook"`

---

### Task 21: Site: Clerk sign-in

**Files:**
- Create: `src/proxy.ts` (`clerkMiddleware`; protect `/account`, `/hire`, `/admin`), `src/components/auth/ClerkTheme.ts` (Inter, royal blue `#1b3a9a`, 1rem radius), `playwright.config.ts`, `e2e/auth.spec.ts`
- Modify: `src/app/layout.tsx` (`ClerkProvider`), `src/app/{signin,signup,join,register}/page.tsx`, `src/components/auth/{SignInForm,EmployerSignUpForm}.tsx`, `src/components/platform/JoinWizard.tsx`, `.env.example`, `package.json` (`@clerk/nextjs`, `@playwright/test`)

Read `node_modules/next/dist/docs/` on `proxy.ts` first (Next 16 renamed middleware). Page shells, headings and copy stay. The password step becomes Clerk's `<SignIn>`/`<SignUp>` with `ClerkTheme`; the join wizard and employer form collect profile details after sign-up and call `POST /v1/members` / `POST /v1/employers`. After sign-in route by role: member `/account`, employer `/hire`, admin `/admin`. Playwright uses the pinned `chromium_headless_shell-1255` executable.

- [ ] **Step 1:** Write `e2e/auth.spec.ts`: visiting `/admin` signed out redirects to `/signin`.
- [ ] **Step 2:** Run it against `npm run dev` — Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run — PASS; `npx tsc --noEmit && npx eslint src --quiet` clean.
- [ ] **Step 5: Commit** `git add -A src e2e playwright.config.ts .env.example package.json package-lock.json && git commit -m "Site: Clerk sign-in"`

---

### Task 22: Site: API client and hooks

**Files:**
- Create: `src/lib/apiClient.ts`, `src/lib/apiClient.test.ts`, `src/lib/platform/remote.ts`, `src/lib/platform/index.ts`
- Modify: `package.json` (`swr`, `vitest`)

**Interfaces:**
- Produces:
  - `apiFetch<T>(path: string, init?: RequestInit & { json?: unknown }): Promise<T>` — `Authorization: Bearer ${await getToken()}`, base `NEXT_PUBLIC_API_URL`, throws `ApiFailure { status, message, errors }` on `ok: false`. Types from `src/lib/api-types/api.d.ts`.
  - SWR hooks: `useMyMember()`, `useMyOffers()`, `useMyBuyouts()`, `useMyEmployer()`, `useMyOpenings()`, `useOpeningLine(id)`, `usePlaced()`, `useAdminOverview()`, `useAdminMembers(filter)`, `useAdminOpenings()`, `useAdminBuyouts()`, `useJobs()`; dashboards refresh every 30 s.
  - Actions with the demo names: `respondToOffer(openingId, accept)`, `updateMember(patch)`, `setMemberStatus(status)`, `postOpening(input)`, `setOpeningStatus(id, status)`, `offerBuyout(input)`, `respondToBuyout(id, accept)`, `markBuyoutPaid(id)`, `verifyCredential(credentialId, verified)`; each revalidates affected keys.
  - `index.ts` exports the remote implementation unless `NEXT_PUBLIC_DEMO === "1"`, then the demo store.

- [ ] **Step 1:** `apiClient.test.ts`: mocked fetch returning 422 `{ ok:false, message:"x", errors:{ phone:"bad" } }` → `apiFetch` throws `ApiFailure` with `status 422`, `errors.phone == "bad"`.
- [ ] **Step 2:** `npx vitest run` — Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** `npx vitest run && npx tsc --noEmit` — PASS.
- [ ] **Step 5: Commit** `git add -A src package.json package-lock.json && git commit -m "Site: API client and data hooks"`

---

### Task 23: Site: dashboards on real data

**Files:**
- Modify: `src/components/platform/{MemberDashboard,EmployerDashboard,AdminDashboard,OpeningForm,OpeningCard,RotationLine,BuyoutControl,ActivityFeed,MemberFields,PlatformShell}.tsx`, `src/app/{account,hire,admin}/page.tsx`, `src/lib/platform/postedJobs.ts`; Create: `e2e/rotation.spec.ts`

Swap `usePlatform()` reads for Task 22 hooks and `platform.*` calls for the actions. Keep layout and copy. Loading states use `Skeleton`; errors use `FormMessage`. The employer line renders `LineEntry` (first name only). Proof upload uses the multipart route; admin "View proof" opens the signed URL. `resetDemo` and the demo note show only in demo mode.

- [ ] **Step 1:** `e2e/rotation.spec.ts` against staging with two Clerk test users (Clerk testing tokens): employer posts a cover opening → member sees the offer → accepts → employer's line shows accepted.
- [ ] **Step 2:** Run — FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run — PASS; `npx tsc --noEmit && npx eslint src --quiet && npm run build` clean.
- [ ] **Step 5: Commit** `git add -A src e2e && git commit -m "Site: dashboards on the real API"`

---

### Task 24: Site: forms, checkout and job board on the API

**Files:**
- Modify: `src/lib/useFormSubmit.ts`, `src/components/{home/Contact,home/TalentRequestForm,sponsors/SponsorForm,entrepreneurs/StartupForm,jobs/ApplyModal,payments/AdvertiseModal}.tsx`, `src/components/jobs/JobBoard.tsx` (merge `useJobs()` with the labelled sample listings); Create: `e2e/forms.spec.ts`
- Delete: `src/app/api/{contact,subscribe,talent-request,sponsor,startup,apply,checkout}/`, `src/lib/email.ts`, `src/lib/stripe.ts` once unused

- [ ] **Step 1:** `e2e/forms.spec.ts` against staging: the startup form shows "Thank you. We will be in touch soon to talk about your business."
- [ ] **Step 2:** Run — FAIL.
- [ ] **Step 3:** Implement, delete old routes.
- [ ] **Step 4:** Run — PASS; `npm run build` clean.
- [ ] **Step 5: Commit** `git add -A src e2e && git commit -m "Site: forms, checkout and job board on the API"`

---

### Task 25: Production cut-over

- [ ] **Step 1:** Deploy `api` and `worker` to Railway production; health check passes; a worker run logs a report.
- [ ] **Step 2:** Vercel production env (`NEXT_PUBLIC_API_URL`, Clerk keys); a separate Vercel project `jobrotator-demo` with `NEXT_PUBLIC_DEMO=1` for Sandra's demos.
- [ ] **Step 3:** Stripe test webhook → `/v1/webhooks/stripe`, Clerk webhook → `/v1/webhooks/clerk`; send a test event from each — Expected: 200 and a row/update.
- [ ] **Step 4:** Ask Kimani before `vercel --prod`. Then deploy, sign up as a member on production, check `/account`, delete the test user in Clerk and confirm the webhook removed the profile.
- [ ] **Step 5: Commit** runbook updates: `git add docs && git commit -m "Production cut-over notes"`
