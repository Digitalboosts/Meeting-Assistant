import { db } from "@/lib/db";
import { requireUser } from "@/lib/auth";
import { razorpayConfigured, cancelSubscription } from "@/lib/razorpay";
import { handle, json, fail } from "@/lib/http";

// Cancel at the end of the current period. Access continues until then; the
// webhook flips status to CANCELLED when Razorpay confirms.
export const POST = handle(async () => {
  const user = await requireUser();
  const sub = await db.subscription.findUnique({ where: { userId: user.id } });
  if (!sub?.razorpaySubscriptionId) return fail("No active paid subscription to cancel.", 400);
  if (!razorpayConfigured()) return fail("Billing is not configured.", 503);

  try {
    await cancelSubscription(sub.razorpaySubscriptionId, true);
  } catch {
    return fail("Could not cancel with Razorpay. Try again shortly.", 502);
  }
  await db.subscription.update({ where: { userId: user.id }, data: { cancelAtPeriodEnd: true } });
  return json({ ok: true });
});
