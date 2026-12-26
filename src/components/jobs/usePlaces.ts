"use client";

import { useAccount } from "@/components/auth/useAccount";
import { remoteEnabled } from "@/lib/platform";
import { useMyPlaces } from "@/lib/platform/remote";
import type { MemberLine } from "@/lib/platform/remoteTypes";

const NONE = new Map<string, MemberLine>();

function useRemotePlaces() {
  const { signedIn, role } = useAccount();
  return useMyPlaces(signedIn && role === "member");
}

/** A signed-in member's place in line for the roles on the board. Decided at build time: the demo board has no lines. */
export const usePlaces: () => Map<string, MemberLine> = remoteEnabled ? useRemotePlaces : () => NONE;
