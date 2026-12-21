"use client";

import type { Category } from "@/data/jobs";
import { remoteEnabled } from "@/lib/platform";
import { nichesFor } from "@/lib/platform/niches";
import { useNiches } from "@/lib/platform/remote";
import { usePlatform } from "@/lib/platform/store";

function useRemoteNiches(field: Category) {
  const all = useNiches(true);
  return all.data?.find((f) => f.field === field)?.niches ?? nichesFor(field);
}

function useDemoNiches(field: Category) {
  const state = usePlatform();
  return nichesFor(field, state?.niches);
}

/**
 * A field's niches, admin additions included: from the API when the site uses
 * it, else from the demo store. Chosen once, as remoteEnabled never changes.
 */
export const useFieldNiches: (field: Category) => string[] = remoteEnabled
  ? useRemoteNiches
  : useDemoNiches;
