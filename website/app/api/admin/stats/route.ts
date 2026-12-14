import { db } from "@/lib/db";
import { requireRole } from "@/lib/auth";
import { handle, json } from "@/lib/http";

// Super-admin dashboard numbers.
export const GET = handle(async () => {
  await requireRole("ADMIN");

  const [totalUsers, active, trial, cancelled, monthly, yearly] = await Promise.all([
    db.user.count(),
    db.subscription.count({ where: { status: "ACTIVE" } }),
    db.subscription.count({ where: { status: "TRIAL" } }),
    db.subscription.count({ where: { status: { in: ["CANCELLED", "EXPIRED"] } } }),
    db.subscription.count({ where: { tier: "MONTHLY", status: "ACTIVE" } }),
    db.subscription.count({ where: { tier: "YEARLY", status: "ACTIVE" } }),
  ]);

  const startOfMonth = new Date();
  startOfMonth.setUTCDate(1);
  startOfMonth.setUTCHours(0, 0, 0, 0);

  const [allPaise, monthPaise] = await Promise.all([
    db.payment.aggregate({ _sum: { amount: true }, where: { status: "captured" } }),
    db.payment.aggregate({ _sum: { amount: true }, where: { status: "captured", createdAt: { gte: startOfMonth } } }),
  ]);

  const since = new Date(Date.now() - 7 * 24 * 3600 * 1000);
  const newThisWeek = await db.user.count({ where: { createdAt: { gte: since } } });

  return json({
    subscribers: { total: totalUsers, active, trial, cancelled, newThisWeek },
    plans: { monthly, yearly },
    revenueInr: {
      allTime: (allPaise._sum.amount ?? 0) / 100,
      thisMonth: (monthPaise._sum.amount ?? 0) / 100,
    },
  });
});
