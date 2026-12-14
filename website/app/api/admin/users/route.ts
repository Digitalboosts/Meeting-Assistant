import { db } from "@/lib/db";
import { requireRole } from "@/lib/auth";
import { utcDay } from "@/lib/usage";
import { handle, json } from "@/lib/http";

// Paginated user list with subscription + today's usage, for the admin console.
export const GET = handle(async (req: Request) => {
  await requireRole("ADMIN");
  const url = new URL(req.url);
  const q = (url.searchParams.get("q") || "").trim().toLowerCase();
  const take = Math.min(Number(url.searchParams.get("take")) || 50, 200);
  const skip = Math.max(Number(url.searchParams.get("skip")) || 0, 0);
  const day = utcDay();

  const where = q ? { OR: [{ email: { contains: q } }, { name: { contains: q } }] } : {};
  const [total, users] = await Promise.all([
    db.user.count({ where }),
    db.user.findMany({
      where,
      orderBy: { createdAt: "desc" },
      skip,
      take,
      include: {
        subscription: true,
        usage: { where: { day } },
        _count: { select: { devices: true } },
      },
    }),
  ]);

  return json({
    total,
    users: users.map((u) => ({
      id: u.id,
      email: u.email,
      name: u.name,
      role: u.role,
      createdAt: u.createdAt,
      plan: u.subscription?.tier ?? "FREE",
      status: u.subscription?.status ?? "TRIAL",
      periodEnd: u.subscription?.currentPeriodEnd ?? null,
      devices: u._count.devices,
      today: {
        answers: u.usage[0]?.answerCount ?? 0,
        transcriptionMinutes: Math.round(((u.usage[0]?.transcriptionSeconds ?? 0) / 60) * 10) / 10,
      },
    })),
  });
});
