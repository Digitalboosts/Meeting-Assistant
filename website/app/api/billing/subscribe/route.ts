import { z } from "zod";
import { db } from "@/lib/db";
import { requireUser } from "@/lib/auth";
import { ensureScaffold } from "@/lib/account";
import { razorpayConfigured, createSubscription } from "@/lib/razorpay";
import { razorpayPlanId } from "@/lib/plans";
import { handle, json, fail } from "@/lib/http";

const Body = z.object({ tier: z.enum(["MONTHLY", "YEARLY"]) });

// Creates a Razorpay subscription and returns what Razorpay Checkout needs on the client.
export const POST = handle(async (req: Request) => {
  const user = await requireUser();
  if (!razorpayConfigured()) return fail("Billing is not configured yet. Add Razorpay keys.", 503);

  const parsed = Body.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Choose a plan (MONTHLY or YEARLY).");

  const planId = razorpayPlanId(parsed.data.tier);
  if (!planId) return fail(`No Razorpay plan id configured for ${parsed.data.tier}.`, 503);

  await ensureScaffold(user.id);
  const sub = await createSubscription(planId, { userId: user.id, tier: parsed.data.tier });

  // Remember the pending subscription; the webhook flips it to ACTIVE once paid.
  await db.subscription.update({
    where: { userId: user.id },
    data: { razorpaySubscriptionId: (sub as any).id, tier: parsed.data.tier },
  });

  return json({
    keyId: process.env.RAZORPAY_KEY_ID,
    subscriptionId: (sub as any).id,
    shortUrl: (sub as any).short_url ?? null,
  });
});
