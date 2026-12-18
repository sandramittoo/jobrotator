import { Bookmark, SearchX } from "lucide-react";
import { LogoMark } from "@/components/layout/Logo";
import { Button } from "@/components/ui/Button";

export function EmptyState({ savedView, onClear }: { savedView: boolean; onClear: () => void }) {
  const Icon = savedView ? Bookmark : SearchX;
  return (
    <div className="mt-4 flex flex-col items-center rounded-[1rem] bg-surface px-6 py-16 text-center sm:py-20">
      <div className="relative grid size-24 place-items-center">
        <LogoMark spin className="absolute inset-0 size-24 text-fg/10" />
        <span className="grid size-12 place-items-center rounded-xl bg-paper text-fg">
          <Icon aria-hidden className="size-5" />
        </span>
      </div>
      <h2 className="mt-6 font-display text-2xl font-bold tracking-[-0.03em]">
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
