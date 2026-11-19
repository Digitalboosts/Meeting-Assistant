"use client";

import { useEffect, useRef, useState } from "react";
import { AnimatePresence, motion, useInView, useReducedMotion } from "motion/react";
import { Copy, CornerDownLeft, Lock, MicOff, RotateCw, Sparkles, Video } from "lucide-react";

type Scenario = {
  speaker: string;
  role: string;
  initials: string;
  hue: string;
  lang: string;
  prior: string;
  question: string;
  detected: string;
  answer: string;
  code?: string;
  note?: string;
};

const SCENARIOS: Scenario[] = [
  {
    speaker: "Priya",
    role: "Hiring manager",
    initials: "PS",
    hue: "from-[#8b7cff] to-[#ff7ac6]",
    lang: "English",
    prior: "Great, thanks for walking me through your background.",
    question: "Can you tell me about a project you're really proud of?",
    detected: "Question detected",
    answer:
      "At my last company I rebuilt our order-tracking service as an event-driven system. I designed the queue consumers and the retry logic, and paired with QA on the rollout. Failed deliveries dropped by [X%] in the first quarter.",
    note: "Missing detail: the exact reduction isn't in your resume. Add it under Background.",
  },
  {
    speaker: "Rahul",
    role: "Tech lead",
    initials: "RV",
    hue: "from-[#5cc8ff] to-[#3ee6a8]",
    lang: "Hinglish",
    prior: "Okay, ab thoda JavaScript pe baat karte hain.",
    question: "Closures kya hote hain, ek chhota example de sakte ho?",
    detected: "Question detected · Hinglish",
    answer:
      "Closure tab banta hai jab ek function apne bahar ke variables ko yaad rakhta hai, outer function return hone ke baad bhi.",
    code: "function counter() {\n  let n = 0;\n  return () => ++n;\n}",
  },
  {
    speaker: "Priya",
    role: "Hiring manager",
    initials: "PS",
    hue: "from-[#8b7cff] to-[#ff7ac6]",
    lang: "English",
    prior: "Let's switch to teamwork for a moment.",
    question: "Walk me through how you handle disagreements on a team",
    detected: "Request detected · no “?” needed",
    answer:
      "Situation: a teammate and I disagreed on caching versus a schema change. Task: unblock the release. Action: I wrote up both options with load-test results and we decided together. Result: we shipped on time and planned the schema change for the next sprint.",
  },
];

type Phase = "listening" | "transcribing" | "line" | "detected" | "answering" | "done";

const CODE_FENCE = "\n```\n";

function fullAnswer(s: Scenario) {
  return s.code ? s.answer + CODE_FENCE + s.code : s.answer;
}

