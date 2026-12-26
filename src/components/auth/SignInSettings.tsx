"use client";

import { useClerk } from "@clerk/nextjs";
import { Settings } from "lucide-react";
import { Panel, PanelTitle } from "@/components/platform/ui";
import { Button } from "@/components/ui/Button";

/** Opens the sign-in service's own window: email, password, connected accounts and devices. Only where real accounts are on. */
export function useSignInSettings() {
  const { openUserProfile } = useClerk();
  return () => openUserProfile();
}

export function SignInSettings({ email }: { email: string }) {
  const open = useSignInSettings();
  return (
    <Panel>
      <PanelTitle>Sign-in details</PanelTitle>
      <div className="flex flex-wrap items-center justify-between gap-4">
        <p className="min-w-0 flex-1 basis-60 text-ink-soft">
          You sign in as <span className="font-medium break-words text-fg">{email}</span>. Change your email or password, connect Google, or see where you are signed in.
        </p>
        <Button size="sm" variant="outline" onClick={open}>
          <Settings aria-hidden className="size-3.5" />
          Change sign-in details
        </Button>
      </div>
    </Panel>
  );
}
