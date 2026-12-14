import { z } from "zod";
import { verifyDeviceToken, bearer } from "@/lib/device";
import { getConfig } from "@/lib/account";
import { checkTranscription, recordTranscription } from "@/lib/usage";
import { transcribeAudio, GeminiError } from "@/lib/gemini";
import { handle, json, fail } from "@/lib/http";

export const runtime = "nodejs";
export const maxDuration = 60;

const Body = z.object({
  wavBase64: z.string().min(16).max(30_000_000), // ~22 MB of base64
  seconds: z.number().min(0).max(30),
});

// Desktop app posts one speech clip (base64 WAV, 16kHz mono). Returns the transcript.
export const POST = handle(async (req: Request) => {
  const auth = await verifyDeviceToken(bearer(req));
  if (!auth) return fail("Invalid or revoked device token.", 401);

  const parsed = Body.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Expected { wavBase64, seconds }.");

  const gate = await checkTranscription(auth.user.id, auth.subscription, parsed.data.seconds);
  if (!gate.allowed) return fail(gate.reason!, 429);

  const cfg = await getConfig(auth.user.id);
  try {
    const { text, usage } = await transcribeAudio(
      cfg!.transcribeModel,
      parsed.data.wavBase64,
      cfg!.spokenLangHint,
    );
    await recordTranscription(auth.user.id, parsed.data.seconds);
    return json({ text, usage });
  } catch (e) {
    if (e instanceof GeminiError) return fail(`Transcription failed (${e.status}).`, 502);
    throw e;
  }
});
