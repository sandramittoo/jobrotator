import type { StaticImageData } from "next/image";
import bar from "@/assets/cert-bar.jpg";
import firstAid from "@/assets/cert-firstaid.jpg";
import food from "@/assets/cert-food.jpg";
import heights from "@/assets/cert-heights.jpg";
import safety from "@/assets/cert-safety.jpg";
import security from "@/assets/cert-security.jpg";
import whmis from "@/assets/cert-whmis.jpg";

/**
 * Certificates that common openings ask for, and where people in Ontario get
 * them. Every link goes to the official program or the province's own page,
 * checked December 2026. Keep the wording to what those pages say.
 */
export type Certificate = {
  name: string;
  /** Where it is usually asked for. */
  forWork: string;
  about: string;
  links: { label: string; href: string }[];
  photo: StaticImageData;
  alt: string;
};

export const CERTIFICATES: Certificate[] = [
  {
    name: "Food Handler",
    photo: food,
    alt: "A cook in a white apron preparing fresh pasta at a kitchen counter",
    forWork: "Restaurants, cafes and kitchens",
    about:
      "Food service premises in Ontario need a certified food handler on site. Training comes from local public health units and providers the province recognizes, and certificates are generally good for five years.",
    links: [{ label: "Food handler training (Ontario)", href: "https://www.ontario.ca/page/food-handler-training-and-certification" }],
  },
  {
    name: "Smart Serve",
    photo: bar,
    alt: "A bartender pouring a drink over ice at a bar",
    forWork: "Bars, restaurants and events that serve alcohol",
    about: "The responsible alcohol service training for people who serve, sell or deliver alcohol in Ontario. It is taken online.",
    links: [{ label: "Smart Serve", href: "https://www.smartserve.ca/" }],
  },
  {
    name: "Working at Heights",
    photo: heights,
    alt: "A roofer clipping a rope into his safety harness on a sloped roof",
    forWork: "Construction sites",
    about:
      "Required for workers on Ontario construction projects who could fall. It must come from a training provider the province has approved, and the province's page lets you find one.",
    links: [{ label: "Working at heights training (Ontario)", href: "https://www.ontario.ca/page/training-working-heights" }],
  },
  {
    name: "WHMIS",
    photo: whmis,
    alt: "Gloved hands holding safety goggles in front of a high-visibility jacket",
    forWork: "Warehouses, cleaning, manufacturing and labs",
    about:
      "Training on working safely with hazardous products. Workers must be trained before they handle them. A general online course is available for a small fee from the Canadian Centre for Occupational Health and Safety.",
    links: [
      { label: "About WHMIS (Ontario)", href: "https://www.ontario.ca/page/workplace-hazardous-materials-information-system-whmis" },
      { label: "WHMIS course (CCOHS)", href: "https://www.ccohs.ca/products/courses/whmis_workers/" },
    ],
  },
  {
    name: "Health and Safety Awareness",
    photo: safety,
    alt: "A worker in a high-visibility vest holding a hard hat and work gloves",
    forWork: "Every job in Ontario",
    about:
      "Basic health and safety awareness training that every Ontario worker needs. The province has a free workbook that you print, complete and sign as your record.",
    links: [
      { label: "Free workbook (Ontario)", href: "https://www.ontario.ca/document/worker-health-and-safety-awareness-workbook" },
      { label: "Health and safety training (Ontario)", href: "https://www.ontario.ca/page/health-and-safety-training" },
    ],
  },
  {
    name: "First Aid and CPR",
    photo: firstAid,
    alt: "Hands doing chest compressions on a CPR training manikin",
    forWork: "Childcare, security, fitness and many other jobs",
    about: "Courses that teach first aid and CPR, with a certificate at the end. Offered across Ontario by St. John Ambulance and the Canadian Red Cross.",
    links: [
      { label: "St. John Ambulance", href: "https://www.sja.ca/en/first-aid-training" },
      { label: "Canadian Red Cross", href: "https://www.redcross.ca/training-and-certification" },
    ],
  },
  {
    name: "Security Guard Licence",
    photo: security,
    alt: "Two security guards in high-visibility vests standing outside a building",
    forWork: "Security work",
    about:
      "You need a licence to work as a security guard in Ontario. It takes a basic training course of at least 40 hours, including first aid and CPR, and a ministry test.",
    links: [
      { label: "Get the licence (Ontario)", href: "https://www.ontario.ca/page/security-guard-or-private-investigator-licence-individuals" },
      { label: "Find a training provider (Ontario)", href: "https://www.ontario.ca/page/security-guard-and-private-investigator-basic-training-providers" },
    ],
  },
];
