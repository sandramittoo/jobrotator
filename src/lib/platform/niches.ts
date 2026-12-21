/**
 * The fixed niches within each field, so a role for a pastry chef only reaches
 * people who do pastry. Port of api/src/JobRotator.Api/Rotation/Niches.cs: the
 * two lists must stay identical. Admins can add more.
 */
import type { Category } from "@/data/jobs";

export const DEFAULT_NICHES: Record<Category, string[]> = {
  Tech: [
    "Help desk",
    "IT support",
    "Web developer",
    "Data analyst",
    "QA tester",
    "Network technician",
  ],
  Finance: [
    "Bookkeeper",
    "Payroll",
    "Accounts payable",
    "Bank teller",
    "Tax preparer",
  ],
  Culinary: [
    "Line cook",
    "Prep cook",
    "Pastry",
    "Dishwasher",
    "Server",
    "Barista",
  ],
  Hospitality: [
    "Front desk",
    "Housekeeping",
    "Event staff",
    "Concierge",
    "Banquet server",
  ],
  Healthcare: [
    "Personal support worker",
    "Medical receptionist",
    "Pharmacy assistant",
    "Dental assistant",
    "Care aide",
  ],
  Administrative: [
    "Receptionist",
    "Data entry",
    "Office assistant",
    "Scheduler",
    "Records clerk",
  ],
  Construction: [
    "General labourer",
    "Carpenter",
    "Electrician's helper",
    "Painter",
    "Flagger",
  ],
  "Customer Service": [
    "Call centre",
    "Cashier",
    "Retail associate",
    "Stock and warehouse",
    "Customer support",
  ],
};

export function nicheKey(name: string) {
  return name.toLowerCase().replace(/[^a-z0-9]/g, "");
}

/**
 * Whether a skill's title counts as the niche. Loose, as certificate names
 * are, so a free-text title written before niches existed still matches:
 * "Pastry chef" is Pastry, "Line Cook" is Line cook.
 */
export function nicheMatches(title: string, niche: string) {
  const have = nicheKey(title);
  const want = nicheKey(niche);
  return (
    have.length > 2 &&
    want.length > 2 &&
    (have === want || have.includes(want) || want.includes(have))
  );
}

/** A field's niches: the fixed list, then any an admin added (sorted by name). */
export function nichesFor(
  field: Category,
  added?: Partial<Record<Category, string[]>>,
) {
  return [
    ...DEFAULT_NICHES[field],
    ...[...(added?.[field] ?? [])].sort((a, b) => a.localeCompare(b)),
  ];
}
