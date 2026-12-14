import { db } from "@/lib/db";
import { verifyWebhookSignature } from "@/lib/razorpay";
import { fail } from "@/lib/http";
import { NextResponse } from "next/server";

export const runtime = "nodejs";

// Razorpay subscription lifecycle. Configure this URL + events in the Razorpay dashboard.
export async function POST(req: Request) {
  const raw = await req.text();
  const sig = req.headers.get("x-razorpay-signature");
  if (!verifyWebhookSignature(raw, sig)) return fail("Bad signature.", 401);

  let event: any;
  try {
    event = JSON.parse(raw);
  } catch {
    return fail("Bad payload.", 400);
  }

  const type: string = event?.event ?? "";
  const subEntity = event?.payload?.subscription?.entity;
  const payEntity = event?.payload?.payment?.entity;

  async function findUserId(): Promise<string | null> {
    const notesUser = subEntity?.notes?.userId || payEntity?.notes?.userId;
    if (notesUser) return notesUser;
    const rzpSubId = subEntity?.id;
    if (rzpSubId) {
      const row = await db.subscription.findUnique({ where: { razorpaySubscriptionId: rzpSubId } });
      return row?.userId ?? null;
    }
    return null;
  }

  const periodEnd = subEntity?.current_end ? new Date(subEntity.current_end * 1000) : null;

  try {
    switch (type) {
      case "subscription.activated":
      case "subscription.charged":
      case "subscription.resumed": {
        const userId = await findUserId();
        if (userId)
          await db.subscription.update({
            where: { userId },
            data: {
              status: "ACTIVE",
              razorpaySubscriptionId: subEntity?.id ?? undefined,
              currentPeriodEnd: periodEnd ?? undefined,
              cancelAtPeriodEnd: false,
            },
          });
        break;
      }
      case "subscription.pending":
      case "subscription.halted": {
        const userId = await findUserId();
        if (userId) await db.subscription.update({ where: { userId }, data: { status: "PAST_DUE" } });
        break;
      }
      case "subscription.cancelled":
      case "subscription.completed": {
        const userId = await findUserId();
        if (userId)
          await db.subscription.update({
            where: { userId },
            data: { status: type === "subscription.cancelled" ? "CANCELLED" : "EXPIRED" },
          });
        break;
      }
    }

    if (payEntity?.status === "captured") {
      const userId = await findUserId();
      await db.payment.upsert({
        where: { razorpayPaymentId: payEntity.id },
        create: {
          userId: userId ?? undefined,
          razorpayPaymentId: payEntity.id,
          razorpayEventId: event?.id ?? undefined,
          amount: payEntity.amount ?? 0,
          currency: payEntity.currency ?? "INR",
          status: "captured",
        },
        update: {},
      });
    }
  } catch (e) {
    console.error("webhook handling error", e);
    // Still 200 so Razorpay doesn't hammer retries for a transient DB blip we've logged.
  }

  return NextResponse.json({ ok: true });
}
