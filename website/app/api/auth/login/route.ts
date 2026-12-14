import { z } from "zod";
import { db } from "@/lib/db";
import { verifyPassword, createSession } from "@/lib/auth";
import { ensureScaffold } from "@/lib/account";
import { handle, json, fail } from "@/lib/http";

const Body = z.object({ email: z.string().email(), password: z.string().min(1) });

export const POST = handle(async (req: Request) => {
  const parsed = Body.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Enter your email and password.");
  const email = parsed.data.email.toLowerCase().trim();

  const user = await db.user.findUnique({ where: { email } });
  if (!user || !(await verifyPassword(parsed.data.password, user.passwordHash)))
    return fail("Incorrect email or password.", 401);

  await ensureScaffold(user.id);
  await createSession(user.id);
  return json({ ok: true, user: { id: user.id, email: user.email, name: user.name, role: user.role } });
});