export function LiveDemo() {
  const reduce = useReducedMotion();
  const rootRef = useRef<HTMLDivElement>(null);
  const inView = useInView(rootRef, { margin: "-10% 0px" });

  const [idx, setIdx] = useState(0);
  const [phase, setPhase] = useState<Phase>("listening");
  const [typed, setTyped] = useState("");
  const [streamed, setStreamed] = useState("");

  const s = SCENARIOS[idx];

  useEffect(() => {
    if (reduce) {
      setTyped(s.question);
      setStreamed(fullAnswer(s));
      setPhase("done");
      return;
    }
    if (!inView) return;

    let cancelled = false;
    const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

    (async () => {
      const sc = SCENARIOS[idx];
      setTyped("");
      setStreamed("");
      setPhase("listening");
      await sleep(1500);
      if (cancelled) return;
      setPhase("transcribing");
      await sleep(850);
      if (cancelled) return;
      setPhase("line");
      for (let c = 0; c <= sc.question.length; c += 2) {
        if (cancelled) return;
        setTyped(sc.question.slice(0, c));
        await sleep(16);
      }
      setTyped(sc.question);
      await sleep(250);
      if (cancelled) return;
      setPhase("detected");
      await sleep(1000);
      if (cancelled) return;
      setPhase("answering");
      const full = fullAnswer(sc);
      for (let c = 0; c <= full.length; c += 3) {
        if (cancelled) return;
        setStreamed(full.slice(0, c));
        await sleep(15);
      }
      setStreamed(full);
      setPhase("done");
      await sleep(4200);
      if (cancelled) return;
      setIdx((i) => (i + 1) % SCENARIOS.length);
    })();

    return () => {
      cancelled = true;
    };
  }, [idx, inView, reduce, s]);

  const speaking = phase === "listening" || phase === "transcribing" || phase === "line";
  const hasQuestion = phase === "detected" || phase === "answering" || phase === "done";
  const [answerText, codeText] = streamed.split(CODE_FENCE);

  return (
    <div ref={rootRef} className="relative mx-auto w-full max-w-6xl">
      {/* glow under the device */}
      <div className="pointer-events-none absolute -inset-x-10 -bottom-10 top-20 -z-10 glow-opacity rounded-[50%] bg-iris/25 blur-[100px]" />

      <div className="force-dark relative grid gap-4 lg:block">
        {/* ---------- Meeting window ---------- */}
        <div className="ring-gradient overflow-hidden rounded-[22px] bg-ink-900/90 shadow-[0_40px_120px_-30px_rgb(0_0_0/0.9)] backdrop-blur-xl lg:w-[68%]">
          <div className="flex items-center justify-between border-b border-line px-4 py-3">
            <div className="flex items-center gap-2">
              <span className="size-3 rounded-full bg-[#ff5f57]/80" />
              <span className="size-3 rounded-full bg-[#febc2e]/80" />
              <span className="size-3 rounded-full bg-[#28c840]/80" />
              <span className="ml-3 hidden text-xs text-fg-muted sm:inline">Interview · Senior Engineer</span>
            </div>
            <div className="flex items-center gap-2 rounded-full bg-[#ff5f57]/10 px-2.5 py-1 text-[11px] font-medium text-[#ff8a84]">
              <span className="size-1.5 animate-pulse rounded-full bg-[#ff5f57]" />
              Sharing entire screen
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3 p-3 sm:p-4">
            <Tile
              name={`${s.speaker} · ${s.role}`}
              initials={s.initials}
              hue={s.hue}
              speaking={speaking}
            />
            <Tile name="You" initials="YO" hue="from-[#2b2b40] to-[#1c1c2b]" muted />
          </div>

          {/* transcript */}
          <div className="border-t border-line bg-ink-950/40 px-4 py-4 sm:px-5">
            <div className="mb-3 flex items-center justify-between">
              <span className="font-mono text-[10.5px] uppercase tracking-[0.16em] text-fg-dim">Live transcript</span>
              <span className="flex items-center gap-2 font-mono text-[10.5px] text-fg-dim">
                <Waveform active={speaking} />
                {s.lang}
              </span>
            </div>
            <div className="space-y-2.5 text-[13.5px] leading-relaxed sm:text-sm">
              <Line who={s.speaker} text={s.prior} dim />
              <AnimatePresence mode="wait">
                {phase === "listening" ? (
                  <motion.div
                    key="listen"
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1 }}
                    exit={{ opacity: 0 }}
                    className="h-6 text-fg-dim"
                  >
                    <span className="font-mono text-xs">listening…</span>
                  </motion.div>
                ) : phase === "transcribing" ? (
                  <motion.div
                    key="tx"
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1 }}
                    exit={{ opacity: 0 }}
                    className="h-6 italic text-fg-dim"
                  >
                    {s.speaker}: Transcribing…
                  </motion.div>
                ) : (
                  <motion.div key={`q-${idx}`} initial={{ opacity: 0 }} animate={{ opacity: 1 }}>
                    <Line who={s.speaker} text={typed} highlight={hasQuestion} />
                  </motion.div>
                )}
              </AnimatePresence>
            </div>
          </div>

          <div className="flex items-center justify-center gap-2 border-t border-line px-4 py-3">
            {[MicOff, Video].map((I, i) => (
              <span key={i} className="grid size-9 place-items-center rounded-full bg-tint/[0.05] text-fg-muted">
                <I className="size-4" />
              </span>
            ))}
            <span className="h-9 rounded-full bg-[#ff5f57]/90 px-4 text-xs font-medium leading-9 text-white">Leave</span>
          </div>
        </div>

        {/* ---------- Private popup ---------- */}
        <motion.div
          className="relative w-full lg:absolute lg:-bottom-10 lg:right-0 lg:w-[44%]"
          initial={reduce ? false : { opacity: 0, y: 30, scale: 0.96 }}
          whileInView={{ opacity: 1, y: 0, scale: 1 }}
          viewport={{ once: true }}
          transition={{ duration: 0.9, delay: 0.4, ease: [0.16, 1, 0.3, 1] }}
        >
          <div className="ring-gradient overflow-hidden rounded-[20px] bg-[#0b0b14]/95 shadow-[0_30px_100px_-20px_rgb(0_0_0/0.95),0_0_0_1px_rgb(62_230_168/0.12),0_0_60px_-20px_rgb(62_230_168/0.35)] backdrop-blur-2xl">
            <div className="flex items-center justify-between border-b border-line px-4 py-2.5">
              <div className="flex items-center gap-2 text-[12.5px] font-medium text-fg">
                <Lock className="size-3.5 text-mint" />
                Private popup
              </div>
              <div className="flex items-center gap-1.5 rounded-full border border-mint/25 bg-mint/10 px-2.5 py-1 text-[10.5px] font-medium text-mint">
                <span className="size-1.5 animate-pulse-ring rounded-full bg-mint" />
                Hidden from screen share
              </div>
            </div>

            <div className="space-y-4 px-4 py-4">
              <div>
                <div className="mb-1.5 flex items-center justify-between">
                  <span className="font-mono text-[10px] uppercase tracking-[0.16em] text-fg-dim">Question</span>
                  <AnimatePresence>
                    {hasQuestion && (
                      <motion.span
                        initial={{ opacity: 0, x: 6 }}
                        animate={{ opacity: 1, x: 0 }}
                        exit={{ opacity: 0 }}
                        className="flex items-center gap-1 text-[10.5px] text-iris-soft"
                      >
                        <Sparkles className="size-3" /> {s.detected}
                      </motion.span>
                    )}
                  </AnimatePresence>
                </div>
                <p className={`min-h-[2.6em] text-[14px] font-medium leading-snug transition-colors ${hasQuestion ? "text-fg" : "text-fg-dim"}`}>
                  {hasQuestion ? s.question : "Waiting for a question…"}
                </p>
              </div>

              <div className="h-px bg-gradient-to-r from-transparent via-line-strong to-transparent" />

              <div>
                <div className="mb-1.5 flex items-center justify-between">
                  <span className="font-mono text-[10px] uppercase tracking-[0.16em] text-fg-dim">Suggested answer</span>
                  <span className="flex items-center gap-2 text-fg-dim">
                    <Copy className="size-3.5" />
                    <RotateCw className="size-3.5" />
                  </span>
                </div>
                <div className="min-h-[148px] text-[13.5px] leading-relaxed text-fg/90">
                  {streamed ? (
                    <>
                      <p className="whitespace-pre-wrap">
                        {answerText}
                        {phase === "answering" && codeText === undefined && <Caret />}
                      </p>
                      {codeText !== undefined && (
                        <pre className="mt-3 overflow-x-auto rounded-xl border border-line bg-black/40 p-3 font-mono text-[12px] leading-relaxed text-sky">
                          {codeText}
                          {phase === "answering" && <Caret />}
                        </pre>
                      )}
                      {phase === "done" && s.note && (
                        <motion.p
                          initial={{ opacity: 0, y: 4 }}
                          animate={{ opacity: 1, y: 0 }}
                          className="mt-3 rounded-lg border border-amber/25 bg-amber/10 px-3 py-2 text-[12px] text-amber"
                        >
                          {s.note}
                        </motion.p>
                      )}
                    </>
                  ) : (
                    <div className="space-y-2 pt-1">
                      {[92, 80, 86, 54].map((w, i) => (
                        <div
                          key={i}
                          className={`h-2.5 rounded-full bg-tint/[0.05] ${phase === "detected" ? "animate-pulse" : ""}`}
                          style={{ width: `${w}%` }}
                        />
                      ))}
                    </div>
                  )}
                </div>
              </div>
            </div>

            <div className="border-t border-line p-3">
              <div className="flex items-center justify-between rounded-xl border border-line bg-tint/[0.03] px-3 py-2.5 text-[13px] text-fg-dim">
                Ask anything…
                <CornerDownLeft className="size-3.5" />
              </div>
            </div>
          </div>
        </motion.div>
      </div>

      {/* scenario dots */}
      <div className="mt-6 flex items-center justify-center gap-2 lg:mt-16">
        {SCENARIOS.map((sc, i) => (
          <button
            key={i}
            type="button"
            onClick={() => setIdx(i)}
            aria-label={`Show example ${i + 1}: ${sc.lang}`}
            className={`h-1.5 rounded-full transition-all duration-500 ${i === idx ? "w-8 bg-iris" : "w-1.5 bg-tint/20 hover:bg-tint/40"}`}
          />
        ))}
      </div>
    </div>
  );
}

