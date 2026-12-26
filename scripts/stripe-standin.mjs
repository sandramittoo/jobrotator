/**
 * A stand-in for Stripe on your own machine, for trying payments with no
 * Stripe account and no internet. It answers the few calls the API makes,
 * shows a plain payment page, and sends the same signed webhooks. Nothing is
 * saved and no card is asked for.
 *
 *   node scripts/stripe-standin.mjs
 *
 * and run the API (Development only; it ignores STRIPE_API_BASE elsewhere) with
 *
 *   STRIPE_API_BASE=http://localhost:8098
 *   STRIPE_SECRET_KEY=sk_test_standin
 *   STRIPE_WEBHOOK_SECRET=whsec_standin
 *
 * PORT and WEBHOOK_URL change where it listens and where webhooks go.
 */
import { createHmac, randomBytes } from "node:crypto";
import { createServer } from "node:http";

const PORT = Number(process.env.PORT ?? 8098);
const WEBHOOK_URL = process.env.WEBHOOK_URL ?? "http://localhost:8080/v1/webhooks/stripe";
const SECRET = process.env.STRIPE_WEBHOOK_SECRET ?? "whsec_standin";

const sessions = new Map();
const subscriptions = new Map();
const id = (prefix) => `${prefix}_${randomBytes(10).toString("hex")}`;
const seconds = () => Math.floor(Date.now() / 1000);
const MONTH = 30 * 24 * 60 * 60;

/** Stripe's form encoding: a[b][0]=c becomes { a: { b: { 0: "c" } } }. */
function parse(body) {
  const out = {};
  for (const [key, value] of new URLSearchParams(body)) {
    const path = key.replaceAll("]", "").split("[");
    let at = out;
    for (const part of path.slice(0, -1)) at = at[part] ??= {};
    at[path.at(-1)] = value;
  }
  return out;
}

async function webhook(type, object) {
  const payload = JSON.stringify({ id: id("evt"), object: "event", type, created: seconds(), livemode: false, data: { object } });
  const t = seconds();
  const v1 = createHmac("sha256", SECRET).update(`${t}.${payload}`).digest("hex");
  try {
    const res = await fetch(WEBHOOK_URL, { method: "POST", headers: { "Content-Type": "application/json", "Stripe-Signature": `t=${t},v1=${v1}` }, body: payload });
    console.log(`webhook ${type} -> ${res.status}`);
  } catch (e) {
    console.log(`webhook ${type} -> not delivered (${e.message})`);
  }
}

function createSession(form) {
  const item = form.line_items[0];
  const session = {
    id: id("cs_test"),
    object: "checkout.session",
    mode: form.mode,
    payment_status: "unpaid",
    status: "open",
    amount_total: Number(item.price_data.unit_amount) * Number(item.quantity ?? 1),
    currency: item.price_data.currency,
    metadata: form.metadata ?? {},
    customer_email: form.customer_email ?? null,
    success_url: form.success_url,
    cancel_url: form.cancel_url,
    subscription: null,
  };
  session.url = `http://localhost:${PORT}/pay/${session.id}`;
  sessions.set(session.id, { session, name: item.price_data.product_data.name, metadata: form.subscription_data?.metadata });
  return session;
}

async function pay(entry, email) {
  const { session, metadata } = entry;
  if (session.payment_status === "paid") return;
  Object.assign(session, { payment_status: "paid", status: "complete", customer_details: { email: session.customer_email ?? email, name: null } });
  if (session.mode === "subscription") {
    const sub = {
      id: id("sub"),
      object: "subscription",
      status: "active",
      customer: id("cus"),
      cancel_at_period_end: false,
      cancel_at: null,
      metadata,
      items: { object: "list", data: [{ id: id("si"), object: "subscription_item", current_period_end: seconds() + MONTH }] },
    };
    subscriptions.set(sub.id, sub);
    session.subscription = sub.id;
    await webhook("customer.subscription.created", sub);
  }
  await webhook("checkout.session.completed", session);
}

const escape = (s) => String(s).replace(/[&<>"]/g, (c) => `&#${c.charCodeAt(0)};`);
const page = ({ session, name }) => `<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Payment stand-in</title>
<body style="font:16px/1.5 system-ui;max-width:26rem;margin:4rem auto;padding:0 1rem">
<p style="color:#8a5a00">Stand-in for Stripe. No card, no money.</p>
<h1 style="font-size:1.3rem;margin:0">${escape(name)}</h1>
<p style="font-size:2rem;margin:.5rem 0">$${(session.amount_total / 100).toFixed(2)} ${escape(session.currency.toUpperCase())}${session.mode === "subscription" ? " a month" : ""}</p>
<form method="post">${session.customer_email ? `<p>${escape(session.customer_email)}</p>` : '<p><label>Email <input name="email" type="email" required value="buyer@example.com"></label></p>'}
<button style="font:inherit;padding:.6rem 1.2rem">Pay</button> <a href="${escape(session.cancel_url)}">Go back</a></form>`;

createServer(async (req, res) => {
  const url = new URL(req.url, `http://localhost:${PORT}`);
  let body = "";
  for await (const chunk of req) body += chunk;
  const form = parse(body);
  const send = (status, value) => res.writeHead(status, { "Content-Type": "application/json" }).end(JSON.stringify(value));
  const missing = () => send(404, { error: { type: "invalid_request_error", code: "resource_missing", message: "No such object" } });
  const [, root, ...rest] = url.pathname.split("/");

  if (root === "pay") {
    const entry = sessions.get(rest[0]);
    if (!entry) return missing();
    if (req.method !== "POST") return res.writeHead(200, { "Content-Type": "text/html" }).end(page(entry));
    await pay(entry, form.email);
    return res.writeHead(303, { Location: entry.session.success_url.replace("{CHECKOUT_SESSION_ID}", entry.session.id) }).end();
  }

  console.log(req.method, url.pathname);
  const path = rest.join("/");
  if (req.method === "POST" && path === "checkout/sessions") {
    // Stripe refuses this one since it moved to allowed_payment_method_types, so the stand-in does too.
    if (form.payment_method_types) return send(400, { error: { type: "invalid_request_error", message: "The `payment_method_types` parameter is no longer supported when creating a Checkout Session." } });
    return send(200, createSession(form));
  }
  if (req.method === "POST" && path === "products") return send(200, { id: id("prod"), object: "product", name: form.name });
  if (rest[0] === "checkout") {
    const session = sessions.get(rest[2])?.session;
    return session ? send(200, { ...session, subscription: subscriptions.get(session.subscription) ?? null }) : missing();
  }
  if (rest[0] === "subscriptions") {
    const sub = subscriptions.get(rest[1]);
    if (!sub) return missing();
    if (req.method === "POST") {
      if (form.cancel_at_period_end) sub.cancel_at_period_end = form.cancel_at_period_end.toLowerCase() === "true";
      Object.assign(sub.metadata, form.metadata);
      await webhook("customer.subscription.updated", sub);
    }
    if (req.method === "DELETE") {
      sub.status = "canceled";
      await webhook("customer.subscription.deleted", sub);
    }
    return send(200, sub);
  }
  return missing();
}).listen(PORT, "127.0.0.1", () => console.log(`Stripe stand-in on http://localhost:${PORT}, webhooks to ${WEBHOOK_URL}`));
