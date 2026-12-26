"use client";

import { ArrowUpRight, LoaderCircle, Mail, Megaphone, Send } from "lucide-react";
import Link from "next/link";
import { Letter } from "@/components/illustrations/Spots";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Container, Eyebrow, SectionHeading } from "@/components/ui/SectionHeading";
import { Honeypot, Input, Textarea } from "@/components/ui/fields";
import { contactSchema, subscribeSchema } from "@/lib/schemas";
import { useFormSubmit } from "@/lib/useFormSubmit";

export function Contact() {
  return (
    <section id="contact" aria-labelledby="contact-title" className="scroll-mt-24 pb-16 sm:pb-24">
      <Container>
        <div className="flex items-end justify-between gap-8">
          <SectionHeading
            id="contact-title"
            eyebrow="Contact"
            index="06"
            title="Let's talk."
            intro="Questions about a role, a partnership or our services? Send us a note and the right person will get back to you."
          />
          <Letter className="hidden w-52 shrink-0 lg:block" />
        </div>
        <div className="mt-12 grid gap-4 lg:grid-cols-[1.25fr_1fr]">
          <div className="card p-6 sm:p-10">
            <ContactForm />
          </div>
          <div className="on-ink relative flex flex-col justify-between gap-10 overflow-hidden rounded-[1.125rem] bg-ink p-6 text-paper sm:p-10">
            <div className="relative">
              <Eyebrow tone="dark">Stay in touch</Eyebrow>
              <h3 className="mt-5 font-display text-[clamp(1.75rem,3vw,2.4rem)] leading-[1.05] font-bold tracking-[-0.03em] text-balance">
                Hear from Job Rotator.
              </h3>
              <p className="mt-4 max-w-sm leading-relaxed text-white/72">
                Leave your email and we will write when we have news about work and hiring. To be offered
                work as it comes up,{" "}
                <Link href="/join" className="underline underline-offset-4 hover:text-paper">
                  create a profile
                </Link>
                .
              </p>
            </div>
            <SubscribeForm />
          </div>
        </div>
        <div className="mt-4 flex flex-col gap-4 rounded-[1.125rem] border border-line bg-paper p-6 shadow-soft sm:flex-row sm:items-center sm:justify-between sm:p-7">
          <div className="flex items-start gap-4">
            <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-ink text-paper">
              <Megaphone aria-hidden className="size-5" />
            </span>
            <div>
              <h3 className="font-display text-xl font-bold tracking-[-0.03em]">Want to sponsor or advertise?</h3>
              <p className="mt-1 max-w-xl text-ink-soft">
                Put your brand in front of people looking for work and the teams hiring them, and bring your
                own staff into the rotation.
              </p>
            </div>
          </div>
          <Button href="/sponsors" variant="outline" className="self-start sm:self-auto">
            Sponsor or advertise
            <ArrowUpRight aria-hidden className="size-4" />
          </Button>
        </div>
      </Container>
    </section>
  );
}

function ContactForm() {
  const { onSubmit, onChange, errors, status, message } = useFormSubmit({
    schema: contactSchema,
    endpoint: "/v1/forms/contact",
  });
  const busy = status === "submitting";
  return (
    <form noValidate onSubmit={onSubmit} onChange={onChange} aria-label="Contact us" className="relative grid gap-5 sm:grid-cols-2">
      <Honeypot />
      <Input label="Name" name="name" autoComplete="name" error={errors.name} />
      <Input label="Email" name="email" type="email" autoComplete="email" error={errors.email} />
      <Textarea
        label="Message"
        name="message"
        rows={5}
        placeholder="How can we help?"
        error={errors.message}
        fieldClassName="sm:col-span-2"
      />
      <div className="flex flex-col gap-4 sm:col-span-2">
        <FormMessage status={status} message={message} />
        <Button type="submit" size="lg" disabled={busy} aria-busy={busy} className="w-full sm:w-auto sm:self-start">
          {busy ? (
            <>
              <LoaderCircle aria-hidden className="size-4 animate-spin" />
              Sending
            </>
          ) : (
            <>
              Send message
              <Send aria-hidden className="size-4" />
            </>
          )}
        </Button>
      </div>
    </form>
  );
}

function SubscribeForm() {
  const { onSubmit, onChange, errors, status, message } = useFormSubmit({
    schema: subscribeSchema,
    endpoint: "/v1/forms/subscribe",
  });
  const busy = status === "submitting";
  return (
    <form noValidate onSubmit={onSubmit} onChange={onChange} aria-label="Join the email list" className="relative flex flex-col gap-4">
      <Honeypot />
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start">
        <Input
          label="Email address"
          name="email"
          type="email"
          autoComplete="email"
          placeholder="you@example.com"
          tone="dark"
          error={errors.email}
          fieldClassName="flex-1"
        />
        <Button
          type="submit"
          variant="light"
          size="lg"
          disabled={busy}
          aria-busy={busy}
          className="sm:mt-[1.85rem]"
        >
          {busy ? (
            <LoaderCircle aria-hidden className="size-4 animate-spin" />
          ) : (
            <Mail aria-hidden className="size-4" />
          )}
          Subscribe
        </Button>
      </div>
      <FormMessage status={status} message={message} tone="dark" />
      <Link
        href="/jobs"
        className="inline-flex items-center gap-1.5 self-start text-sm font-semibold text-white/80 underline-offset-4 hover:text-white hover:underline"
      >
        Or browse open roles now
        <ArrowUpRight aria-hidden className="size-3.5" />
      </Link>
    </form>
  );
}
