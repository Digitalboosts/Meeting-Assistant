import { z } from "zod";
import { verifyDeviceToken, bearer } from "@/lib/device";
import { getConfig } from "@/lib/account";
import { checkAnswer, recordAnswer } from "@/lib/usage";
import { buildAnswerRequest, answerSSE, readSSEObject, type Usage } from "@/lib/gemini";
import { fail } from "@/lib/http";

export const runtime = "nodejs";
export const maxDuration = 60;

const Body = z.object({ question: z.string().min(1).max(8000) });

// Streams a grounded answer back as Server-Sent Events:
//   data: {"delta":"..."}        (many)
//   data: {"done":true,"usage":{...}}   (once, at the end)
export async function POST(req: Request) {
  const auth = await verifyDeviceToken(bearer(req));
  if (!auth) return fail("Invalid or revoked device token.", 401);

  const parsed = Body.safeParse(await req.json().catch(() => null));
  if (!parsed.success) return fail("Expected { question }.");

  const gate = await checkAnswer(auth.user.id, auth.subscription);
  if (!gate.allowed) return fail(gate.reason!, 429);

  const cfg = await getConfig(auth.user.id);
  const payload = buildAnswerRequest(parsed.data.question, cfg!);

  let upstream: Response;
  try {
    upstream = await answerSSE(cfg!.answerModel, payload, req.signal);
  } catch {
    return fail("Could not reach the model.", 502);
  }
  if (!upstream.ok || !upstream.body) {
    return fail(`Model request failed (${upstream.status}).`, 502);
  }

  const userId = auth.user.id;
  const encoder = new TextEncoder();
  const decoder = new TextDecoder();

  const stream = new ReadableStream<Uint8Array>({
    async start(controller) {
      const reader = upstream.body!.getReader();
      let buffer = "";
      let usage: Usage = { inputTokens: 0, outputTokens: 0 };
      const send = (obj: unknown) => controller.enqueue(encoder.encode(`data: ${JSON.stringify(obj)}\n\n`));

      try {
        for (;;) {
          const { done, value } = await reader.read();
          if (done) break;
          buffer += decoder.decode(value, { stream: true });
          const lines = buffer.split("\n");
          buffer = lines.pop() ?? "";
          for (const line of lines) {
            const t = line.trim();
            if (!t.startsWith("data:")) continue;
            const jsonStr = t.slice(5).trim();
            if (!jsonStr || jsonStr === "[DONE]") continue;
            try {
              const parsedObj = JSON.parse(jsonStr);
              const { text, usage: u } = readSSEObject(parsedObj);
              if (text) send({ delta: text });
              if (u) usage = u;
            } catch {
              /* ignore partial/non-JSON keep-alive lines */
            }
          }
        }
      } catch {
        /* client or upstream dropped; fall through to finalize */
      }

      await recordAnswer(userId, usage.inputTokens, usage.outputTokens).catch(() => {});
      send({ done: true, usage });
      controller.close();
    },
  });

  return new Response(stream, {
    headers: {
      "content-type": "text/event-stream; charset=utf-8",
      "cache-control": "no-cache, no-transform",
      connection: "keep-alive",
      "x-accel-buffering": "no",
    },
  });
}
