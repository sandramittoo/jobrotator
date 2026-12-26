# Rotation groups, niches and applying: design

Status: discussed with Kimani 2026-12-19, who handed the calls to me ("I'll go with your suggestions"). Built 2026-12-20 on Kimani's request ("do the written design"); see "As built" at the end.

## Why

Sandra's goal is transitional work: put someone with little or no record (for example a homeless man) into a paid stint, such as two weeks in a warehouse, so he earns some pay and some experience, then rotate him again later. Companies keep a group of 5 to 7 people on one role, and each person works a stint in turn.

Today's engine only covers short cover work: one opening, one person at a time, offers passed along a line. Matching only checks a broad field (Culinary, Construction...), so a pastry chef lands in every line cook line.

## Prior art

- Shift apps (Instawork, Wonolo, Indeed Flex, Shiftsmart): workers grab posted shifts. Fast, but the quickest and best-rated get most of the work; newcomers with no record rarely get in.
- Temp agencies (Adecco, Randstad, PeopleReady): a recruiter decides who goes.
- Transitional-job programs (for example CEO for people coming home from prison, Chrysalis in Los Angeles for people experiencing homelessness): the same aim as Job Rotator, but run by hand.

Job Rotator's difference: transitional stints with a fair, automatic order. "Everyone gets a turn" is the selling point.

## Goals

- Companies post rotation roles with a group of 5 to 7 people and a stint length.
- People are matched by niche where the role needs a skill, and anyone available can match entry-level work.
- People can apply to a role and can also be matched automatically while they are available for work.
- The order stays rule-based and fair, and people rotate again after a stint.
- People always know where they stand: a clear "You are in rotation" notice.

## Non-goals

- Shift grabbing (first to tap wins).
- Companies choosing whose turn it is. (Changed 2026-12-23: a company now chooses who is in its rotation group; the order inside the group stays rule-based.)
- Ratings or reviews of workers.

## Anti-goals (a failure even if it works)

- A company quietly skipping fair-chance, senior or volunteer candidates.
- Applying to everything letting someone jump the line.
- The same few people getting every stint.

## Approaches considered

1. **Automatic matching plus applying, in rotation groups (picked).** Keep the rule-based line; add an apply step and groups of 5 to 7. Keeps fairness, adds choice.
2. **Apply only, like a job board.** Only applicants are considered. Simple, but people who do not know to apply (often the people Sandra most wants to reach) never get a turn. Rejected.
3. **Shift grabbing, like Instawork.** Fastest to fill, but unfair to newcomers, the opposite of the mission. Rejected.

## The design

### Niches
- Each field gets a fixed list of niches (for example Culinary: Line cook, Pastry, Dishwasher, Server). Fixed lists, not free text, so matching is reliable. Sandra can add niches from the admin view. (My call.)
- A member's three skills each pick a field and a niche instead of a free-text title.
- A role either names one niche (only people with that niche match) or is marked **Open to anyone** (entry-level work such as warehouse, cleaning, general labour), which matches every available person in reach.
- Existing members' free-text titles are mapped to a niche where the text matches; the rest are asked to pick one next time they open their profile. (My call.)

### Getting into a line
- **Available for work** on: the member is put in every line that fits their profile automatically, as today.
- **Apply:** a member can apply to a specific role, which adds them to its line even outside their usual niche, as long as they meet its hard requirements (certificates, hours, location, start date).

