import { EmptySearch } from "@/components/illustrations/Spots";
import { Button } from "@/components/ui/Button";

export function EmptyState({ savedView, onClear }: { savedView: boolean; onClear: () => void }) {
  return (
    <div className="mt-4 flex flex-col items-center rounded-[1rem] bg-surface px-6 py-16 text-center sm:py-20">
      <EmptySearch saved={savedView} className="w-44 sm:w-52" />
      <h2 className="mt-4 font-display text-2xl font-bold tracking-[-0.03em]">
        {savedView ? "Nothing saved yet" : "No roles match those filters"}
      </h2>
      <p className="mt-2 max-w-sm leading-relaxed text-ink-soft">
        {savedView
          ? "Tap the bookmark on any role to keep it here for later. Saved roles stay on this device."
          : "Try a broader keyword, another location, or turn off a filter or two."}
      </p>
      <Button variant="outline" onClick={onClear} className="mt-7">
        {savedView ? "Browse all roles" : "Clear filters"}
      </Button>
    </div>
  );
}
