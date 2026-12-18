import type { ClerkProvider } from "@clerk/nextjs";
import type { ComponentProps } from "react";

type Appearance = NonNullable<ComponentProps<typeof ClerkProvider>["appearance"]>;

/**
 * Clerk's sign-in and sign-up forms in the site's own look: Figtree from the
 * layout's font variable, royal blue from --color-ink, the text and line
 * colours from globals.css, and the 1rem corners the site's cards use.
 * The card frame is dropped so the form sits on the page like the old one.
 */
export const clerkTheme: Appearance = {
  variables: {
    colorPrimary: "#1b3a9a", // --color-ink
    colorPrimaryForeground: "#ffffff", // --color-paper
    colorForeground: "#141a2e", // --color-fg
    colorMutedForeground: "#5f6577", // --color-mute
    colorBackground: "#ffffff",
    colorInput: "#ffffff",
    colorInputForeground: "#141a2e",
    colorBorder: "#cdd1d9", // --color-line-strong
    colorDanger: "#b42318", // --color-danger
    colorSuccess: "#1f7a4d", // --color-success
    colorNeutral: "#141a2e",
    fontFamily: "var(--font-figtree), ui-sans-serif, system-ui, sans-serif",
    fontFamilyButtons: "var(--font-figtree), ui-sans-serif, system-ui, sans-serif",
    fontSize: "1rem",
    borderRadius: "1rem",
  },
  elements: {
    rootBox: { width: "100%" },
    // Clerk rounds and clips this box; with the frame dropped it would shave the
    // outer corners off the social buttons and inputs, so it neither rounds nor clips.
    cardBox: { width: "100%", maxWidth: "100%", boxShadow: "none", border: "none", "&&": { overflow: "visible", borderRadius: 0 } },
    card: { boxShadow: "none", padding: 0, background: "transparent" },
    footer: { background: "transparent" },
    // Flat royal blue like the site's Button, and inputs with the site's visible edge.
    // "&&" doubles the selector so these win over Clerk's own styles.
    formButtonPrimary: {
      fontWeight: 500,
      textTransform: "none",
      height: "3rem",
      "&&": { boxShadow: "none", backgroundImage: "none" },
      "&&::after": { display: "none" },
    },
    formFieldInput: {
      height: "2.75rem",
      // A real border, not Clerk's ring shadow, which the frameless card clips at the sides.
      "&&": { border: "1px solid #cdd1d9", boxShadow: "none" },
      "&&:hover": { borderColor: "#1b3a9a" },
      "&&:focus": { borderColor: "#1b3a9a", boxShadow: "inset 0 0 0 1px #1b3a9a" },
    },
    dividerLine: { "&&": { backgroundColor: "#e6e8ec" } }, // --color-line; Clerk's default is nearly invisible
    socialButtonsBlockButton: { "&&": { border: "1px solid #cdd1d9", boxShadow: "none" }, "&&::after": { display: "none" } },
  },
};

/**
 * For forms placed on our own pages, which already show the heading and the
 * "Already have an account?" style links, so Clerk's copies are hidden.
 */
export const clerkFormTheme: Appearance = {
  ...clerkTheme,
  elements: { ...clerkTheme.elements, header: { display: "none" }, footerAction: { display: "none" } },
};
