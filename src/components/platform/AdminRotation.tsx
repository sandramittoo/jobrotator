"use client";

import { Hand, Plus, Tags } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Input, Select } from "@/components/ui/fields";
import { Skeleton } from "@/components/ui/Skeleton";
import { CATEGORIES, type Category } from "@/data/jobs";
import { ApiFailure } from "@/lib/apiClient";
import { shortDate } from "@/lib/platform/format";
import { DEFAULT_NICHES, nichesFor } from "@/lib/platform/niches";
import { addNiche, useAdminPasses, useNiches } from "@/lib/platform/remote";
import { platform } from "@/lib/platform/store";
import {
  GROUP_LABELS,
  type Group,
  type PlatformState,
} from "@/lib/platform/types";
import { Chip, EmptyPanel, Panel, PanelTitle } from "./ui";

/** One company passing on one person, as the admin table shows it. */
export type PassRow = {
  id: string;
  at: string;
  title: string;
  employer: string;
  memberName: string;
  groups: Group[];
  reason: string;
};

type FieldList = { field: Category; niches: string[] };

/** The groups a company must not quietly skip: shown loudly. Others stay quiet. */
const WATCHED: Group[] = ["fair-chance", "senior", "volunteer"];

const SHORT_GROUP: Record<Group, string> = {
  "fair-chance": "Fair chance",
  senior: "Senior",
  volunteer: "Volunteer",
  student: "Student",
};

/* ---------- the panels, whichever store feeds them ---------- */

function RotationView({
  passes,
  fields,
  onAdd,
}: {
  passes: { rows: PassRow[] } | { loading: true } | { error: string };
  fields: FieldList[] | null;
  /** Adds a niche; resolves to an error message, or null when it was added. */
  onAdd: (field: Category, name: string) => Promise<string | null>;
}) {
  return (
    <div className="flex flex-col gap-6">
      <PassesPanel passes={passes} />
      <NichesPanel fields={fields} onAdd={onAdd} />
    </div>
  );
}

