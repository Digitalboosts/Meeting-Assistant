import { z } from "zod";
import { db } from "@/lib/db";
import { verifyPassword } from "@/lib/auth";
import { ensureScaffold, getConfig } from "@/lib/account";
import { issueDeviceToken } from "@/lib/device";
import { effectiveTier } from "@/lib/usage";
import { handle, json, fail } from "@/lib/http";

const Body = z.object({
  email: z.string().email(),
  password: z.string().min(1),
  label: z.string().max(80).optional(),
});

// The desktop app calls this once to exchange credentials for a long-lived device token.
export const POST = handle(async (req: Request) => {
  const parsed = Body.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Enter your email and password.");
  const email = parsed.data.email.toLowerCase().trim();

  const user = await db.user.findUnique({ where: { email }, include: { subscription: true } });
  if (!user || !(await verifyPassword(parsed.data.password, user.passwordHash)))
    return fail("Incorrect email or password.", 401);

  await ensureScaffold(user.id);
  const token = await issueDeviceToken(user.id, parsed.data.label || "Desktop app");
  const config = await getConfig(user.id);

  return json({
    ok: true,
    token,
    user: { id: user.id, email: user.email, name: user.name },
    plan: effectiveTier(user.subscription ?? null),
    config,
  });
});
