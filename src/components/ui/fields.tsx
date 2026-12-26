"use client";

import { Check, ChevronDown, ChevronUp, CircleAlert, FileUp, FileCheck2 } from "lucide-react";
import {
  useEffect,
  useId,
  useRef,
  useState,
  type InputHTMLAttributes,
  type ReactNode,
  type TextareaHTMLAttributes,
} from "react";
import { cn } from "@/lib/format";
import { HONEYPOT_FIELD } from "@/lib/schemas";

type Tone = "light" | "dark";

type FieldProps = {
  id: string;
  labelId?: string;
  label: string;
  error?: string;
  hint?: string;
  optional?: boolean;
  tone?: Tone;
  className?: string;
  children: ReactNode;
};

export function Field({ id, labelId, label, error, hint, optional, tone = "light", className, children }: FieldProps) {
  return (
    <div className={cn("flex flex-col gap-1.5", className)}>
      <label
        id={labelId}
        htmlFor={id}
        className={cn("text-sm font-medium", tone === "dark" ? "text-paper" : "text-fg")}
      >
        {label}
        {optional && (
          <span className={cn("font-normal", tone === "dark" ? "text-white/65" : "text-mute")}>
            {" "}
            (optional)
          </span>
        )}
      </label>
      {children}
      {hint && !error && (
        <p id={`${id}-hint`} className={cn("text-sm", tone === "dark" ? "text-white/65" : "text-mute")}>
          {hint}
        </p>
      )}
      {error && (
        <p
          id={`${id}-error`}
          className={cn(
            "flex items-start gap-1.5 text-sm font-medium",
            tone === "dark" ? "text-[#ffb4a8]" : "text-danger",
          )}
        >
          <CircleAlert aria-hidden className="mt-px size-3.5 shrink-0" />
          {error}
        </p>
      )}
    </div>
  );
}

function controlClass(tone: Tone, error?: string) {
  return cn(
    "w-full rounded-xl border text-base transition-[border-color,box-shadow] duration-150 focus-visible:outline-none focus-visible:ring-4",
    tone === "dark"
      ? "border-white/15 bg-white/[0.06] text-paper placeholder:text-white/50 hover:border-white/35 focus-visible:border-white focus-visible:ring-white/15"
      : "border-line bg-paper text-fg placeholder:text-mute hover:border-line-strong focus-visible:border-ink focus-visible:ring-ink/10",
    error && (tone === "dark" ? "border-[#ffb4a8]" : "border-danger"),
  );
}

function describedBy(id: string, error?: string, hint?: string) {
  return error ? `${id}-error` : hint ? `${id}-hint` : undefined;
}

type Shared = { label: string; error?: string; hint?: string; optional?: boolean; tone?: Tone; fieldClassName?: string };

export function Input({
  label,
  error,
  hint,
  optional,
  tone = "light",
  fieldClassName,
  className,
  ...props
}: Shared & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId();
  const ref = useRef<HTMLInputElement>(null);
  const isNumber = props.type === "number";

  /** Step the number up or down and tell React, as if the person typed it. */
  function step(dir: 1 | -1) {
    const el = ref.current;
    if (!el || el.disabled) return;
    if (el.value === "") el.value = el.min || "0";
    else if (dir === 1) el.stepUp();
    else el.stepDown();
    el.dispatchEvent(new Event("input", { bubbles: true }));
    el.focus();
  }

  const input = (
    <input
      ref={ref}
      id={id}
      aria-invalid={error ? true : undefined}
      aria-describedby={describedBy(id, error, hint)}
      className={cn(controlClass(tone, error), "h-12 px-4", isNumber && "pr-11", className)}
      {...props}
    />
  );

  return (
    <Field id={id} label={label} error={error} hint={hint} optional={optional} tone={tone} className={fieldClassName}>
      {isNumber ? (
        <div className="relative">
          {input}
          {/* Custom up and down buttons; the browser's own spinners are hidden in globals.css. */}
          <div className="absolute inset-y-1.5 right-1.5 flex w-8 flex-col overflow-hidden rounded-lg border border-line bg-surface">
            <button
              type="button"
              tabIndex={-1}
              aria-label={`Increase ${label}`}
              onClick={() => step(1)}
              className="grid flex-1 place-items-center text-ink-soft transition-colors hover:bg-tint hover:text-ink"
            >
              <ChevronUp aria-hidden className="size-3.5" />
            </button>
            <span aria-hidden className="h-px bg-line" />
            <button
              type="button"
              tabIndex={-1}
              aria-label={`Decrease ${label}`}
              onClick={() => step(-1)}
              className="grid flex-1 place-items-center text-ink-soft transition-colors hover:bg-tint hover:text-ink"
            >
              <ChevronDown aria-hidden className="size-3.5" />
            </button>
          </div>
        </div>
      ) : (
        input
      )}
    </Field>
  );
}

