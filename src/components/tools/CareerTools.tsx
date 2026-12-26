"use client";

import { ArrowUpRight, Sparkles } from "lucide-react";
import dynamic from "next/dynamic";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { Sheet } from "@/components/ui/dialog";

// Loads only when it is opened.
const WorkStyleQuiz = dynamic(() => import("./WorkStyleQuiz").then((m) => m.WorkStyleQuiz), { ssr: false });

/** The work style quiz on the job board. Whether it is open lives in the URL (?tool=quiz), so it can be linked to. */
export function CareerTools() {
  const params = useSearchParams();
  const router = useRouter();
  const pathname = usePathname();
  const open = params.get("tool") === "quiz";

  function setOpen(show: boolean) {
    const next = new URLSearchParams(params.toString());
    if (show) next.set("tool", "quiz");
    else next.delete("tool");
    const qs = next.toString();
    router.replace(qs ? `${pathname}?${qs}` : pathname, { scroll: false });
  }

  return (
    <>
      <nav aria-label="Career tools" className="hidden lg:block">
        <button
          type="button"
          onClick={() => setOpen(true)}
          aria-haspopup="dialog"
          className="group flex w-full items-center gap-3.5 rounded-xl border border-line bg-paper p-3 pr-4 text-left transition-[border-color,box-shadow,transform] duration-200 hover:-translate-y-0.5 hover:border-ink hover:shadow-lift"
        >
          <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-ink text-paper">
            <Sparkles aria-hidden className="size-5" />
          </span>
          <span className="min-w-0 flex-1">
            <span className="block text-xs text-mute">Not sure what fits you?</span>
            <span className="block font-medium text-fg">Take the work style quiz</span>
          </span>
          <span className="text-xs text-mute">2 min</span>
          <ArrowUpRight aria-hidden className="size-4 text-ink transition-transform duration-200 group-hover:translate-x-0.5 group-hover:-translate-y-0.5" />
        </button>
      </nav>

      <Sheet open={open} onClose={() => setOpen(false)} title="Work style quiz">
        {open && <WorkStyleQuiz />}
      </Sheet>
    </>
  );
}
