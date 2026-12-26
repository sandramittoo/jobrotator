/** A CV filled in on the site, from when it had a CV builder. Applications sent with one can still be read. */
export type CvData = {
  name: string;
  headline: string;
  email: string;
  phone: string;
  location: string;
  summary: string;
  experience: { role: string; company: string; dates: string; details: string }[];
  education: { qualification: string; school: string; year: string }[];
  skills: string;
};

export const emptyCv: CvData = {
  name: "",
  headline: "",
  email: "",
  phone: "",
  location: "",
  summary: "",
  experience: [],
  education: [],
  skills: "",
};

export function skillList(skills: string) {
  return skills
    .split(",")
    .map((s) => s.trim())
    .filter(Boolean);
}
