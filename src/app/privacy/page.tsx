import type { Metadata } from "next";
import { ContactLine } from "@/components/legal/ContactLine";
import { LegalPage } from "@/components/legal/LegalPage";
import { PHONE_CHECK } from "@/lib/platform/phoneCheck";

export const metadata: Metadata = {
  title: "Privacy Policy",
  description: "What Job Rotator collects, why, who can see it and the choices you have.",
  alternates: { canonical: "/privacy" },
};

export default function PrivacyPage() {
  return (
    <LegalPage
      eyebrow="Privacy"
      title="Privacy Policy"
      intro={
        <p>
          Job Rotator connects people looking for work with employers who need them. To do that well we need some
          personal information. This page explains what we collect, why, who can see it and the choices you have. We
          never sell your information.
        </p>
      }
      sections={[
        {
          id: "collect",
          title: "What we collect",
          body: (
            <>
              <ul>
                <li><strong>Your account:</strong> your name, email, phone number and a password, which we store only in a scrambled (hashed) form.</li>
                <li><strong>Your profile:</strong> your skills, experience, where you live and can travel, when you can work, and the kinds of work you want.</li>
                <li><strong>Education and certificates:</strong> degrees, diplomas, certificates and licences, and the proof you upload for them.</li>
                <li><strong>Optional private details:</strong> if you choose to tell us you are a student, a senior, interested in volunteering, or looking for a fair chance after a past record, and who referred you.</li>
                <li><strong>For employers:</strong> your company, contact details and the openings you post.</li>
                <li><strong>Your activity:</strong> the offers you receive and how you answer them, your placements, references and any contract buyouts.</li>
                <li><strong>Payments:</strong> handled by our payment provider, Stripe. We do not see or store your full card number. If you connect a bank account to receive a buyout, Stripe collects and keeps the bank details and anything it needs to confirm who you are. We see only the bank&apos;s name, the last four digits and whether the account is ready.</li>
                <li><strong>Your member agreement:</strong> which version you signed, the name you typed to sign it, when, and the internet address and browser you signed from, kept as proof of the signature.</li>
              </ul>
            </>
          ),
        },
        {
          id: "use",
          title: "How we use it",
          body: (
            <ul>
              <li>To place you in line for openings that fit your skills, and to send you offers in order.</li>
              {PHONE_CHECK && (
                <li>To confirm your phone number with a text code, so each person has one account. Our sign-in provider, Clerk, sends the text.</li>
              )}
              <li>To show an employer your first name and resume when it is choosing its rotation group, when you apply to its role, or when it offers you work.</li>
              <li>To share your contact details with an employer once you say yes to their offer.</li>
              <li>To check your certificates and qualifications before a placement.</li>
              <li>To keep a record of your placements, references and buyouts.</li>
              <li>To take membership payments and pay out buyouts.</li>
              <li>To contact you about your account, offers and changes to our service, and to improve the platform.</li>
            </ul>
          ),
        },
        {
          id: "who-sees",
          title: "Who can see your information",
          body: (
            <>
              <p>
                <strong>Most of the time employers see your match, not your name,</strong> while you are in line: for
                example &ldquo;Candidate 2, primary skill, same city&rdquo;. An employer sees your first name, and can
                open your resume if you add one, in three cases: it has offered you the work, you applied to its role,
                or you are in line for its rotation role and it is choosing who joins the group. The contact details on
                your profile are shared only with the employer whose offer you accept.
              </p>
              <p>
                <strong>Your resume is shown as you wrote it,</strong> including any phone number or address in it. We
                record each time it is opened by someone else, and you can replace or remove it at any time. If you apply from
                the job board, that employer sees the details and resume you send with the form.
              </p>
              <p>
                <strong>Your optional private details are never shown to employers</strong> and never change your place
                in line. Only the Job Rotator team can see them, to point you to the right programmes.
              </p>
              <p>
                Proof of your qualifications is seen only by the Job Rotator team members who check it.
              </p>
              <p>
                <strong>Your member card</strong> (the QR code on your profile) shows whoever you give it to your
                working profile: your first name and last initial, city, headline and what you wrote about yourself, your
                skills and experience, the work you are looking for and when you can start, your education and
                certificates, the placements you have had through us and their references, when you joined, and that you
                signed the agreement{PHONE_CHECK ? " and confirmed your phone" : ""}. The card itself never shows your surname, phone number,
                email, address or optional private details. You can replace the code at any time, and the old one stops
                working.
              </p>
              <p>
                <strong>Your resume can be opened from your member card</strong> while &ldquo;Show my resume on my
                card&rdquo; is on. It is on when you first add a resume, and you can turn it off at any time. While it is
                on, anyone who has your QR code or card link can read the whole file, including any surname, phone number
                or address in it.
              </p>
            </>
          ),
        },
        {
          id: "providers",
          title: "Service providers",
          body: (
            <p>
              We use trusted providers to run the platform, such as hosting, our database, email delivery and Stripe for
              payments and payouts. They handle your information only to provide their service to us, under agreements that require
              them to protect it.
            </p>
          ),
        },
        {
          id: "keep",
          title: "How long we keep it",
          body: (
            <p>
              We keep your information while your account is open. If you close your account we delete your profile and
              uploaded documents, except for records we must keep by law, such as payment records.
            </p>
          ),
        },
        {
          id: "choices",
          title: "Your choices and rights",
          body: (
            <ul>
              <li>See and correct your information at any time from your profile.</li>
              <li>Pause your profile so you receive no offers.</li>
              <li>Remove optional private details whenever you like.</li>
              <li>Ask for a copy of your information, or ask us to delete it.</li>
              <li>Withdraw your consent, which may mean we can no longer place you.</li>
            </ul>
          ),
        },
        {
          id: "security",
          title: "Keeping it safe",
          body: (
            <p>
              Passwords are stored only in hashed form, information travels over encrypted connections, and access to
              personal information is limited to the people who need it to do their job.
            </p>
          ),
        },
        {
          id: "age",
          title: "Age",
          body: <p>You must be old enough to work legally where you live to create a member account.</p>,
        },
        {
          id: "changes",
          title: "Changes and contact",
          body: (
            <>
              <p>If we change this policy we will update the date at the top and tell members about important changes.</p>
              <ContactLine />
            </>
          ),
        },
      ]}
    />
  );
}
