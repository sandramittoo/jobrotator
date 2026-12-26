/**
 * Sample listings for the job board. Companies and roles are invented
 * for demonstration and do not represent real openings.
 */

export const CATEGORIES = [
  "Tech",
  "Finance",
  "Culinary",
  "Hospitality",
  "Healthcare",
  "Administrative",
  "Construction",
  "Customer Service",
] as const;

export const LOCATIONS = [
  "Toronto",
  "Ottawa",
  "Mississauga",
  "Hamilton",
  "Kitchener-Waterloo",
  "London",
  "Remote",
] as const;

export const JOB_TYPES = ["Full-time", "Part-time", "Contract", "Rotational"] as const;

export type Category = (typeof CATEGORIES)[number];
export type Location = (typeof LOCATIONS)[number];
export type JobType = (typeof JOB_TYPES)[number];

/** How pay is quoted. "placement" is a flat fee for the whole placement. */
export const PAY_PERIODS = ["hour", "shift", "day", "week", "month", "year", "placement"] as const;
export type PayPeriod = (typeof PAY_PERIODS)[number];

export const PAY_PERIOD_LABELS: Record<PayPeriod, { option: string; unit: string; short: string }> = {
  hour: { option: "The hour", unit: "an hour", short: "/hr" },
  shift: { option: "The shift", unit: "a shift", short: "/shift" },
  day: { option: "The day", unit: "a day", short: "/day" },
  week: { option: "The week", unit: "a week", short: "/wk" },
  month: { option: "The month", unit: "a month", short: "/mo" },
  year: { option: "The year", unit: "a year", short: "/yr" },
  placement: { option: "The whole placement (flat fee)", unit: "for the placement", short: " flat" },
};

/** Rough number of each period in a working year, to compare pay fairly. */
const PER_YEAR: Record<PayPeriod, number> = { hour: 2080, shift: 260, day: 260, week: 52, month: 12, year: 1, placement: 1 };

export type Salary = { min: number; max: number; period: PayPeriod };

export type Job = {
  id: string;
  title: string;
  company: string;
  location: Location;
  workplace: "On-site" | "Hybrid" | "Remote";
  type: JobType;
  category: Category;
  /** A paid Featured listing that is still running. */
  featured?: boolean;
  salary?: Salary;
  /** ISO date, YYYY-MM-DD */
  posted: string;
  summary: string;
  responsibilities: string[];
  requirements: string[];
};

