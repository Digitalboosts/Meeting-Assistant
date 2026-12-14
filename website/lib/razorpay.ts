import "server-only";
import { createHmac, timingSafeEqual } from "node:crypto";
import Razorpay from "razorpay";

let client: Razorpay | null = null;

export function razorpay(): Razorpay {
  if (client) return client;
  const key_id = process.env.RAZORPAY_KEY_ID;
  const key_secret = process.env.RAZORPAY_KEY_SECRET;
  if (!key_id || !key_secret) throw new Error("Razorpay keys are not configured.");
  client = new Razorpay({ key_id, key_secret });
  return client;
}

export function razorpayConfigured(): boolean {
  return Boolean(process.env.RAZORPAY_KEY_ID && process.env.RAZORPAY_KEY_SECRET);
}

/** Create a recurring subscription against a Razorpay plan id. */
export async function createSubscription(planId: string, notes: Record<string, string>) {
  // total_count: number of billing cycles. 120 months / 10 years is a long-running default.
  return razorpay().subscriptions.create({
    plan_id: planId,
    customer_notify: 1,
    total_count: 120,
    notes,
  } as any);
}

/** Cancel a subscription. By default at the end of the current billing cycle. */
export async function cancelSubscription(subscriptionId: string, atCycleEnd = true) {
  return razorpay().subscriptions.cancel(subscriptionId, atCycleEnd);
}

/** Verify a Razorpay webhook body against the X-Razorpay-Signature header. */
export function verifyWebhookSignature(rawBody: string, signature: string | null): boolean {
  const secret = process.env.RAZORPAY_WEBHOOK_SECRET;
  if (!secret || !signature) return false;
  const expected = createHmac("sha256", secret).update(rawBody).digest("hex");
  const a = Buffer.from(expected);
  const b = Buffer.from(signature);
  return a.length === b.length && timingSafeEqual(a, b);
}
