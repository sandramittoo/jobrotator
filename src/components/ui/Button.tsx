import { LoaderCircle } from "lucide-react";
import Link from "next/link";
import type { ButtonHTMLAttributes, ComponentProps, ReactNode } from "react";
import { cn } from "@/lib/format";

type Variant = "primary" | "outline" | "ghost" | "light" | "outline-light";
type Size = "sm" | "md" | "lg";

const base =
  "inline-flex shrink-0 items-center justify-center gap-2 rounded-xl font-medium whitespace-nowrap select-none transition-[background-color,color,border-color,transform,box-shadow] duration-200 ease-out active:scale-[0.97] disabled:pointer-events-none disabled:opacity-60";

const sizes: Record<Size, string> = {
  sm: "h-9 px-4 text-sm",
  md: "h-11 px-5 text-base",
  lg: "h-12 px-6 text-base",
};

const variants: Record<Variant, string> = {
  primary: "bg-ink text-paper hover:bg-ink-3",
  outline: "border border-line-strong bg-paper text-ink hover:border-ink",
  ghost: "text-ink hover:bg-ink/5",
  light: "bg-paper text-ink hover:bg-white",
  "outline-light": "border border-white/25 text-paper hover:border-white/70 hover:bg-white/5",
};

type Common = { variant?: Variant; size?: Size; className?: string; children: ReactNode };
type LinkButtonProps = Common & Omit<ComponentProps<typeof Link>, "className" | "children">;
type NativeButtonProps = Common & {
  href?: undefined;
  /** Its work is under way: it spins in place of its icon and cannot be pressed again. */
  busy?: boolean;
} & ButtonHTMLAttributes<HTMLButtonElement>;

export function buttonClass(variant: Variant = "primary", size: Size = "md", className?: string) {
  return cn(base, sizes[size], variants[variant], className);
}

export function Button(props: LinkButtonProps | NativeButtonProps) {
  if (props.href !== undefined) {
    const { variant, size, className, children, ...rest } = props as LinkButtonProps;
    return (
      <Link className={buttonClass(variant, size, className)} {...rest}>
        {children}
      </Link>
    );
  }
  const { variant, size, className, children, busy, disabled, type = "button", ...rest } = props as NativeButtonProps;
  return (
    <button
      type={type}
      className={buttonClass(variant, size, cn(busy && "[&>svg:not(:first-child)]:hidden", className))}
      disabled={busy || disabled}
      aria-busy={busy || undefined}
      {...rest}
    >
      {busy && <LoaderCircle aria-hidden className="size-4 animate-spin" />}
      {children}
    </button>
  );
}
