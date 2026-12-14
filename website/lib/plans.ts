import type { PlanTier } from "@prisma/client";

// Daily usage caps per plan. These exist to bound the OWNER's Gemini bill, since
// we provide the AI. Tune them against your real Gemini pricing and margins.
export interface PlanLimits {
  tier: PlanTier;
  name: string;
  priceInr: number | null; // per the billing period; null = free
  period: "day" | "month" | "year" | null;
  transcriptionMinutesPerDay: number;
  answersPerDay: number;
  features: string[];
}

export const PLANS: Record<PlanTier, PlanLimits> = {
  FREE: {
    tier: "FREE",
    name: "Free trial",
    priceInr: null,
    period: null,
    transcriptionMinutesPerDay: 15,
    answersPerDay: 15,
    features: ["15 min transcription/day", "15 answers/day", "All languages", "Private popup"],
  },
  MONTHLY: {
    tier: "MONTHLY",
    name: "Pro Monthly",
    priceInr: 499,
    period: "month",
    transcriptionMinutesPerDay: 240,
    answersPerDay: 400,
    features: ["4 hrs transcription/day", "400 answers/day", "Resume/JD grounding", "Priority models"],
  },
  YEARLY: {
    tier: "YEARLY",
    name: "Pro Yearly",
    priceInr: 3999,
    period: "year",
    transcriptionMinutesPerDay: 240,
    answersPerDay: 400,
    features: ["Everything in Pro", "2 months free", "Resume/JD grounding", "Priority models"],
  },
};

export function limitsFor(tier: PlanTier): PlanLimits {
  return PLANS[tier] ?? PLANS.FREE;
}

// Razorpay plan ids, mapped from env. Used when creating a subscription.
export function razorpayPlanId(tier: PlanTier): string | null {
  if (tier === "MONTHLY") return process.env.RAZORPAY_PLAN_MONTHLY || null;
  if (tier === "YEARLY") return process.env.RAZORPAY_PLAN_YEARLY || null;
  return null;
}
