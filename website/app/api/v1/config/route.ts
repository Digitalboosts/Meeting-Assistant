import { verifyDeviceToken, bearer } from "@/lib/device";
import { getConfig } from "@/lib/account";
import { effectiveTier, checkAnswer, checkTranscription } from "@/lib/usage";
import { handle, json, fail } from "@/lib/http";

// Desktop app pulls the latest config + remaining quota on launch and periodically.
export const GET = handle(async (req: Request) => {
  const auth = await verifyDeviceToken(bearer(req));
  if (!auth) return fail("Invalid or revoked device token.", 401);

  const config = await getConfig(auth.user.id);
  const answers = await checkAnswer(auth.user.id, auth.subscription);
  const transcription = await checkTranscription(auth.user.id, auth.subscription);

  return json({
    plan: effectiveTier(auth.subscription),
    config,
    quota: {
      answers: { used: answers.used, limit: answers.limit },
      transcriptionSeconds: { used: transcription.used, limit: transcription.limit },
    },
  });
});
