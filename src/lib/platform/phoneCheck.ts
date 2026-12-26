/**
 * Whether members must confirm their phone with a text code before they are
 * offered work. Off for now: signing the agreement is enough. To turn it on,
 * set this and TrustRules.PhoneCheck in the API to true, and switch phone
 * codes on in Clerk.
 */
export const PHONE_CHECK: boolean = false;

/** Whether a member has done everything asked before they are offered work. Port of TrustRules.FinishedJoining. */
export const finishedJoining = (m: { agreement: unknown; phoneVerifiedAt: string | null }) =>
  !!m.agreement && (!!m.phoneVerifiedAt || !PHONE_CHECK);
