import { z } from "zod";
import { db } from "@/lib/db";
import { requireUser } from "@/lib/auth";
import { getConfig, ensureScaffold } from "@/lib/account";
import { handle, json, fail } from "@/lib/http";

export const GET = handle(async () => {
  const user = await requireUser();
  return json({ config: await getConfig(user.id) });
});

const Patch = z.object({
  transcribeModel: z.string().min(1).max(100).optional(),
  answerModel: z.string().min(1).max(100).optional(),
  spokenLangHint: z.enum(["auto", "en-IN+hi", "en", "hi"]).optional(),
  answerLanguage: z.enum(["en", "hi", "hinglish"]).optional(),
  answerLength: z.enum(["short", "detailed"]).optional(),
  autoAnswer: z.boolean().optional(),
  useProfileContext: z.boolean().optional(),
  includeResume: z.boolean().optional(),
  includeJd: z.boolean().optional(),
  includeBackground: z.boolean().optional(),
  resumeText: z.string().max(300_000).optional(),
  jdText: z.string().max(300_000).optional(),
  backgroundText: z.string().max(300_000).optional(),
});

export const PUT = handle(async (req: Request) => {
  const user = await requireUser();
  const parsed = Patch.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Invalid settings.");
  await ensureScaffold(user.id);
  await db.userConfig.update({ where: { userId: user.id }, data: parsed.data });
  return json({ config: await getConfig(user.id) });
});
