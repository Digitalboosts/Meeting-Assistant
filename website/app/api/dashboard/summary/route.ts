import { db } from "@/lib/db";
import { requireUser } from "@/lib/auth";
import { ensureScaffold } from "@/lib/account";
import { effectiveTier, checkAnswer, checkTranscription } from "@/lib/usage";
import { limitsFor } from "@/lib/plans";
import { handle, json } from "@/lib/http";

// Account overview for the dashboard home: plan, today's usage, device count.
export const GET = handle(async () => {
  const user = await requireUser();
  await ensureScaffold(user.id);
  const sub = await db.subscription.findUnique({ where: { userId: user.id } });
  const answers = await checkAnswer(user.id, sub);
  const transcription = await checkTranscription(user.id, sub);
  const devices = await db.deviceToken.count({ where: { userId: user.id, revoked: false } });
  const tier = effectiveTier(sub);

  return json({
    user: { id: user.id, email: user.email, name: user.name, role: user.role },
    plan: {
      tier,
      name: limitsFor(tier).name,
      status: sub?.status ?? "TRIAL",
      currentPeriodEnd: sub?.currentPeriodEnd ?? null,
      cancelAtPeriodEnd: sub?.cancelAtPeriodEnd ?? false,
      isPaid: Boolean(sub?.razorpaySubscriptionId),
    },
    usage: {
      answers: { used: answers.used, limit: answers.limit },
      transcriptionMinutes: {
        used: Math.round((transcription.used / 60) * 10) / 10,
        limit: Math.round(transcription.limit / 60),
      },
    },
    devices,
  });
});