function Tile({
  name,
  initials,
  hue,
  speaking,
  muted,
}: {
  name: string;
  initials: string;
  hue: string;
  speaking?: boolean;
  muted?: boolean;
}) {
  return (
    <div
      className={`relative aspect-[16/10] overflow-hidden rounded-xl bg-ink-800 transition-shadow duration-300 ${
        speaking ? "shadow-[0_0_0_2px_rgb(62_230_168/0.9)]" : "shadow-[0_0_0_1px_color-mix(in_srgb,var(--tint)_6%,transparent)]"
      }`}
    >
      <div className="absolute inset-0 bg-[radial-gradient(circle_at_50%_35%,color-mix(in_srgb,var(--tint)_6%,transparent),transparent_60%)]" />
      <div className="absolute inset-0 grid place-items-center">
        <div
          className={`grid size-12 place-items-center rounded-full bg-gradient-to-br ${hue} text-sm font-semibold text-white sm:size-16 sm:text-base ${
            speaking ? "animate-pulse-ring" : ""
          }`}
        >
          {initials}
        </div>
      </div>
      <div className="absolute bottom-2 left-2 flex items-center gap-1.5 rounded-md bg-black/50 px-2 py-0.5 text-[10.5px] text-white/90 backdrop-blur sm:text-[11px]">
        {muted && <MicOff className="size-3 text-[#ff8a84]" />}
        <span className="truncate">{name}</span>
      </div>
    </div>
  );
}

function Line({ who, text, dim, highlight }: { who: string; text: string; dim?: boolean; highlight?: boolean }) {
  return (
    <p className={`transition-colors ${dim ? "text-fg-dim" : "text-fg"}`}>
      <span className="mr-1.5 font-medium text-fg-muted">{who}:</span>
      <span className={highlight ? "rounded bg-iris/15 px-1 text-iris-soft decoration-iris/50" : ""}>{text}</span>
    </p>
  );
}

function Waveform({ active }: { active: boolean }) {
  return (
    <span className="flex h-3 items-end gap-[2px]" aria-hidden>
      {[0, 1, 2, 3, 4].map((i) => (
        <motion.span
          key={i}
          className="w-[2px] rounded-full bg-mint"
          animate={active ? { height: ["30%", "100%", "45%", "85%", "30%"] } : { height: "25%" }}
          transition={active ? { duration: 0.9, repeat: Infinity, delay: i * 0.12, ease: "easeInOut" } : { duration: 0.3 }}
        />
      ))}
    </span>
  );
}

function Caret() {
  return <span className="ml-0.5 inline-block h-[1.05em] w-[2px] translate-y-[2px] animate-blink bg-iris-soft" />;
}