export function Textarea({
  label,
  error,
  hint,
  optional,
  tone = "light",
  fieldClassName,
  className,
  ...props
}: Shared & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId();
  return (
    <Field id={id} label={label} error={error} hint={hint} optional={optional} tone={tone} className={fieldClassName}>
      <textarea
        id={id}
        rows={4}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, error, hint)}
        className={cn(controlClass(tone, error), "min-h-28 resize-none px-4 py-3 leading-relaxed", className)}
        {...props}
      />
    </Field>
  );
}

type Option = { value: string; label: string };

type SelectProps = Shared & {
  options: Option[];
  hideLabel?: boolean;
  value?: string;
  defaultValue?: string;
  /** Same shape as a native select's change event, so callers read e.target.value. */
  onChange?: (e: { target: { value: string } }) => void;
  /** Submitted with the form through a hidden input. */
  name?: string;
  id?: string;
  className?: string;
  disabled?: boolean;
  /** No border or padding: for dropdowns sitting inside another control, like the hero search. */
  bare?: boolean;
};

/** How much room there is above and below an element before the screen, or a sheet or card that clips it, cuts a list off. */
function roomAround(el: HTMLElement) {
  const rect = el.getBoundingClientRect();
  let top = 0;
  let bottom = window.innerHeight;
  for (let box = el.parentElement; box && box !== document.body; box = box.parentElement) {
    if (getComputedStyle(box).overflowY === "visible") continue;
    const edge = box.getBoundingClientRect();
    top = Math.max(top, edge.top);
    bottom = Math.min(bottom, edge.bottom);
  }
  return { above: rect.top - top, below: bottom - rect.bottom };
}

/**
 * A custom dropdown that looks the same on every device. It follows the
 * ARIA "select-only combobox" pattern: arrow keys, Home and End, typing a
 * letter to jump, Enter or Space to choose and Escape to close. It opens
 * upwards when there is no room below.
 */