export const jobs: Job[] = [
  {
    id: "frontend-developer-northpoint",
    title: "Front-End Developer",
    company: "Northpoint Digital",
    location: "Toronto",
    workplace: "Hybrid",
    type: "Full-time",
    category: "Tech",
    salary: { min: 82000, max: 104000, period: "year" },
    posted: "2026-12-12",
    summary:
      "Build fast, accessible interfaces for a growing suite of booking and scheduling products used by clinics across the province.",
    responsibilities: [
      "Ship features in React and TypeScript from design handoff to production",
      "Own accessibility and performance for the customer-facing web app",
      "Work with designers to grow and maintain a shared component library",
      "Review pull requests and help newer developers level up",
    ],
    requirements: [
      "3+ years building production web apps with React",
      "Strong HTML, CSS and accessibility fundamentals",
      "Comfortable writing tests and reading performance traces",
      "Clear written communication in a hybrid team",
    ],
  },
  {
    id: "cloud-support-engineer-trillium",
    title: "Cloud Support Engineer",
    company: "Trillium Cloud Labs",
    location: "Remote",
    workplace: "Remote",
    type: "Full-time",
    category: "Tech",
    salary: { min: 78000, max: 95000, period: "year" },
    posted: "2026-12-10",
    summary:
      "Help customers run reliable workloads by diagnosing infrastructure issues, writing runbooks and improving our internal tooling.",
    responsibilities: [
      "Resolve escalated tickets involving networking, storage and deployments",
      "Write and maintain runbooks and public help articles",
      "Join a fair on-call rotation, one week in six",
      "Feed recurring issues back to the product engineering team",
    ],
    requirements: [
      "2+ years in a support, SRE or systems role",
      "Working knowledge of Linux, DNS and container platforms",
      "Calm, clear communication with customers under pressure",
      "Must be based in Ontario",
    ],
  },
  {
    id: "data-analyst-contract-cedarline",
    title: "Data Analyst (6-month contract)",
    company: "Cedarline Financial",
    location: "Mississauga",
    workplace: "Hybrid",
    type: "Contract",
    category: "Tech",
    salary: { min: 48, max: 58, period: "hour" },
    posted: "2026-12-02",
    summary:
      "Turn messy operational data into clear weekly reporting for a lending team moving off spreadsheets.",
    responsibilities: [
      "Build and document SQL models for lending and collections data",
      "Create dashboards that replace manual spreadsheet reports",
      "Partner with team leads to define the metrics that matter",
    ],
    requirements: [
      "Strong SQL and experience with a BI tool such as Power BI or Looker",
      "Able to explain findings to non-technical colleagues",
      "Financial services experience is an asset",
    ],
  },
  {
    id: "staff-accountant-cedarline",
    title: "Staff Accountant",
    company: "Cedarline Financial",
    location: "Toronto",
    workplace: "On-site",
    type: "Full-time",
    category: "Finance",
    salary: { min: 62000, max: 72000, period: "year" },
    posted: "2026-12-11",
    summary:
      "Support month-end close, reconciliations and audit preparation for a mid-sized financial services firm.",
    responsibilities: [
      "Prepare journal entries and account reconciliations",
      "Support month-end and year-end close on a fixed calendar",
      "Assist external auditors with schedules and requests",
      "Suggest improvements to manual processes",
    ],
    requirements: [
      "Degree in accounting or finance; CPA in progress is an asset",
      "2+ years of accounting experience",
      "Advanced Excel and experience with an ERP system",
    ],
  },
  {
    id: "payroll-administrator-fernwood",
    title: "Payroll Administrator",
    company: "Fernwood Business Services",
    location: "Hamilton",
    workplace: "On-site",
    type: "Part-time",
    category: "Finance",
    salary: { min: 26, max: 31, period: "hour" },
    posted: "2026-11-27",
    summary:
      "Run bi-weekly payroll for a group of small and medium businesses, three days a week.",
    responsibilities: [
      "Process bi-weekly payroll for around 400 employees",
      "Handle source deductions, ROEs and year-end T4s",
      "Answer payroll questions from employees and managers",
    ],
    requirements: [
      "1+ year of Canadian payroll experience",
      "Payroll Compliance Practitioner (PCP) designation is an asset",
      "High attention to detail and discretion with sensitive data",
    ],
  },
  {
    id: "front-desk-agent-lumen-pine",
    title: "Front Desk Agent",
    company: "Lumen & Pine Hotels",
    location: "Ottawa",
    workplace: "On-site",
    type: "Full-time",
    category: "Administrative",
    salary: { min: 20, max: 23, period: "hour" },
    posted: "2026-12-13",
    summary:
      "Be the first face guests see at a busy downtown boutique hotel, handling check-ins, requests and local recommendations.",
    responsibilities: [
      "Check guests in and out and manage room assignments",
      "Respond to guest requests in person, by phone and by message",
      "Handle payments and daily cash reconciliation",
      "Work closely with housekeeping and maintenance",
    ],
    requirements: [
      "1+ year in a guest-facing role",
      "Available for rotating shifts, including weekends",
      "French is an asset",
    ],
  },
  {
    id: "line-cook-rotational-lumen-pine",
    title: "Line Cook, Seasonal Rotation",
    company: "Lumen & Pine Hotels",
    location: "Kitchener-Waterloo",
    workplace: "On-site",
    type: "Rotational",
    category: "Culinary",
    salary: { min: 19, max: 22, period: "hour" },
    posted: "2026-12-05",
    summary:
      "Cook across three partner kitchens on a planned rotation, building range while covering peak seasons.",
    responsibilities: [
      "Prepare and plate dishes to recipe and timing standards",
      "Rotate between partner kitchens on a published 6-week schedule",
      "Keep stations clean and follow food safety standards",
    ],
    requirements: [
      "Food Handler certification",
      "1+ year of kitchen experience",
      "Reliable transportation within the region",
    ],
  },
  {
    id: "event-coordinator-lumen-pine",
    title: "Event Coordinator",
    company: "Lumen & Pine Hotels",
    location: "Toronto",
    workplace: "On-site",
    type: "Contract",
    category: "Hospitality",
    salary: { min: 52000, max: 60000, period: "year" },
    posted: "2026-11-24",
    summary:
      "Plan and run corporate events and weddings from first enquiry to the final thank-you note. Twelve-month contract.",
    responsibilities: [
      "Manage event timelines, vendors and room layouts",
      "Be the on-site lead on event days",
      "Prepare proposals and track budgets",
    ],
    requirements: [
      "2+ years coordinating events in hospitality",
      "Organised, unflappable and great with clients",
      "Evening and weekend availability",
    ],
  },
  {
    id: "rpn-float-pool-riverbend",
    title: "Registered Practical Nurse, Float Pool",
    company: "Riverbend Health Collective",
    location: "London",
    workplace: "On-site",
    type: "Rotational",
    category: "Healthcare",
    salary: { min: 34, max: 40, period: "hour" },
    posted: "2026-12-14",
    summary:
      "Rotate across medicine, surgery and long-term care units, filling gaps where patients need you most.",
    responsibilities: [
      "Provide nursing care across several units on a planned rotation",
      "Administer medications and document care accurately",
      "Collaborate with RNs, physicians and allied health staff",
    ],
    requirements: [
      "Current registration with the College of Nurses of Ontario",
      "BLS certification",
      "Adaptable and comfortable changing units",
    ],
  },
  {
    id: "medical-office-assistant-riverbend",
    title: "Medical Office Assistant",
    company: "Riverbend Health Collective",
    location: "Mississauga",
    workplace: "On-site",
    type: "Part-time",
    category: "Healthcare",
    salary: { min: 21, max: 24, period: "hour" },
    posted: "2026-12-08",
    summary:
      "Keep a busy family practice running smoothly by managing bookings, records and patient questions.",
    responsibilities: [
      "Book appointments and manage the daily schedule",
      "Update electronic medical records",
      "Handle OHIP billing and patient intake",
    ],
    requirements: [
      "Medical office administration diploma or equivalent experience",
      "Experience with an EMR system",
      "Warm, patient phone manner",
    ],
  },
  {
    id: "physiotherapy-assistant-riverbend",
    title: "Physiotherapy Assistant",
    company: "Riverbend Health Collective",
    location: "Ottawa",
    workplace: "On-site",
    type: "Full-time",
    category: "Healthcare",
    posted: "2026-11-30",
    summary:
      "Support registered physiotherapists with patient exercise programs in an outpatient clinic.",
    responsibilities: [
      "Guide patients through prescribed exercise programs",
      "Prepare treatment areas and equipment",
      "Record progress notes for the supervising physiotherapist",
    ],
    requirements: [
      "Physiotherapist or rehabilitation assistant diploma",
      "CPR and First Aid certification",
      "Encouraging, people-first approach",
    ],
  },
  {
    id: "executive-assistant-fernwood",
    title: "Executive Assistant",
    company: "Fernwood Business Services",
    location: "Toronto",
    workplace: "Hybrid",
    type: "Full-time",
    category: "Administrative",
    salary: { min: 60000, max: 70000, period: "year" },
    posted: "2026-12-09",
    summary:
      "Keep two senior leaders organised, prepared and on time, and help run the office.",
    responsibilities: [
      "Manage complex calendars, travel and expenses",
      "Prepare meeting agendas, notes and follow-ups",
      "Act as a trusted first point of contact",
    ],
    requirements: [
      "3+ years supporting senior leaders",
      "Excellent written communication and discretion",
      "Strong with Microsoft 365 or Google Workspace",
    ],
  },
  {
    id: "office-administrator-keystone",
    title: "Office Administrator",
    company: "Keystone Build Group",
    location: "Hamilton",
    workplace: "On-site",
    type: "Full-time",
    category: "Administrative",
    salary: { min: 48000, max: 54000, period: "year" },
    posted: "2026-11-21",
    summary:
      "Run the front office for a general contractor: reception, supplies, records and site paperwork.",
    responsibilities: [
      "Greet visitors and manage incoming calls and mail",
      "Track site documentation and safety records",
      "Order office and site supplies",
    ],
    requirements: [
      "1+ year of office administration experience",
      "Organised and comfortable juggling priorities",
      "Construction industry experience is an asset",
    ],
  },
  {
    id: "site-supervisor-rotational-keystone",
    title: "Site Supervisor, Rotational",
    company: "Keystone Build Group",
    location: "Kitchener-Waterloo",
    workplace: "On-site",
    type: "Rotational",
    category: "Construction",
    salary: { min: 85000, max: 98000, period: "year" },
    posted: "2026-12-07",
    summary:
      "Lead daily operations on mid-rise residential sites on a rotation between two active projects.",
    responsibilities: [
      "Coordinate trades, deliveries and daily schedules",
      "Enforce health and safety standards on site",
      "Report progress and risks to the project manager",
    ],
    requirements: [
      "5+ years in construction, 2+ supervising",
      "Working at Heights and supervisor health and safety training",
      "Valid driver's licence",
    ],
  },
  {
    id: "general-labourer-keystone",
    title: "General Labourer",
    company: "Keystone Build Group",
    location: "London",
    workplace: "On-site",
    type: "Contract",
    category: "Construction",
    salary: { min: 22, max: 25, period: "hour" },
    posted: "2026-12-01",
    summary:
      "Support site crews with material handling, clean-up and general tasks. Three-month contract with potential to extend.",
    responsibilities: [
      "Load, unload and move materials safely",
      "Keep the site clean and hazards clear",
      "Assist skilled trades as directed",
    ],
    requirements: [
      "Steel-toe boots and Working at Heights certification",
      "Able to lift 25 kg and work outdoors",
      "Reliable and punctual",
    ],
  },
  {
    id: "customer-support-specialist-brightdesk",
    title: "Customer Support Specialist",
    company: "Brightdesk Support Co.",
    location: "Remote",
    workplace: "Remote",
    type: "Part-time",
    category: "Customer Service",
    salary: { min: 20, max: 22, period: "hour" },
    posted: "2026-12-14",
    summary:
      "Help customers by chat and email for a home services platform. Flexible 20 to 25 hour weeks.",
    responsibilities: [
      "Answer chat and email enquiries with empathy and accuracy",
      "Log issues clearly and escalate when needed",
      "Suggest help centre improvements from real conversations",
    ],
    requirements: [
      "1+ year in a customer support role",
      "Excellent written English; French is an asset",
      "Quiet home workspace and reliable internet",
    ],
  },
  {
    id: "contact-centre-team-lead-brightdesk",
    title: "Contact Centre Team Lead",
    company: "Brightdesk Support Co.",
    location: "Mississauga",
    workplace: "On-site",
    type: "Full-time",
    category: "Customer Service",
    salary: { min: 55000, max: 63000, period: "year" },
    posted: "2026-11-28",
    summary:
      "Coach a team of twelve agents to deliver friendly, first-time resolution for a utility provider.",
    responsibilities: [
      "Run daily huddles and one-to-one coaching",
      "Monitor service levels and quality scores",
      "Handle escalated customer calls",
    ],
    requirements: [
      "2+ years in a contact centre, 1+ in a lead role",
      "Confident with workforce and CRM tools",
      "Coaching style that is direct and supportive",
    ],
  },
];

/** Approximate yearly value, so hourly and salaried roles sort together. */
export function annualSalary(job: Job) {
  if (!job.salary) return 0;
  const mid = (job.salary.min + job.salary.max) / 2;
  return mid * PER_YEAR[job.salary.period];
}

export const FEATURED_JOB_IDS = [
  "frontend-developer-northpoint",
  "line-cook-rotational-lumen-pine",
  "site-supervisor-rotational-keystone",
  "front-desk-agent-lumen-pine",
];

/** Sample listings are the ones in this file; anything else was posted by an employer. */
export function isSampleJob(id: string): boolean {
  return jobs.some((j) => j.id === id);
}
