import { db } from "@/lib/db";
import { requireUser } from "@/lib/auth";
import { handle, json, fail } from "@/lib/http";

export const GET = handle(async () => {
  const user = await requireUser();
  const devices = await db.deviceToken.findMany({
    where: { userId: user.id, revoked: false },
    orderBy: { createdAt: "desc" },
    select: { id: true, label: true, lastSeenAt: true, createdAt: true },
  });
  return json({ devices });
});

// Revoke a device token so that signed-in desktop app can no longer use the proxy.
export const DELETE = handle(async (req: Request) => {
  const user = await requireUser();
  const id = new URL(req.url).searchParams.get("id");
  if (!id) return fail("Missing device id.");
  const dev = await db.deviceToken.findUnique({ where: { id } });
  if (!dev || dev.userId !== user.id) return fail("Device not found.", 404);
  await db.deviceToken.update({ where: { id }, data: { revoked: true } });
  return json({ ok: true });
});
