# Job Rotator API runbook

The API is the .NET app in `api/`. It runs on Railway, in the project `jobrotator`.

## Railway layout

| Thing | Staging | Production |
| --- | --- | --- |
| Environment | `staging` | `production` (created 2026-12-23) |
| Postgres | `Postgres` (Railway template) | same |
| File bucket | `uploads-staging` (iad) | `uploads-production` (iad) |
| API service | `api`, public at https://api-staging-4c1ebf35.up.railway.app | `api`, public at https://api-production-7347d5c5.up.railway.app |
| Worker | `worker`, cron `*/5 * * * *`, start `dotnet JobRotator.Api.dll worker`, restart never | same |

The API service uses the Dockerfile in `api/`, listens on 8080 (`PORT=8080`), healthcheck `/v1/health` (timeout 120 s), restart on failure up to 5 times. These settings live on the service in Railway, not in a config file.

## Variables

Keep the values as shared variables, then add each one to **both** the `api` and `worker` services as a reference: `NAME=${{shared.NAME}}`. Railway does not pass shared variables to a service on its own, and a service that is missing them fails its healthcheck with "required but missing". Never commit values.

References to another resource go straight on the service, not through a shared variable: a shared variable that is itself a reference does not resolve. Set these on each service:

- `DATABASE_URL=${{Postgres.DATABASE_URL}}`
- `S3_BUCKET=${{uploads-staging.BUCKET}}`, `S3_ENDPOINT=${{uploads-staging.ENDPOINT}}`, `S3_REGION=${{uploads-staging.REGION}}` (`uploads-production` on production)
- `S3_ACCESS_KEY_ID=${{uploads-staging.ACCESS_KEY_ID}}`, `S3_SECRET_ACCESS_KEY=${{uploads-staging.SECRET_ACCESS_KEY}}`

| Name | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` (turns on the real mailer, S3 and Stripe, and requires every setting below except the optional Stripe pair) |
| `DATABASE_URL` | `${{Postgres.DATABASE_URL}}` |
| `S3_ENDPOINT`, `S3_BUCKET`, `S3_REGION`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY` | `${{uploads-staging.ENDPOINT}}` and so on |
| `ALLOWED_ORIGINS`, `CLERK_AUTHORIZED_PARTIES` | comma-separated site origins (`https://jobrotator.vercel.app,http://localhost:3000` on staging) |
| `SITE_URL` | the site's address, used for links in emails |
| `CLERK_ISSUER` | the Clerk Frontend API URL, e.g. `https://<app>.clerk.accounts.dev` |
| `CLERK_SECRET_KEY` | from the Clerk dashboard |
| `CLERK_WEBHOOK_SECRET` | from the Clerk webhook endpoint (`whsec_...`) pointing at `/v1/webhooks/clerk`, events `user.created`, `user.updated`, `user.deleted` |
| `RESEND_API_KEY` | a sending-only Resend key (staging: `jobrotator-staging`) |
| `EMAIL_FROM` | staging: `Job Rotator <jobrotator@joincite.com>` (joincite.com is the verified Resend domain for now; move to a jobrotator.com address once that domain is verified). Defaults to `onboarding@resend.dev`, which only delivers to the Resend account owner. |
| `CONTACT_INBOX` | where form submissions go |
| `STRIPE_SECRET_KEY` | optional, but set together with `STRIPE_WEBHOOK_SECRET` (one without the other fails startup). Test key on staging, live key on production. With both unset the API boots with payments off: checkout endpoints and `/v1/webhooks/stripe` answer 503 "Payments are not set up yet." until they are set. |
| `STRIPE_WEBHOOK_SECRET` | optional, both-or-neither with `STRIPE_SECRET_KEY`. From the Stripe webhook endpoint pointing at `/v1/webhooks/stripe`, events `checkout.session.completed`, `invoice.paid` (monthly renewals), `customer.subscription.created`, `customer.subscription.updated`, `customer.subscription.deleted` |
| `STRIPE_PAYOUTS` | optional, `true` to let members send a buyout to their own bank account. Leave it out until the Stripe account is Canadian and has Connect switched on (Stripe dashboard, Connect, Express accounts): without that, connecting a bank account fails. While it is off, staff pay buyouts by hand and mark them paid. Job Rotator pays Stripe's card fee on a buyout; the member gets the whole amount. |
| `STRIPE_API_BASE` | never on Railway. Development only: the address of a Stripe stand-in (`node scripts/stripe-standin.mjs`); ignored in every other environment |
| `FORMS_PER_MINUTE` | optional, default 10 per visitor IP |
| `WRITES_PER_MINUTE` | optional, default 30 changes per signed-in account (reads are not counted) |
| `CARD_LOOKUPS_PER_MINUTE` | optional, default 60 QR card lookups per visitor IP |

Never set `SKIP_STARTUP_MIGRATIONS` on Railway. It exists only for a test.

## Clerk

Members confirm a phone number by text before they are offered work, so phone numbers must be on in Clerk: optional at sign-up, not used to sign in, verified by SMS code. Staging (app `Jobrotator`, development instance) has this. Set it on any new instance, production included:

```bash
npx clerk@latest auth login
npx clerk@latest config patch --app app_3NeZztCRmxurKikEb5gwT9mGCHv --instance prod --dry-run \
  --json '{"auth_phone":{"used_for_sign_up":true,"verification_strategies":["phone_code"]}}'
# then run it again without --dry-run
```

Texts go only to the countries on Clerk's SMS allowlist (US and Canada by default), and production SMS needs a paid Clerk plan.

Production also requires a first and last name at sign-up, and its session token carries `email`, like the development instance.

## Who has signed up

The `users` table has one row per person from the moment they sign up: name, email and date. Clerk's `user.created` webhook fills it, and making a profile fills it too. `members` and `employers` hold only people who finished a profile. The e2e suite writes test people (Ezra, Rory) to staging and refuses to run against production.

## Deploy

The repo is not connected to Railway. Deploy from your machine:

```bash
cd api
railway link            # project jobrotator, environment staging
railway up --service api --detach
railway up --service worker --detach
curl https://api-staging-4c1ebf35.up.railway.app/v1/health   # {"ok":true,"db":"up"}
```

The API applies database migrations itself on start, under an advisory lock, so two starting copies never race.

## Rollback

In the Railway dashboard, open the service's deployments and redeploy the last good one. Migrations only add things, so the previous build runs against the newer schema.

## One-off commands

```bash
railway ssh --service api -- dotnet JobRotator.Api.dll grant-admin you@example.com
```

`grant-admin` makes an existing Clerk user an admin (they must have signed in once).

Seed sample data on staging only (it refuses when `RAILWAY_ENVIRONMENT_NAME` is `production`):

```bash
npx tsx scripts/export-seed.ts > /tmp/seed.json
railway ssh --service api -- 'cat > /tmp/seed.json' < /tmp/seed.json
railway ssh --service api -- dotnet JobRotator.Api.dll seed /tmp/seed.json
```

Sample people have `@example.com` addresses; the mailer never sends to reserved domains, so nobody is emailed.