export function Select({
  label,
  hideLabel,
  error,
  hint,
  optional,
  tone = "light",
  fieldClassName,
  className,
  options,
  value: controlled,
  defaultValue,
  onChange,
  name,
  disabled,
  bare = false,
}: SelectProps) {
  const id = useId();
  const listId = `${id}-list`;
  const labelId = `${id}-label`;
  const [own, setOwn] = useState(defaultValue ?? options[0]?.value ?? "");
  const value = controlled ?? own;
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const [up, setUp] = useState(false);
  const [maxHeight, setMaxHeight] = useState(288);
  const rootRef = useRef<HTMLDivElement>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const listRef = useRef<HTMLUListElement>(null);
  const typed = useRef({ text: "", at: 0 });

  const selectedIndex = Math.max(0, options.findIndex((o) => o.value === value));
  const selected = options[selectedIndex];

  function show() {
    if (disabled) return;
    if (buttonRef.current) {
      const { above, below } = roomAround(buttonRef.current);
      const opensUp = below < Math.min(300, options.length * 44 + 16) && above > below;
      setUp(opensUp);
      setMaxHeight(Math.max(140, Math.min(288, (opensUp ? above : below) - 16)));
    }
    setActive(selectedIndex);
    setOpen(true);
  }

  function choose(i: number) {
    const o = options[i];
    if (!o) return;
    if (controlled === undefined) setOwn(o.value);
    if (o.value !== value) onChange?.({ target: { value: o.value } });
    setOpen(false);
    buttonRef.current?.focus();
  }

  // Close on outside click.
  useEffect(() => {
    if (!open) return;
    function onDown(e: PointerEvent) {
      if (!rootRef.current?.contains(e.target as Node)) setOpen(false);
    }
    document.addEventListener("pointerdown", onDown);
    return () => document.removeEventListener("pointerdown", onDown);
  }, [open]);

  // Keep the active option in view.
  useEffect(() => {
    if (!open) return;
    listRef.current?.querySelector<HTMLElement>(`[data-index="${active}"]`)?.scrollIntoView({ block: "nearest" });
  }, [open, active]);

  function onKeyDown(e: React.KeyboardEvent) {
    const last = options.length - 1;
    if (!open) {
      if (["ArrowDown", "ArrowUp", "Enter", " "].includes(e.key)) {
        e.preventDefault();
        show();
      }
      return;
    }
    switch (e.key) {
      case "ArrowDown":
        e.preventDefault();
        setActive((i) => Math.min(last, i + 1));
        return;
      case "ArrowUp":
        e.preventDefault();
        setActive((i) => Math.max(0, i - 1));
        return;
      case "Home":
        e.preventDefault();
        setActive(0);
        return;
      case "End":
        e.preventDefault();
        setActive(last);
        return;
      case "Enter":
      case " ":
        e.preventDefault();
        choose(active);
        return;
      case "Escape":
        e.preventDefault();
        setOpen(false);
        return;
      case "Tab":
        setOpen(false);
        return;
    }
    if (e.key.length === 1 && /\S/.test(e.key)) {
      const now = Date.now();
      typed.current = { text: (now - typed.current.at > 600 ? "" : typed.current.text) + e.key.toLowerCase(), at: now };
      const match = options.findIndex((o) => o.label.toLowerCase().startsWith(typed.current.text));
      if (match >= 0) setActive(match);
    }
  }

  const dark = tone === "dark";
  const control = (
    <div ref={rootRef} className="relative">
      {name && <input type="hidden" name={name} value={value} />}
      <button
        ref={buttonRef}
        id={id}
        type="button"
        role="combobox"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={listId}
        aria-activedescendant={open ? `${id}-opt-${active}` : undefined}
        aria-labelledby={hideLabel ? undefined : labelId}
        aria-label={hideLabel ? `${label}: ${selected?.label ?? ""}` : undefined}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, error, hint)}
        disabled={disabled}
        onClick={() => (open ? setOpen(false) : show())}
        onKeyDown={onKeyDown}
        className={cn(
          bare
            ? "flex w-full cursor-pointer items-center justify-between gap-2 bg-transparent text-left text-fg focus-visible:outline-none"
            : cn(
                controlClass(tone, error),
                "flex h-12 cursor-pointer items-center justify-between gap-2 pr-3.5 pl-4 text-left",
                open && (dark ? "border-white ring-4 ring-white/15" : "border-ink ring-4 ring-ink/10"),
              ),
          className,
        )}
      >
        <span className="min-w-0 truncate">{selected?.label}</span>
        <ChevronDown
          aria-hidden
          className={cn(
            "size-4 shrink-0 transition-transform duration-200",
            open && "rotate-180",
            dark ? "text-white/60" : "text-ink-soft",
          )}
        />
      </button>
      <ul
        ref={listRef}
        id={listId}
        role="listbox"
        aria-labelledby={hideLabel ? undefined : labelId}
        aria-label={hideLabel ? label : undefined}
        tabIndex={-1}
        style={{ maxHeight }}
        className={cn(
          "absolute right-0 left-0 z-50 overflow-y-auto overscroll-contain rounded-xl border border-line bg-paper p-1.5 shadow-pop",
          up ? "bottom-full mb-2 origin-bottom" : "top-full mt-2 origin-top",
          open ? "block animate-[menu-in_160ms_cubic-bezier(0.22,1,0.36,1)_both]" : "hidden",
        )}
      >
        {options.map((o, i) => {
          const isSelected = o.value === value;
          return (
            <li
              key={o.value}
              id={`${id}-opt-${i}`}
              data-index={i}
              role="option"
              aria-selected={isSelected}
              onPointerEnter={() => setActive(i)}
              onPointerDown={(e) => e.preventDefault()}
              onClick={() => choose(i)}
              className={cn(
                "flex cursor-pointer items-center justify-between gap-3 rounded-xl px-3 py-2.5 text-sm text-fg transition-colors",
                i === active && "bg-surface",
                isSelected && "font-medium text-ink",
              )}
            >
              {o.label}
              {isSelected && <Check aria-hidden className="size-4 shrink-0 text-ink" strokeWidth={2.5} />}
            </li>
          );
        })}
      </ul>
    </div>
  );
  if (hideLabel) return <div className={fieldClassName}>{control}</div>;
  return (
    <Field id={id} labelId={labelId} label={label} error={error} hint={hint} optional={optional} tone={tone} className={fieldClassName}>
      {control}
    </Field>
  );
}

