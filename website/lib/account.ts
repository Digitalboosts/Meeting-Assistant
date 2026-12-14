import "server-only";
import { db } from "./db";

/** Make sure a user has a subscription row (FREE trial) and a default config. Idempotent. */
export async function ensureScaffold(userId: string): Promise<void> {
  await db.subscription.upsert({
    where: { userId },
    create: { userId, tier: "FREE", status: "TRIAL" },
    update: {},
  });
  await db.userConfig.upsert({
    where: { userId },
    create: { userId },
    update: {},
  });
}

const PUBLIC_CONFIG_FIELDS = {
  transcribeModel: true,
  answerModel: true,
  spokenLangHint: true,
  answerLanguage: true,
  answerLength: true,
  autoAnswer: true,
  useProfileContext: true,
  includeResume: true,
  includeJd: true,
  includeBackground: true,
  resumeText: true,
  jdText: true,
  backgroundText: true,
} as const;

export async function getConfig(userId: string) {
  await ensureScaffold(userId);
  return db.userConfig.findUnique({ where: { userId }, select: PUBLIC_CONFIG_FIELDS });
}
