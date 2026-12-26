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
 *   STRIPE_PAYOUTS=true                    (to try paying members)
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
const accounts = new Map();
const transfers = new Map();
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

/** What a paid session looks like once it is asked for with its charge: the whole amount settled in the same currency. */
const paymentIntent = (session) =>
  session.mode === "payment" && session.payment_status === "paid"
    ? {
        id: `pi_${session.id}`,
        object: "payment_intent",
        latest_charge: {
          id: `ch_${session.id}`,
          object: "charge",
          amount: session.amount_total,
          amount_refunded: 0,
          disputed: false,
          balance_transaction: { id: `txn_${session.id}`, object: "balance_transaction", amount: session.amount_total, currency: session.currency },
        },
      }
    : null;

const simplePage = (title, text, button, back) => `<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Stripe stand-in</title><body style="font:16px/1.5 system-ui;max-width:26rem;margin:4rem auto;padding:0 1rem">
<p style="color:#8a5a00">Stand-in for Stripe. Nothing is saved.</p><h1 style="font-size:1.3rem">${title}</h1><p>${text}</p>
<form method="post"><button style="font:inherit;padding:.6rem 1.2rem">${button}</button> <a href="${escape(back)}">Go back</a></form>`;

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

  // The pages a member sees at Stripe: connecting a bank account, looking at a finished one, and changing a card.
  if (root === "connect" || root === "dashboard" || root === "card") {
    const back = url.searchParams.get("return") ?? "/";
    const account = accounts.get(rest[0]);
    if (root === "connect" && !account) return missing();
    if (req.method === "POST") {
      if (root === "connect")
        Object.assign(account, {
          details_submitted: true,
          payouts_enabled: true,
          capabilities: { transfers: "active" },
          external_accounts: { object: "list", data: [{ id: id("ba"), object: "bank_account", bank_name: "STAND-IN BANK", last4: "6789", country: "CA", currency: "cad" }] },
        });
      return res.writeHead(303, { Location: back }).end();
    }
    const [title, text, button] =
      root === "connect" ? ["Connect your bank account", "Stripe would ask who you are and where to pay you.", "Connect a test bank account"]
      : root === "card" ? ["Update your card", "Stripe would ask for the new card here.", "Save a test card"]
      : ["Your payouts", "Stripe would list what you have been paid here.", "Back to Job Rotator"];
    return res.writeHead(200, { "Content-Type": "text/html" }).end(simplePage(title, text, button, back));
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
    return session ? send(200, { ...session, subscription: subscriptions.get(session.subscription) ?? null, payment_intent: paymentIntent(session) }) : missing();
  }
  if (req.method === "POST" && path === "accounts") {
    const account = {
      id: id("acct"),
      object: "account",
      type: form.type,
      country: form.country,
      details_submitted: false,
      payouts_enabled: false,
      capabilities: { transfers: "inactive" },
      external_accounts: { object: "list", data: [] },
      metadata: form.metadata ?? {},
    };
    accounts.set(account.id, account);
    return send(200, account);
  }
  if (rest[0] === "accounts") {
    if (!accounts.has(rest[1])) return missing();
    if (rest[2] === "login_links") return send(200, { object: "login_link", created: seconds(), url: `http://localhost:${PORT}/dashboard/${rest[1]}?return=${encodeURIComponent("http://localhost:3100/account?tab=paid")}` });
    return send(200, accounts.get(rest[1]));
  }
  if (path === "account_links")
    return accounts.has(form.account)
      ? send(200, { object: "account_link", created: seconds(), expires_at: seconds() + 300, url: `http://localhost:${PORT}/connect/${form.account}?return=${encodeURIComponent(form.return_url)}` })
      : missing();
  if (path === "transfers") {
    // As Stripe does: the same key gives the same transfer, and an account that is not ready is refused.
    const key = req.headers["idempotency-key"];
    if (accounts.get(form.destination)?.capabilities.transfers !== "active")
      return send(400, { error: { type: "invalid_request_error", message: "Your destination account needs to have the transfers capability enabled." } });
    if (!transfers.has(key)) transfers.set(key, { id: id("tr"), object: "transfer", amount: Number(form.amount), currency: form.currency, destination: form.destination, metadata: form.metadata ?? {} });
    return send(200, transfers.get(key));
  }
  if (path === "billing_portal/configurations") return send(200, req.method === "POST" ? { id: id("bpc"), object: "billing_portal.configuration", active: true, metadata: form.metadata ?? {} } : { object: "list", data: [], has_more: false });
  if (path === "billing_portal/sessions") return send(200, { id: id("bps"), object: "billing_portal.session", url: `http://localhost:${PORT}/card/${form.customer}?return=${encodeURIComponent(form.return_url)}` });
  if (rest[0] === "customers") return send(200, { id: rest[1], object: "customer" });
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