### Rotation roles and groups
- When posting, a company chooses the role type: cover (today's behaviour) or **rotation**. A rotation role sets a group size (5 to 7) and a stint length (from 2 weeks to 3 months).
- The company accepts people into the group (added 2026-12-23). The accepted people, up to the group size, are offered stints in turn, using today's offer and answer-window rules. Each works their stint and is paid by the company; the next one starts when it ends.

### Order
1. Whoever has waited longest since their last stint, or since the day they joined if they have never had one.
2. Then the earlier application date for this role (people matched automatically count from when they turned Available on).
3. Then the earlier join date.
- After a stint, the person goes to the back of the line and can rotate again later.
- Applying never moves anyone ahead of someone who has waited longer.
- The membership plan never changes anyone's place (unchanged rule).

### What the company controls
- End a stint early.
- Keep someone through a buyout (unchanged).
- Pass on the next person, with a written reason. Passes are logged and shown to Sandra in the admin view, so a pattern of skipping fair-chance candidates is visible.
- Accept who joins a rotation group, or turn someone down with a written reason, logged with the passes (added 2026-12-23). It cannot change the order of turns, or choose people on a one-off line.

### "You are in rotation" notice
- On the member dashboard, a clear banner whenever the member is in a rotation group: "You are in rotation for Warehouse associate at [company]", with their turn ("You are 3rd of 6" or "Your stint: Jan 5 to Jan 19").
- An email when they are first put in a group, when their stint is about to start, and when they move back to the line after a stint. (My call on which moments get an email.)

## Constraints

- Same engine guarantees as today: every line-changing action in one transaction with row locks; the TypeScript rules in `src/lib/platform/rotation.ts` and the C# port stay identical, and the demo store keeps working.
- Employers see no contact details from a profile before a yes. They see a first name and resume under the rule in "Choosing the group" below.
- Sample data is kept (Kimani's rule).

## Left to the builder

- Database shape for niches, applications, groups and stints.
- The exact admin screens for niches and pass logs.
- Migration of existing openings: all become cover roles.

## Open questions for Sandra

- Who pays the person during a stint: the company directly, or through Job Rotator?
- Should a pass count against the company (for example a limit per role)?

## As built (2026-12-20)

Rules: `api/src/JobRotator.Api/Rotation/{Niches,Eligibility,Queue}.cs`, mirrored in `src/lib/platform/{niches,rotation}.ts` (the same test cases run on both: `RotationGroupTests.cs` and `rotationGroups.test.ts`).

- **Niches:** a fixed list per field in code, plus a `niches` table for the ones admins add (Admin, "Passes and niches"). Matching is loose, like certificate names, so titles written before niches existed still match ("Pastry chef" is Pastry). The profile's "What you do" is now a niche picker; an old free-text title stays selectable, marked "(pick from the list)".
- **Roles:** an opening has `rotation` (group size 5 to 7, stints of 2 to 13 weeks) or none (a one-off line, as before), and either a `niche`, `openToAnyone`, or neither (the whole field, as before). Existing openings are unchanged: one-off lines matched on the field.
- **Stints:** one person on a stint at a time, with the next stint booked ahead (two booked at most). Each starts the day after the last booked one ends, never before the role starts or today, and the last is cut short by the role's end date. One offer at a time, with the usual answer window counted from the stint's start.
- **Rounds:** when a stint ends, the person who worked it goes back to the line (behind everyone who waited longer), and so does everyone who said no, let the offer run out or was passed over that round.
- **Order:** rule 2's "when they turned Available on" uses the time they started waiting (last placement, or joining), as status history is not kept. Rule 1 almost always decides anyway.
- **Applying:** `role_applications` table. Applying stands in for the niche and for the kinds of work the member chose; certificates, hours, location, start date, pay and the agreement still apply. Members on a placement can apply; they join the line once free.
- **Passing:** `passes` table (company, role, person, reason, time); the person's entry becomes `skipped` and the next person is offered. 10 to 500 character reason, shown only to admins with the person's groups. No limit (open question 2 left as is).
- **Ending early:** the stint under way ends today; the member is free from tomorrow.
- **Emails:** an offer for a stint gives its dates; "You are in rotation" when someone joins a group (not if they got an offer at the same moment); "Your stint starts" a day or two before (once, claimed like offer reminders); "Your stint has ended" when they are back in line.
- **Pay:** the company pays the person directly (open question 1, default kept).
- Migration `RotationGroups` adds the columns, the three tables and the `skipped` line state.

## Choosing the group and resumes (2026-12-23)

Asked for by Kimani: a candidate could accept, but the company could not, and it never saw a resume.

- **Choosing:** on a rotation role everyone who matches or applies starts "to review". Nobody is offered a turn until the company accepts them, and among accepted people the longest wait still goes first. There is no cap on accepting: extra people wait for a place. One-off and cover lines still offer automatically, so same-day cover stays fast.
- **Turning down** needs a reason (10 to 500 characters), kept in `passes` for staff. It takes back an open offer and lasts across rounds until the company accepts the person after all. Someone with a stint booked cannot be turned down until it is over.
- **Answers** live in `line_decisions` (role, person, accepted, time). The migration counts everyone already offered a turn on a running role as accepted, so no group stops. Staff can answer for a company.
- **Names:** a company sees a first name when it is choosing a group, when the person applied to the role, or once the work has been offered to them. Everyone else on a one-off line is "Candidate 3". Surname, email and phone still come with a yes.
- **Resumes:** a member keeps one on their profile (PDF, DOCX or a CV from the builder). A company can open it when it can see the name and the role is still running, or the person said yes. Links last five minutes and every read by a company or staff is in `audit_log`.
- **Job board applications** are listed under their opening for the company, with contact details and CV. Before this only admins saw them.
- **Email:** the company gets one when its list to review goes from empty to not empty.
- Migration `GroupDecisionsAndResumes`. Routes in `Endpoints/CandidatesEndpoints.cs`.
