# Job Rotator

A two-page website for **Job Rotator**: *Connecting Talent with Opportunity.*

Built as a web developer assessment. Page 1 is the company home page, and page 2 is a working job board.

## Pages

### 1. Home (`/`)
- Sticky header with smooth-scroll anchors and an accessible mobile menu (focus trap, Escape to close)
- Hero with the tagline, two calls to action and a keyword + location search that opens the job board with those filters
- "How it works" tabs for candidates and employers (keyboard arrow navigation)
- Featured roles pulled from the job data
- For Employers: services and a "Request talent" form
- About: mission and the four company values
- Contact form and a job alerts signup

### The rotation dial
The hero's signature piece (desktop): ten people sit on a ring shaped like the logo, which turns slowly and continuously. Whoever passes under the saffron pointer warms up into colour and their role is described in the still centre. Drag the ring, click a face, or use the buttons or arrow keys; hover, focus, Pause and reduced motion ease it to a stop on the nearest person. The animation loop only runs while the dial is on screen. Phones get a simpler rotating set of role chips.

### 2. Job board (`/jobs`)
- 17 sample roles across Ontario (Toronto, Ottawa, Mississauga, Hamilton, Kitchener-Waterloo, London and Remote)
- Debounced search plus category, location, type, remote-only and saved filters, and sorting by newest or highest pay
- Every view lives in the URL (`/jobs?q=nurse&location=London&id=...`), so any search or job can be shared
- Desktop: list and sticky detail panel side by side. Mobile: a full-screen sheet
- Save jobs with a bookmark (stored in `localStorage`)
- Apply modal with CV upload (PDF or DOCX, up to 5 MB), inline errors, loading and success states
- A friendly empty state

### Career tools (on the job board)
- **Work style quiz**: six quick questions, scored against categories, job types and locations, ending in a result and the top three matching roles. Linked from the home page hero.
- **CV builder**: a form with a live A4 preview that saves to the browser as you type and prints to PDF. When applying, candidates can send their built CV instead of uploading a file; the server validates it with the same zod schema.
- The open tool lives in the URL (`/jobs?tool=quiz`, `/jobs?tool=cv`), so the site stays at two pages and every tool can be linked to.

### Payments (Stripe Checkout, CAD)
- **Adverts**: a visitor picks a package on the job board or the pricing page and pays; the team and the buyer both get an email
- **Featured openings**: a company pays to put an opening first on the job board and the home page for 30 days
- **Memberships**: members pay monthly, change plan, cancel at the end of the month and see their receipts
- **Buyouts**: once a member says yes to a permanent job the company pays the buyout, then an admin marks it paid out to the member
- **Admin**: a Payments tab with every payment, the monthly total and who is paying
- A payment is recorded when the buyer comes back or when Stripe's webhook arrives, whichever is first, and only once. Monthly renewals need the webhook
- Paying never moves anyone in the line. Stripe Tax is not switched on, so no sales tax is added
- With a test key every payment page says it is a test and no real money moves

## The platform (front end, demo data)

The full Job Rotator product, built front end first. It runs on a demo store
in the browser (`src/lib/platform/store.ts`) with sample people and companies,
so every flow can be tried before the backend exists.

- **Create your profile (`/join`)**: four steps with a primary, second and third
  skill, the kinds of work you want (cover, temporary, contract, permanent),
  availability, optional private groups (student, senior, volunteer,
  fair-chance) and a membership priced by stage of life.
- **Member dashboard (`/account`)**: offers to accept or pass with a countdown,
  your exact place in line for every matching opening, pause or resume,
  profile editing, a record of placements and references, and membership.
- **Employers (`/hire`)**: register a company, post openings or one-tap
  "Need cover today", and watch each rotation line. Employers see matches,
  not names, until someone says yes. Posted openings appear on `/jobs` at once.
- **Admin (`/admin`)**: platform stats, every opening and its line, members,
  employers, and openings added on an employer's behalf.
- **Accounts (`/signin`, `/signup`, `/register`)**: email and password sign in
  for members, employers and the admin, with a choose-your-path sign up page
  and employer registration. Passwords are hashed (SHA-256) before they are
  stored. Sample accounts use the password `demo1234` and can be filled in
  with one tap on the sign in page.

- **Sponsors (`/sponsors`)**: options for companies to advertise on the site,
  sponsor a programme, or combine advertising with memberships for their own
  staff, plus an enquiry form (`/api/sponsor`, same validation, honeypot and
  email delivery as the other forms).

- **Contract buyouts**: members are contracted to Job Rotator while they
  rotate. An employer who wants to keep someone offers a buyout from that
  person's row in the line; the member accepts or stays in the rotation; the
  admin marks it paid. The buyout goes to the member as startup money.
- **Proof of qualifications**: each degree or certificate takes a PDF or photo
  upload (up to 5 MB). The admin can only mark a credential checked once proof
  is uploaded. The demo keeps the file's details; the backend will store files.
- **Your people (employers)**: everyone who has worked for the employer, with
  a Request buyout action and its status.
- **Sample partners**: invented brands (`src/data/partners.ts`) show how a
  partner logo strip, a sponsored job board card and programme credits look.
  Every placement is labelled as a sample.

- **Trust pages**: `/pricing`, `/faq` (with FAQ structured data), `/privacy`
  and `/terms`. The legal pages are marked as drafts for legal review.
