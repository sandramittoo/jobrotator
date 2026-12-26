"use client";

import { Check, Inbox, Mail, Undo2 } from "lucide-react";
import { useState } from "react";
import { Button, buttonClass } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { shortDate, timeAgo } from "@/lib/platform/format";
import { useSave } from "@/lib/useSave";
import { Chip, EmptyPanel, Panel, PanelTitle } from "./ui";

/** Something sent through one of the site's forms. What it holds depends on the form. */
export type SiteMessage = {
  id: string;
  kind: string;
  payload: Record<string, unknown> | null;
  createdAt: string;
  handledAt: string | null;
};

const KINDS: Record<string, string> = {
  contact: "Message",
  talent: "Company looking for people",
  sponsor: "Partnership",
  startup: "Business startup help",
};

const LABELS: Record<string, string> = {
  role: "Role needed",
  headcount: "People needed",
  interest: "Interested in",
  budget: "Budget",
  business: "Business",
  stage: "Stage",
  need: "Needs help with",
};

/** Shown in the heading or as the message itself, so not listed again as details. */
const APART = new Set(["name", "contactName", "company", "email", "message"]);

const text = (value: unknown) => (typeof value === "string" ? value.trim() : typeof value === "number" ? String(value) : "");

/** Whether it needs somebody: a sign-up to the email list does not. */
export const needsAnswer = (m: SiteMessage) => m.kind !== "subscribe" && !m.handledAt;

/** Everything people send through the site's forms, so nothing waits on an email arriving. */
export function AdminMessages({ messages, onHandled }: { messages: SiteMessage[]; onHandled: (id: string, handled: boolean) => Promise<unknown> }) {
  const [show, setShow] = useState<"waiting" | "done">("waiting");
  const letters = messages.filter((m) => m.kind !== "subscribe");
  const waiting = letters.filter(needsAnswer);
  const list = show === "waiting" ? waiting : letters.filter((m) => m.handledAt);
  const signUps = [...new Map(messages.filter((m) => m.kind === "subscribe").map((m) => [text(m.payload?.email).toLowerCase(), m])).values()];

  return (
    <div className="flex flex-col gap-6">
      <div role="group" aria-label="Which messages" className="flex flex-wrap gap-2">
        {(
          [
            ["waiting", `To answer (${waiting.length})`],
            ["done", `Done (${letters.length - waiting.length})`],
          ] as const
        ).map(([id, label]) => (
          <Button key={id} size="sm" variant={show === id ? "primary" : "outline"} aria-pressed={show === id} onClick={() => setShow(id)}>
            {label}
          </Button>
        ))}
      </div>
      {list.length === 0 ? (
        <EmptyPanel icon={Inbox} title={show === "waiting" ? "Nothing waiting for an answer" : "Nothing marked as done yet"}>
          {show === "waiting" && "What people send from the contact, hiring, partnership and business startup forms shows up here."}
        </EmptyPanel>
      ) : (
        <ul className="flex flex-col gap-3">
          {list.map((m) => (
            <Message key={m.id} message={m} onHandled={onHandled} />
          ))}
        </ul>
      )}
      {signUps.length > 0 && (
        <Panel>
          <PanelTitle>Email list</PanelTitle>
          <p className="mb-4 text-sm text-ink-soft">
            {signUps.length} {signUps.length === 1 ? "person has" : "people have"} left an email address to hear from Job Rotator. The site does not write to them by itself.
          </p>
          <ul className="flex flex-col divide-y divide-line text-sm">
            {signUps.map((m) => (
              <li key={m.id} className="flex flex-wrap justify-between gap-x-4 gap-y-1 py-2.5">
                <span className="min-w-0 break-words text-fg">{text(m.payload?.email)}</span>
                <span className="text-mute">{shortDate(m.createdAt.slice(0, 10), true)}</span>
              </li>
            ))}
          </ul>
        </Panel>
      )}
    </div>
  );
}

function Message({ message: m, onHandled }: { message: SiteMessage; onHandled: (id: string, handled: boolean) => Promise<unknown> }) {
  const { save, busy, error } = useSave();
  const p = m.payload ?? {};
  const person = text(p.name) || text(p.contactName);
  const company = text(p.company);
  const email = text(p.email);
  const details = Object.entries(p).filter(([key, value]) => !APART.has(key) && text(value));

  return (
    <li className="rounded-[1rem] border border-line bg-paper p-5 sm:p-6">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="font-medium text-fg">{[person, company].filter(Boolean).join(", ") || email || "No name given"}</p>
          <p className="text-sm text-mute">
            {timeAgo(m.createdAt)}
            {email && ` · ${email}`}
          </p>
        </div>
        <Chip tone={m.handledAt ? "success" : "accent"}>{KINDS[m.kind] ?? m.kind}</Chip>
      </div>
      {details.length > 0 && (
        <dl className="mt-4 grid gap-x-6 gap-y-2 text-sm sm:grid-cols-2">
          {details.map(([key, value]) => (
            <div key={key} className="flex flex-wrap gap-x-2">
              <dt className="text-mute">{LABELS[key] ?? key}</dt>
              <dd className="min-w-0 break-words text-fg">{text(value)}</dd>
            </div>
          ))}
        </dl>
      )}
      {text(p.message) && <p className="mt-4 leading-relaxed break-words whitespace-pre-line text-ink-soft">{text(p.message)}</p>}
      <div className="mt-5 flex flex-wrap gap-2">
        {email && (
          <a href={`mailto:${email}`} className={buttonClass(m.handledAt ? "outline" : "primary", "sm")}>
            <Mail aria-hidden className="size-3.5" />
            Reply by email
          </a>
        )}
        <Button size="sm" variant="outline" busy={busy} onClick={() => void save(() => onHandled(m.id, !m.handledAt), { done: m.handledAt ? "Back in the list to answer." : "Marked as done." })}>
          {m.handledAt ? <Undo2 aria-hidden className="size-3.5" /> : <Check aria-hidden className="size-3.5" />}
          {m.handledAt ? "Not done after all" : "Mark as done"}
        </Button>
      </div>
      {error && (
        <div className="mt-3">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </li>
  );
}
