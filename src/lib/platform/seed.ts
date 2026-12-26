/**
 * Sample data for the demo platform. Every person and opening here is
 * invented; the companies are the same sample companies as the job board.
 * Dates are relative to the moment the demo starts, so it always looks live.
 */
import { advance, buildQueue, decide, respond } from "./rotation";
import type { Credential, Employer, Member, Opening, PlatformState, Skill } from "./types";

export const STATE_VERSION = 7;
/** Every sample account uses this password in the demo. */
export const DEMO_PASSWORD = "demo1234";
export const ADMIN_EMAIL = "admin@jobrotator.demo";
/** Marks a sample account whose password is DEMO_PASSWORD (real accounts store a hash). */
export const SAMPLE_HASH = "sample";
export const DEMO_MEMBER_ID = "m-alex";
export const DEMO_EMPLOYER_ID = "e-lumen";

const DAY = 24 * 60 * 60 * 1000;

export function seedState(now = new Date()): PlatformState {
  const date = (days: number) => new Date(now.getTime() + days * DAY).toISOString().slice(0, 10);
  const stamp = (days: number) => new Date(now.getTime() + days * DAY).toISOString();
  const sk = (field: Skill["field"], title: string, years: number): Skill => ({ field, title, years });
  let credentialCount = 0;
  const cred = (
    kind: Credential["kind"],
    name: string,
    issuer: string,
    year: string,
    extra: Partial<Credential> = {},
  ): Credential => {
    const verified = extra.verified ?? true;
    const file = `${name.toLowerCase().replace(/[^a-z0-9]+/g, "-")}.pdf`;
    return {
      id: `c-${++credentialCount}`,
      kind,
      name,
      issuer,
      year,
      expires: null,
      verified,
      // Checked credentials always have proof; some unchecked ones are still waiting for it.
      proof: verified || credentialCount % 2 === 0 ? { name: file, size: 180_000 + credentialCount * 9_000, type: "application/pdf", uploadedAt: stamp(-30) } : null,
      ...extra,
    };
  };

  let phones = 0;
  const member = (m: Partial<Member> & Pick<Member, "id" | "name" | "location" | "skills">): Member => ({
    email: `${m.name.split(" ")[0].toLowerCase()}@example.com`,
    // Sample members have finished joining: signed, with a confirmed number of their own.
    phone: `416-555-${String(100 + phones++).padStart(4, "0")}`,
    agreement: { version: 1, signedName: m.name, signedAt: m.joined ?? stamp(-120) },
    phoneVerifiedAt: m.joined ?? stamp(-120),
    anyLocation: false,
    credentials: [],
    headline: m.skills[0].title,
    about: "",
    kinds: ["cover", "temporary", "contract", "permanent"],
    hours: "either",
    availableFrom: date(-30),
    groups: [],
    referredBy: "",
    plan: "standard",
    status: "available",
    joined: stamp(-120),
    lastPlaced: null,
    placements: [],
    ...m,
  });

  const members: Member[] = [
    member({
      id: DEMO_MEMBER_ID, credentials: [cred("diploma", "Culinary Management", "George Brown College", "2021"), cred("certificate", "Food Handler Certificate", "City of Toronto", "2024", { expires: date(400) }), cred("certificate", "Smart Serve", "Smart Serve Ontario", "2023", { verified: false })],
      name: "Alex Morgan",
      email: "alex@example.com",
      phone: "416 555 0142",
      location: "Toronto",
      headline: "Line cook who is great with guests",
      about:
        "Four years on the line in busy hotel kitchens, plus banquet service and some front-desk cover. Reliable, calm on a rush and happy to cover short notice.",
      skills: [sk("Culinary", "Line cook", 4), sk("Hospitality", "Banquet server", 2), sk("Administrative", "Reception", 1)],
      kinds: ["cover", "temporary", "contract"],
      joined: stamp(-300),
      lastPlaced: stamp(-200),
      placements: [
        { id: "p-1", openingId: "past-1", title: "Prep Cook (cover)", employer: "Lumen & Pine Hotels", start: date(-260), end: date(-200), reference: true },
        { id: "p-2", openingId: "past-2", title: "Banquet Server", employer: "Lumen & Pine Hotels", start: date(-200), end: date(-140), reference: true },
      ],
    }),
    member({ id: "m-priya", credentials: [cred("degree", "BSc Computer Science", "Toronto Metropolitan University", "2026", { verified: false })], name: "Priya Nair", location: "Toronto", skills: [sk("Tech", "Front-end developer", 2), sk("Administrative", "Office coordinator", 1), sk("Customer Service", "Live chat support", 1)], plan: "student", groups: ["student"], joined: stamp(-60) }),
    member({ id: "m-marcus", referredBy: "Community social worker", credentials: [cred("certificate", "Working at Heights", "IHSA", "2025", { expires: date(700) }), cred("certificate", "WHMIS", "IHSA", "2025")], name: "Marcus Reid", location: "Hamilton", anyLocation: true, skills: [sk("Construction", "Site labourer", 8), sk("Culinary", "Prep cook", 2)], groups: ["fair-chance"], joined: stamp(-90) }),
    member({ id: "m-helen", credentials: [cred("diploma", "Office Administration", "Algonquin College", "1994"), cred("certificate", "Certified Bookkeeper", "Canadian Bookkeepers Association", "2008")], name: "Helen Szabo", location: "Ottawa", hours: "part", kinds: ["cover", "temporary"], skills: [sk("Administrative", "Executive assistant", 30), sk("Finance", "Bookkeeping", 15)], plan: "senior", groups: ["senior"], joined: stamp(-45) }),
    member({ id: "m-daniel", credentials: [cred("degree", "Bachelor of Commerce", "University of Toronto", "2019")], name: "Daniel Okafor", location: "Mississauga", skills: [sk("Finance", "Accounts payable", 5), sk("Administrative", "Payroll", 3), sk("Customer Service", "Call centre", 2)], joined: stamp(-150), lastPlaced: stamp(-75) }),
    member({ id: "m-sofia", credentials: [cred("certificate", "Smart Serve", "Smart Serve Ontario", "2022")], name: "Sofia Martins", location: "Toronto", skills: [sk("Hospitality", "Guest services", 3), sk("Customer Service", "Front of house", 3), sk("Culinary", "Barista", 2)], joined: stamp(-210), lastPlaced: stamp(-30) }),
    member({ id: "m-james", credentials: [cred("diploma", "Culinary Arts", "Humber College", "2014"), cred("certificate", "Food Handler Certificate", "City of Toronto", "2023", { expires: date(200) })], name: "James Whitfield", location: "Toronto", skills: [sk("Culinary", "Sous chef", 10), sk("Hospitality", "Catering", 4)], joined: stamp(-240), lastPlaced: stamp(-10) }),
    member({ id: "m-amina", credentials: [cred("certificate", "PSW Certificate", "Fanshawe College", "2019"), cred("certificate", "Standard First Aid and CPR", "Canadian Red Cross", "2025", { expires: date(500) })], name: "Amina Yusuf", location: "London", skills: [sk("Healthcare", "Personal support worker", 6), sk("Customer Service", "Patient intake", 2)], joined: stamp(-100) }),
    member({ id: "m-kevin", credentials: [cred("diploma", "Computer Systems Technician", "Conestoga College", "2026", { verified: false })], name: "Kevin Tran", location: "Kitchener-Waterloo", anyLocation: true, skills: [sk("Tech", "IT support", 3), sk("Customer Service", "Help desk", 3)], plan: "student", groups: ["student"], joined: stamp(-40) }),
    member({ id: "m-grace", credentials: [cred("diploma", "Practical Nursing", "Centennial College", "2013"), cred("licence", "Registered Practical Nurse licence", "College of Nurses of Ontario", "2014")], name: "Grace Campbell", location: "Toronto", skills: [sk("Healthcare", "Registered practical nurse", 12), sk("Administrative", "Medical office", 4)], joined: stamp(-180), lastPlaced: stamp(-50) }),
    member({ id: "m-leo", credentials: [cred("certificate", "Carpentry (Red Seal)", "Skilled Trades Ontario", "1998"), cred("certificate", "Working at Heights", "IHSA", "2022", { expires: date(-20) })], name: "Leo Fontaine", location: "Ottawa", hours: "part", skills: [sk("Construction", "Carpenter", 15), sk("Administrative", "Site paperwork", 5)], plan: "senior", groups: ["senior"], joined: stamp(-20) }),
    member({ id: "m-nadia", credentials: [cred("degree", "BA Communications", "York University", "2017")], name: "Nadia Haddad", location: "Toronto", skills: [sk("Customer Service", "Team lead", 6), sk("Administrative", "Scheduling", 4), sk("Hospitality", "Events", 2)], joined: stamp(-160) }),
    member({ id: "m-sam", name: "Sam Lee", location: "Toronto", kinds: ["cover", "temporary"], skills: [sk("Hospitality", "Event setup", 1), sk("Culinary", "Dishwasher", 1)], plan: "volunteer", groups: ["volunteer", "student"], joined: stamp(-15) }),
    member({ id: "m-andre", credentials: [cred("certificate", "Working at Heights", "IHSA", "2024", { expires: date(300) })], name: "Andre Thompson", location: "Hamilton", skills: [sk("Construction", "Concrete finisher", 5), sk("Customer Service", "Retail", 2)], joined: stamp(-130), lastPlaced: stamp(-90) }),
    member({ id: "m-mei", credentials: [cred("certificate", "Working at Heights", "IHSA", "2025", { expires: date(600), verified: false }), cred("certificate", "Standard First Aid and CPR", "St John Ambulance", "2025")], name: "Mei Chen", location: "Kitchener-Waterloo", anyLocation: true, skills: [sk("Construction", "Site safety", 3), sk("Administrative", "Data entry", 2)], groups: ["student"], plan: "student", joined: stamp(-70) }),
    member({ id: "m-ruth", credentials: [cred("certificate", "Food Handler Certificate", "City of Hamilton", "2022", { expires: date(-10) })], name: "Ruth Ellis", location: "Hamilton", anyLocation: true, skills: [sk("Culinary", "Line cook", 6), sk("Construction", "General labour", 2)], joined: stamp(-400), lastPlaced: stamp(-400) }),
  ];

  const employers: Employer[] = [
    { id: DEMO_EMPLOYER_ID, name: "Lumen & Pine Hotels", contact: "Dana Brooks", email: "dana@example.com", location: "Toronto", joined: stamp(-200) },
    { id: "e-keystone", name: "Keystone Build Group", contact: "Ravi Patel", email: "ravi@example.com", location: "Hamilton", joined: stamp(-180) },
    { id: "e-riverbend", name: "Riverbend Health Collective", contact: "Claire Dubois", email: "claire@example.com", location: "London", joined: stamp(-150) },
    { id: "e-northpoint", name: "Northpoint Digital", contact: "Owen Clarke", email: "owen@example.com", location: "Toronto", joined: stamp(-90) },
    { id: "e-fernwood", name: "Fernwood Business Services", contact: "Maya Singh", email: "maya@example.com", location: "Ottawa", joined: stamp(-60) },
    { id: "e-brightdesk", name: "Brightdesk Support Co.", contact: "Lena Fischer", email: "lena@example.com", location: "Toronto", joined: stamp(-40) },
    { id: "e-eastside", name: "Eastside Community Kitchen", contact: "Tom Avery", email: "tom@example.com", location: "Toronto", joined: stamp(-25) },
  ];

  const opening = (o: Partial<Opening> & Pick<Opening, "id" | "employerId" | "title" | "field" | "kind" | "location" | "start">): Opening => ({
    coverReason: null,
    workplace: "On-site",
    hours: "full",
    end: null,
    pay: null,
    summary: "",
    requirements: [],
    requiredCredentials: [],
    spots: 1,
    status: "open",
    posted: stamp(-2),
    origin: "seed",
    queue: [],
    ...o,
  });

  let openings: Opening[] = [
    opening({
      id: "o-line-cook-cover",
      employerId: DEMO_EMPLOYER_ID,
      title: "Line Cook (vacation cover)",
      field: "Culinary",
      kind: "cover",
      coverReason: "Vacation",
      location: "Toronto",
      start: date(3),
      end: date(17),
      pay: { amount: 22, period: "hour" },
      summary: "Cover our breakfast and lunch line for two weeks while our regular cook is on vacation.",
      requirements: ["Two or more years on a busy line", "Early starts"],
      requiredCredentials: ["Food Handler Certificate"],
      posted: stamp(-1),
    }),
    opening({
      id: "o-banquet",
      employerId: DEMO_EMPLOYER_ID,
      title: "Banquet Server",
      field: "Hospitality",
      kind: "temporary",
      location: "Toronto",
      start: date(10),
      end: date(70),
      pay: { amount: 19, period: "hour" },
      summary: "Serve weddings and corporate events through the busy winter season.",
      requirements: ["Friendly and quick on your feet", "Evenings and weekends"],
    }),
    opening({
      id: "o-front-desk-sick",
      employerId: DEMO_EMPLOYER_ID,
      title: "Front Desk Agent (sick day)",
      field: "Administrative",
      kind: "cover",
      coverReason: "Sick day",
      location: "Toronto",
      start: date(-3),
      end: date(-3),
      pay: { amount: 20, period: "hour" },
      summary: "Same-day cover for the morning front desk shift.",
      posted: stamp(-3),
    }),
    opening({
      id: "o-site-labour",
      employerId: "e-keystone",
      title: "Site Labourer",
      field: "Construction",
      kind: "contract",
      location: "Hamilton",
      start: date(7),
      end: date(187),
      pay: { amount: 24, period: "hour" },
      summary: "Six months on a residential build. Safety boots and Working at Heights required.",
      requirements: ["Own safety boots"],
      requiredCredentials: ["Working at Heights"],
      spots: 2,
    }),
    opening({
      id: "o-psw-cover",
      employerId: "e-riverbend",
      title: "Personal Support Worker (parental leave cover)",
      field: "Healthcare",
      kind: "cover",
      coverReason: "Parental leave",
      location: "London",
      start: date(14),
      end: date(74),
      pay: { amount: 25, period: "hour" },
      summary: "Two months of day shifts with home-care clients while a team member is on parental leave.",
      requiredCredentials: ["PSW Certificate"],
    }),
    opening({
      id: "o-junior-dev",
      employerId: "e-northpoint",
      title: "Junior Front-End Developer",
      field: "Tech",
      kind: "temporary",
      location: "Toronto",
      workplace: "Hybrid",
      start: date(21),
      end: date(111),
      pay: { amount: 30, period: "hour" },
      summary: "Three months building accessible components with our design system team.",
    }),
    opening({
      id: "o-ea-sabbatical",
      employerId: "e-fernwood",
      title: "Executive Assistant (sabbatical cover)",
      field: "Administrative",
      kind: "cover",
      coverReason: "Sabbatical",
      location: "Ottawa",
      hours: "part",
      start: date(5),
      end: date(65),
      pay: { amount: 28, period: "hour" },
      summary: "Three days a week supporting our managing director while our assistant takes a sabbatical.",
    }),
    opening({
      id: "o-support",
      employerId: "e-brightdesk",
      title: "Customer Support Specialist",
      field: "Customer Service",
      kind: "permanent",
      location: "Toronto",
      workplace: "Hybrid",
      start: date(30),
      pay: { amount: 52000, period: "year" },
      summary: "Join our support team for good: phone, chat and email for software customers.",
    }),
    opening({
      id: "o-kitchen-volunteer",
      employerId: "e-eastside",
      title: "Community Kitchen Volunteer",
      field: "Culinary",
      kind: "temporary",
      location: "Toronto",
      hours: "part",
      start: date(4),
      end: date(60),
      summary: "Help prepare and serve weekday lunches for neighbours in need. Unpaid, with a reference after 20 hours.",
    }),
    // A rotation role: entry-level work open to anyone, in two-week stints for a group of six.
    opening({
      id: "o-pantry-rotation",
      employerId: "e-eastside",
      title: "Pantry and stockroom associate",
      field: "Customer Service",
      kind: "temporary",
      location: "Toronto",
      start: date(5),
      end: date(180),
      pay: { amount: 18.5, period: "hour" },
      summary: "Receive deliveries, stock shelves and pack food boxes. Two-week paid stints; everyone in the group gets a turn.",
      requirements: ["Able to lift 20 kg"],
      rotation: { groupSize: 6, stintWeeks: 2 },
      openToAnyone: true,
    }),
  ];

  // Build each line, make the first offers, then play out a little history.
  const past = new Date(now.getTime() - 1.5 * DAY);
  openings = openings.map((o) => {
    const start = o.id === "o-front-desk-sick" || o.id === "o-site-labour" ? past : now;
    return advance({ ...o, queue: buildQueue(o, members, start) }, start);
  });

  const play = (id: string, fn: (o: Opening) => Opening) => {
    openings = openings.map((o) => (o.id === id ? fn(o) : o));
  };
  const first = (o: Opening) => o.queue.find((e) => e.state === "offered")!.memberId;

  // The sick-day cover: the first person was already booked, the next said yes.
  play("o-front-desk-sick", (o) => respond(o, first(o), false, new Date(past.getTime() + 0.05 * DAY)));
  play("o-front-desk-sick", (o) => respond(o, first(o), true, new Date(past.getTime() + 0.1 * DAY)));
  // The pantry group: three people accepted so far, so the first holds the offer and the rest wait for a decision.
  play("o-pantry-rotation", (o) => o.queue.slice(0, 3).reduce((x, e) => decide(x, e.memberId, true, now), o));
  // The site job: one person passed and the line moved on.
  play("o-site-labour", (o) => respond(o, first(o), false, new Date(past.getTime() + 0.5 * DAY)));
  openings = openings.map((o) => advance(o, now));

  // Whoever said yes to the sick day has it on their record.
  const sick = openings.find((o) => o.id === "o-front-desk-sick")!;
  const yes = sick.queue.find((e) => e.state === "accepted")?.memberId;
  const withHistory = members.map((m) =>
    m.id === yes
      ? {
          ...m,
          lastPlaced: stamp(-3),
          placements: [
            ...m.placements,
            { id: "p-sick", openingId: sick.id, title: sick.title, employer: "Lumen & Pine Hotels", start: sick.start, end: sick.end, reference: false },
          ],
        }
      : m,
  );

  const accounts: PlatformState["accounts"] = [
    ...withHistory.map((m) => ({ role: "member" as const, memberId: m.id, passwordHash: SAMPLE_HASH })),
    ...employers.map((e) => ({ role: "employer" as const, employerId: e.id, passwordHash: SAMPLE_HASH })),
    { role: "admin", email: ADMIN_EMAIL, passwordHash: SAMPLE_HASH },
  ];

  const buyouts: PlatformState["buyouts"] = [
    {
      id: "b-alex",
      memberId: DEMO_MEMBER_ID,
      employerId: DEMO_EMPLOYER_ID,
      openingId: null,
      role: "Banquet Server",
      amount: 1500,
      message: "Alex was a great fit on our banquet team. We would love to bring Alex on permanently.",
      status: "offered",
      createdAt: stamp(-1),
      respondedAt: null,
      paidAt: null,
    },
    {
      id: "b-grace",
      memberId: "m-grace",
      employerId: "e-riverbend",
      openingId: null,
      role: "Registered Practical Nurse",
      amount: 2000,
      message: "Grace has been wonderful with our clients.",
      status: "paid",
      createdAt: stamp(-52),
      respondedAt: stamp(-51),
      paidAt: stamp(-48),
    },
  ];

  return { version: STATE_VERSION, accounts, members: withHistory, employers, openings, buyouts, session: null };
}