function PassesPanel({
  passes,
}: {
  passes: { rows: PassRow[] } | { loading: true } | { error: string };
}) {
  return (
    <Panel className="overflow-hidden">
      <PanelTitle>Passes</PanelTitle>
      <p className="-mt-2 mb-6 max-w-2xl text-ink-soft">
        A company must give a reason each time it passes on the next person in a
        line, or does not accept someone into a rotation group. Every one is
        listed here, newest first: watch for patterns, such as a company that
        keeps skipping fair-chance, senior or volunteer candidates. Members never see these reasons.
      </p>
      {"loading" in passes ? (
        <Skeleton className="h-32" />
      ) : "error" in passes ? (
        <FormMessage status="error" message={passes.error} />
      ) : passes.rows.length === 0 ? (
        <EmptyPanel icon={Hand} title="No passes yet">
          When a company passes on someone, the reason it gave shows up here.
        </EmptyPanel>
      ) : (
        <div className="-mx-5 overflow-x-auto sm:-mx-7">
          <table className="w-full min-w-[52rem] text-left text-sm">
            <thead className="border-y border-line text-xs text-mute">
              <tr>
                {["Date", "Company and role", "Passed over", "Reason"].map(
                  (h) => (
                    <th
                      key={h}
                      scope="col"
                      className="px-5 py-3 font-medium sm:first:pl-7 sm:last:pr-7"
                    >
                      {h}
                    </th>
                  ),
                )}
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {passes.rows.map((p) => {
                const watched = p.groups.filter((g) => WATCHED.includes(g));
                const others = p.groups.filter((g) => !WATCHED.includes(g));
                return (
                  <tr key={p.id} className="align-top">
                    <td className="px-5 py-3.5 whitespace-nowrap text-ink-soft tabular-nums sm:pl-7">
                      {shortDate(p.at, true)}
                    </td>
                    <td className="px-5 py-3.5 text-ink-soft">
                      <span className="font-medium text-fg">{p.employer}</span>
                      <span className="block text-xs text-mute">{p.title}</span>
                    </td>
                    <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                      {p.memberName}
                      {p.groups.length > 0 && (
                        <span className="mt-1.5 flex flex-wrap gap-1.5 font-normal">
                          {watched.map((g) => (
                            <Chip
                              key={g}
                              tone="danger"
                              className="font-semibold"
                            >
                              <span title={GROUP_LABELS[g]}>
                                {SHORT_GROUP[g]}
                              </span>
                            </Chip>
                          ))}
                          {others.map((g) => (
                            <Chip key={g} tone="outline">
                              <span title={GROUP_LABELS[g]}>
                                {SHORT_GROUP[g]}
                              </span>
                            </Chip>
                          ))}
                        </span>
                      )}
                    </th>
                    <td className="max-w-md px-5 py-3.5 text-ink-soft sm:pr-7">
                      {p.reason}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  );
}

function NichesPanel({
  fields,
  onAdd,
}: {
  fields: FieldList[] | null;
  onAdd: (field: Category, name: string) => Promise<string | null>;
}) {
  const [field, setField] = useState<Category>(CATEGORIES[0]);
  const [name, setName] = useState("");
  const [state, setState] = useState<{
    status: "idle" | "loading" | "success" | "error";
    message: string;
    field?: string;
  }>({
    status: "idle",
    message: "",
  });

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    const clean = name.trim();
    if (clean.length < 3 || clean.length > 60) {
      setState({
        status: "error",
        message: "",
        field: "Name the niche in 3 to 60 characters.",
      });
      return;
    }
    setState({ status: "loading", message: "" });
    const failure = await onAdd(field, clean);
    if (failure) setState({ status: "error", message: failure });
    else {
      setState({
        status: "success",
        message: `${clean} is now a niche in ${field}. Members and companies can pick it.`,
      });
      setName("");
    }
  }

  return (
    <Panel>
      <PanelTitle>Niches</PanelTitle>
      <p className="-mt-2 mb-6 max-w-2xl text-ink-soft">
        Each field has a fixed list of niches, so a role for a pastry chef only
        reaches people who do pastry. Add a niche when a field needs one the
        list does not have. Niches you add come after the fixed ones.
      </p>

      <form
        onSubmit={submit}
        className="mb-7 flex max-w-2xl flex-col gap-4"
        noValidate
      >
        <div className="grid gap-4 sm:grid-cols-[14rem_minmax(0,1fr)]">
          <Select
            label="Field"
            value={field}
            onChange={(e) => setField(e.target.value as Category)}
            options={CATEGORIES.map((c) => ({ value: c, label: c }))}
          />
          <Input
            label="New niche"
            value={name}
            maxLength={60}
            onChange={(e) => setName(e.target.value)}
            error={state.field}
            placeholder="For example, Sushi"
          />
        </div>
        <div>
          <Button
            type="submit"
            disabled={state.status === "loading" || !name.trim()}
          >
            <Plus aria-hidden className="size-4" />
            {state.status === "loading" ? "Adding..." : "Add niche"}
          </Button>
        </div>
        <FormMessage
          status={
            state.status === "loading" || state.status === "idle"
              ? "idle"
              : state.status
          }
          message={state.message}
        />
      </form>

      {!fields ? (
        <Skeleton className="h-40" />
      ) : (
        <ul className="grid gap-x-8 gap-y-5 sm:grid-cols-2">
          {fields.map((f) => {
            const fixed = new Set(DEFAULT_NICHES[f.field]);
            return (
              <li key={f.field}>
                <p className="flex items-center gap-2 font-medium text-fg">
                  <Tags aria-hidden className="size-4 text-mute" />
                  {f.field}
                </p>
                <p className="mt-2 flex flex-wrap gap-1.5">
                  {f.niches.map((n) => (
                    <Chip key={n} tone={fixed.has(n) ? "neutral" : "accent"}>
                      {n}
                      {!fixed.has(n) && (
                        <span className="sr-only"> (added)</span>
                      )}
                    </Chip>
                  ))}
                </p>
              </li>
            );
          })}
        </ul>
      )}
      {fields?.some(
        (f) => f.niches.length > DEFAULT_NICHES[f.field].length,
      ) && (
        <p className="mt-5 text-sm text-mute">
          Highlighted niches were added by an admin.
        </p>
      )}
    </Panel>
  );
}

function errorText(e: unknown) {
  if (e instanceof ApiFailure && e.errors?.name) return e.errors.name;
  return e instanceof Error && e.message
    ? e.message
    : "Something went wrong. Please try again.";
}

/* ---------- on the API ---------- */

export function RemoteRotationPanel() {
  const passes = useAdminPasses();
  const niches = useNiches(true);

  const fields: FieldList[] | null = niches.data
    ? CATEGORIES.map((c) => ({
        field: c,
        niches: niches.data!.find((f) => f.field === c)?.niches ?? nichesFor(c),
      }))
    : niches.error
      ? CATEGORIES.map((c) => ({ field: c, niches: nichesFor(c) }))
      : null;

  return (
    <RotationView
      passes={
        passes.data
          ? {
              rows: passes.data.map((p) => ({
                ...p,
                groups: p.groups as Group[],
              })),
            }
          : passes.error
            ? { error: errorText(passes.error) }
            : { loading: true }
      }
      fields={fields}
      onAdd={async (field, name) => {
        try {
          await addNiche(field, name);
          return null;
        } catch (e) {
          return errorText(e);
        }
      }}
    />
  );
}

/* ---------- in the demo ---------- */

export function DemoRotationPanel({ state }: { state: PlatformState }) {
  const titles = new Map(state.openings.map((o) => [o.id, o.title]));
  const employers = new Map(state.employers.map((e) => [e.id, e.name]));
  const members = new Map(state.members.map((m) => [m.id, m]));
  const rows: PassRow[] = [...(state.passes ?? [])]
    .sort((a, b) => b.at.localeCompare(a.at))
    .map((p) => ({
      id: p.id,
      at: p.at,
      title: titles.get(p.openingId) ?? "Removed role",
      employer: employers.get(p.employerId) ?? "Company",
      memberName: members.get(p.memberId)?.name ?? "Former member",
      groups: members.get(p.memberId)?.groups ?? [],
      reason: p.reason,
    }));

  return (
    <RotationView
      passes={{ rows }}
      fields={CATEGORIES.map((c) => ({
        field: c,
        niches: nichesFor(c, state.niches),
      }))}
      onAdd={async (field, name) =>
        platform.addNiche(field, name)
          ? null
          : "That field already has this niche."
      }
    />
  );
}
