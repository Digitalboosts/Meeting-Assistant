import "server-only";
import { db } from "./db";
import { limitsFor } from "./plans";
import type { PlanTier, Subscription } from "@prisma/client";

export function utcDay(d = new Date()): string {
  return d.toISOString().slice(0, 10); // YYYY-MM-DD
}

/** The plan actually in force right now, accounting for status and expiry. */
export function effectiveTier(sub: Subscription | null): PlanTier {
  if (!sub) return "FREE";
  if (sub.status !== "ACTIVE" && sub.status !== "TRIAL") return "FREE";
  if (sub.currentPeriodEnd && sub.currentPeriodEnd.getTime() < Date.now()) return "FREE";
  return sub.tier;
}

async function today(userId: string) {
  const day = utcDay();
  return (
    (await db.usageRecord.findUnique({ where: { userId_day: { userId, day } } })) ?? {
      transcriptionSeconds: 0,
      answerCount: 0,
      inputTokens: 0,
      outputTokens: 0,
    }
  );
}

export interface Allowance {
  allowed: boolean;
  tier: PlanTier;
  limit: number;
  used: number;
  reason?: string;
}

export async function checkAnswer(userId: string, sub: Subscription | null): Promise<Allowance> {
  const tier = effectiveTier(sub);
  const limit = limitsFor(tier).answersPerDay;
  const used = (await today(userId)).answerCount;
  return {
    allowed: used < limit,
    tier,
    limit,
    used,
    reason: used < limit ? undefined : `Daily answer limit reached (${limit}). Upgrade your plan.`,
  };
}

export async function checkTranscription(
  userId: string,
  sub: Subscription | null,
  addSeconds = 0,
): Promise<Allowance> {
  const tier = effectiveTier(sub);
  const limitSec = limitsFor(tier).transcriptionMinutesPerDay * 60;
  const used = (await today(userId)).transcriptionSeconds;
  return {
    allowed: used + addSeconds <= limitSec,
    tier,
    limit: limitSec,
    used,
    reason:
      used + addSeconds <= limitSec
        ? undefined
        : `Daily transcription limit reached (${limitsFor(tier).transcriptionMinutesPerDay} min). Upgrade your plan.`,
  };
}

export async function recordAnswer(userId: string, inputTokens = 0, outputTokens = 0): Promise<void> {
  const day = utcDay();
  await db.usageRecord.upsert({
    where: { userId_day: { userId, day } },
    create: { userId, day, answerCount: 1, inputTokens, outputTokens },
    update: {
      answerCount: { increment: 1 },
      inputTokens: { increment: inputTokens },
      outputTokens: { increment: outputTokens },
    },
  });
}

export async function recordTranscription(userId: string, seconds: number): Promise<void> {
  const day = utcDay();
  await db.usageRecord.upsert({
    where: { userId_day: { userId, day } },
    create: { userId, day, transcriptionSeconds: seconds },
    update: { transcriptionSeconds: { increment: seconds } },
  });
}
