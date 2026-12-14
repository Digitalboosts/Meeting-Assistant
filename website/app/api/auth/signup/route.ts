import { z } from "zod";
import { db } from "@/lib/db";
import { hashPassword, createSession } from "@/lib/auth";
import { ensureScaffold } from "@/lib/account";
import { handle, json, fail } from "@/lib/http";

const Body = z.object({
  email: z.string().email().max(200),
  password: z.string().min(8).max(200),
  name: z.string().max(120).optional(),
});

export const POST = handle(async (req: Request) => {
  const parsed = Body.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Enter a valid email and a password of at least 8 characters.");
  const email = parsed.data.email.toLowerCase().trim();

  if (await db.user.findUnique({ where: { email } }))
    return fail("An account with this email already exists.", 409);

  const user = await db.user.create({
    data: { email, name: parsed.data.name?.trim() || null, passwordHash: await hashPassword(parsed.data.password) },
  });
  await ensureScaffold(user.id);
  await createSession(user.id);
  return json({ ok: true, user: { id: user.id, email: user.email, name: user.name } });
});