- **Contact details**: set Job Rotator's email, phone, city and social links in
  `src/lib/site.ts` (`CONTACT`). Empty values are hidden everywhere.

### How the rotation works (`src/lib/platform/rotation.ts`)

Pure functions, ready to run on the server unchanged. The line for an opening
is ordered by skill match (primary, then second, then third), then same city,
then who has waited longest since their last placement, then join date. The
membership plan never changes a place. The first people in line are offered
the role; a pass or an unanswered offer moves it to the next person. The
answer window fits the urgency: two days for later starts, two hours for
same-day cover. Unpaid roles only go to members who chose volunteering.

Members list degrees, diplomas, certificates and licences (with expiry dates).
Openings can require certificates such as Food Handler or Working at Heights:
only members holding a valid one on the start date join the line, and members
who match except for a certificate are told which one would open the door.
The admin marks credentials as checked.

### For the backend

Screens only call the `platform` API and `usePlatform()`. Replacing those
with API calls (same names and arguments), plus the zod schemas in
`src/lib/platform/schemas.ts` for validation, connects everything without
touching the screens. With Clerk keys and `NEXT_PUBLIC_API_URL` set the site
uses the API in `api/` instead of the demo store.

## Highlights
- **Validation on both sides.** The client and the API route handlers share the same zod schemas, so the browser and server always agree on what is valid. Every form has a hidden honeypot field for spam.
- **Accessibility.** Semantic landmarks, labelled fields, visible focus states, `aria-live` form results, native `<dialog>` modals and full keyboard support. Lighthouse accessibility scores 100.
- **Performance.** Photos are served through `next/image` (responsive sizes, modern formats, blur placeholder). The logo and Open Graph images are SVG and code-generated. Fonts load through `next/font`.
- **Motion.** Role chips on the hero photo rotate through the job board (pause button included), the photo eases in, the tab highlight slides, featured roles morph into their job details with React view transitions, and results crossfade when filtering. All motion is off for anyone who prefers reduced motion.
- **SEO.** Per-page metadata and Open Graph images, a sitemap, robots rules and Organization and WebSite structured data (with a site search action). The sample jobs are deliberately not marked up as job postings.
- **Original brand mark.** The rotation logo appears in the header, the favicon (`src/app/icon.svg`) and the generated Open Graph images.

## Stack
Next.js 16 (App Router, TypeScript), Tailwind CSS 4, `next/font` (Inter Tight and Inter), `next/image`, lucide-react and zod.

The brand colours are royal blue and white, with one warm gold accent used sparingly.

## Run locally
Requires Node.js 20 or newer.

```bash
npm install
npm run dev        # http://localhost:3000
npm run lint
npm run build && npm start
```

The form endpoints (`/api/contact`, `/api/talent-request`, `/api/apply`, `/api/subscribe`) validate input on the server and log each submission. With `RESEND_API_KEY` and `CONTACT_INBOX` set, contact messages, talent requests and applications (with the CV attached) are also emailed to that inbox through Resend, with reply-to set to the sender. Without them the forms still work and only log.

### Payment keys (optional)
Copy `.env.example` to `.env.local` and add a Stripe test key. Without them the site still works, and the checkout explains that payments are not configured.

With the API connected, payments run through the API instead, so the key goes in the API's settings together with `STRIPE_WEBHOOK_SECRET` (see `docs/backend-runbook.md`).

To try every payment with no Stripe account, run the stand-in and start the API in Development with the three settings listed at the top of the script:

```bash
node scripts/stripe-standin.mjs
```

| Variable | Where to get it |
|---|---|
| `STRIPE_SECRET_KEY` | Stripe dashboard, test mode, API keys (`sk_test_...`) |

Test card: `4242 4242 4242 4242`, any future date, any CVC.

## Deploy to Vercel
```bash
npm i -g vercel
vercel login
vercel            # preview deployment
vercel --prod     # production deployment
```

You can also push the repository to GitHub and import it at [vercel.com/new](https://vercel.com/new). Add the Stripe key under Project Settings, Environment Variables (or `vercel env add`) to enable the checkout demo.

## Project structure
```
src/
  app/            routes, layout, API route handlers, icon and Open Graph images
  components/
    ui/           Button, fields (Input, Select, Textarea, Checkbox, FileInput), Modal, Sheet
    layout/       Header, Footer, Logo
    home/         home page sections and forms
    jobs/         job board, filters, list, detail, apply modal
  assets/         photography
  data/jobs.ts    typed sample listings
  lib/            schemas, form hook, URL state, hooks, formatting
```

## Photo credits

Photos in `src/assets/welcome-*` and `src/assets/collage-*` come from
[Pexels](https://www.pexels.com/license/) (free for commercial use, no
attribution required): photos 9576020, 3768131, 8124423, 6590934, 5439145,
4487421, 6129496, 9491824, 7394601 and 6646855. They were cropped, compressed and given one shared colour grade so they read as a set.

Photos in `src/assets/cert-*` also come from Pexels under the same licence:
photos 2998950, 14344418, 38346782, 8487779, 8487733, 33862096 and 17649450,
cropped and compressed.

## Notes
The job listings and companies are invented sample data for demonstration only.

Designed and developed by Kimani McLeish.