export function Checkbox({
  label,
  error,
  className,
  ...props
}: { label: ReactNode; error?: string } & Omit<InputHTMLAttributes<HTMLInputElement>, "type">) {
  const id = useId();
  return (
    <div className={cn("flex flex-col gap-1.5", className)}>
      <label htmlFor={id} className="flex cursor-pointer items-start gap-3 text-sm leading-relaxed text-ink-soft">
        <input
          id={id}
          type="checkbox"
          aria-invalid={error ? true : undefined}
          aria-describedby={error ? `${id}-error` : undefined}
          className="mt-0.5 size-[18px] shrink-0 cursor-pointer rounded accent-ink"
          {...props}
        />
        <span>{label}</span>
      </label>
      {error && (
        <p id={`${id}-error`} className="flex items-start gap-1.5 text-sm font-medium text-danger">
          <CircleAlert aria-hidden className="mt-px size-3.5 shrink-0" />
          {error}
        </p>
      )}
    </div>
  );
}

export function FileInput({
  label,
  error,
  hint,
  accept,
  name,
}: {
  label: string;
  error?: string;
  hint?: string;
  accept: string;
  name: string;
}) {
  const id = useId();
  const [fileName, setFileName] = useState<string | null>(null);
  return (
    <Field id={id} label={label} error={error} hint={hint}>
      <div className="relative">
        <input
          id={id}
          name={name}
          type="file"
          accept={accept}
          aria-invalid={error ? true : undefined}
          aria-describedby={describedBy(id, error, hint)}
          onChange={(e) => setFileName(e.currentTarget.files?.[0]?.name ?? null)}
          className="peer absolute inset-0 z-10 cursor-pointer opacity-0"
        />
        <div
          className={cn(
            "flex items-center gap-3 rounded-xl border border-dashed px-4 py-4 transition-[border-color,box-shadow,background-color] peer-hover:border-ink peer-focus-visible:border-ink peer-focus-visible:ring-4 peer-focus-visible:ring-ink/10",
            error ? "border-danger" : "border-line-strong",
            fileName ? "bg-tint" : "bg-paper",
          )}
        >
          <span className="grid size-10 shrink-0 place-items-center rounded-full bg-surface text-fg">
            {fileName ? <FileCheck2 aria-hidden className="size-5" /> : <FileUp aria-hidden className="size-5" />}
          </span>
          <span className="min-w-0 text-sm">
            <span className="block truncate font-medium text-fg">{fileName ?? "Choose a file or drop it here"}</span>
            <span className="block text-mute">{fileName ? "Click to replace" : "PDF or DOCX, up to 5 MB"}</span>
          </span>
        </div>
      </div>
    </Field>
  );
}

/** Hidden from people and assistive tech; bots tend to fill it in. */
export function Honeypot() {
  return (
    // No visible or readable text at all: inert and aria-hidden remove it from
    // the accessibility tree and tab order, and there is no label to read out.
    <div aria-hidden="true" inert className="absolute -left-[9999px] h-px w-px overflow-hidden">
      <input
        type="text"
        name={HONEYPOT_FIELD}
        aria-hidden="true"
        tabIndex={-1}
        autoComplete="off"
        data-1p-ignore
        data-lpignore="true"
        defaultValue=""
      />
    </div>
  );
}
