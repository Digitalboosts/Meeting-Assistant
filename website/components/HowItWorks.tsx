"use client";

import { motion } from "motion/react";
import { AudioLines, Headphones, Languages, MessageSquareQuote } from "lucide-react";
import { CountUp, Reveal, SectionHeading, Serif, trackSpotlight } from "./ui";

const stats = [
  { k: "0", v: "microphone access. Only playback audio is captured." },
  { k: "800ms", v: "pause and the transcript line lands." },
  { k: "3", v: "languages: English, Hindi and Hinglish." },
  { k: "0", v: "servers in between. Your PC talks to Gemini directly." },
];

const steps = [
  {
    n: "01",
    icon: Headphones,
    title: "Capture what you hear",
    body: "WASAPI loopback records what Zoom plays on your speakers or headphones. A local voice detector sends only speech, so silence is never uploaded.",
    visual: <CaptureVisual />,
  },
  {
    n: "02",
    icon: Languages,
    title: "Transcribe any mix",
    body: "Gemini writes each line after a natural pause. Or switch to Live mode and watch partial text stream while people speak. Hinglish is fine.",
    visual: <TranscribeVisual />,
  },
  {
    n: "03",
    icon: MessageSquareQuote,
    title: "Answer like you",
    body: "Questions and requests are detected automatically. Answers draw on your resume, the job description and your notes, and never invent experience.",
    visual: <AnswerVisual />,
  },
];

export function HowItWorks() {
  return (
    <section id="how" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6">
        {/* stats */}
        <Reveal className="mb-24 grid grid-cols-2 gap-px overflow-hidden rounded-3xl border border-line bg-line md:grid-cols-4">
          {stats.map((s, i) => (
            <div key={i} className="bg-ink-950 p-6 sm:p-8">
              <CountUp value={s.k} className="text-gradient block text-4xl font-semibold tabular-nums tracking-[-0.04em] sm:text-5xl" />
              <p className="mt-3 text-sm leading-relaxed text-fg-muted">{s.v}</p>
            </div>
          ))}
        </Reveal>

        <SectionHeading
          eyebrow="How it works"
          title={
            <>
              From their voice to <Serif>your words</Serif>, in seconds.
            </>
          }
          sub="No Zoom plugin, no browser extension, no bot joining your call. It works with any app that plays audio on your PC."
        />

        <div className="mt-16 grid gap-5 md:grid-cols-3">
          {steps.map((s, i) => (
            <Reveal key={s.n} delay={i * 0.1}>
              <article
                onMouseMove={trackSpotlight}
                className="spotlight ring-gradient group flex h-full flex-col overflow-hidden rounded-3xl bg-ink-900/60"
              >
                <div className="relative h-48 overflow-hidden border-b border-line bg-ink-950/50">{s.visual}</div>
                <div className="flex flex-1 flex-col p-6 sm:p-7">
                  <div className="mb-4 flex items-center justify-between">
                    <span className="grid size-10 place-items-center rounded-xl bg-tint/[0.05] text-iris-soft ring-1 ring-tint/10">
                      <s.icon className="size-5" />
                    </span>
                    <span className="font-mono text-xs text-fg-dim">{s.n}</span>
                  </div>
                  <h3 className="text-xl font-semibold tracking-tight">{s.title}</h3>
                  <p className="mt-2.5 text-[15px] leading-relaxed text-fg-muted">{s.body}</p>
                </div>
              </article>
            </Reveal>
          ))}
        </div>
      </div>
    </section>
  );
}

function CaptureVisual() {
  const bars = Array.from({ length: 36 });
  return (
    <div className="absolute inset-0 flex flex-col items-center justify-center gap-5 px-6">
      <div className="flex h-20 w-full items-center justify-center gap-[3px]">
        {bars.map((_, i) => {
          const speech = i > 6 && i < 28;
          return (
            <motion.span
              key={i}
              className={`w-[3px] rounded-full ${speech ? "bg-gradient-to-t from-iris to-sky" : "bg-tint/15"}`}
              animate={{ height: speech ? ["20%", `${40 + ((i * 37) % 60)}%`, "25%"] : ["8%", "12%", "8%"] }}
              transition={{ duration: 1.1 + (i % 5) * 0.12, repeat: Infinity, ease: "easeInOut", delay: (i % 7) * 0.08 }}
            />
          );
        })}
      </div>
      <div className="flex w-full items-center justify-between font-mono text-[10.5px] text-fg-dim">
        <span>silence · skipped</span>
        <span className="rounded-full bg-mint/10 px-2 py-0.5 text-mint">· speech</span>
        <span>silence · skipped</span>
      </div>
    </div>
  );
}

function TranscribeVisual() {
  const lines = [
    { t: "So tell me, aapka last project kya tha?", c: "text-fg" },
    { t: "And how big was the team?", c: "text-fg/80" },
    { t: "Transcribing…", c: "italic text-fg-dim" },
  ];
  return (
    <div className="absolute inset-0 flex flex-col justify-center gap-2.5 px-6">
      {lines.map((l, i) => (
        <motion.div
          key={i}
          initial={{ opacity: 0, x: -10 }}
          whileInView={{ opacity: 1, x: 0 }}
          viewport={{ once: true }}
          transition={{ delay: 0.2 + i * 0.25, duration: 0.6 }}
          className="flex items-start gap-2 text-[13px]"
        >
          <AudioLines className="mt-0.5 size-3.5 shrink-0 text-sky" />
          <span className={l.c}>{l.t}</span>
        </motion.div>
      ))}
    </div>
  );
}

function AnswerVisual() {
  return (
    <div className="absolute inset-0 flex items-center justify-center px-6">
      <div className="w-full rounded-2xl border border-line bg-ink-900/80 p-4 shadow-[0_20px_50px_-20px_rgb(139_124_255/0.5)]">
        <div className="mb-2 font-mono text-[10px] uppercase tracking-[0.16em] text-fg-dim">Suggested answer</div>
        <div className="space-y-1.5">
          {[100, 88, 94].map((w, i) => (
            <motion.div
              key={i}
              className="h-2 rounded-full bg-gradient-to-r from-iris/70 to-sky/50"
              initial={{ width: 0 }}
              whileInView={{ width: `${w}%` }}
              viewport={{ once: true }}
              transition={{ delay: 0.3 + i * 0.25, duration: 0.9, ease: [0.16, 1, 0.3, 1] }}
            />
          ))}
        </div>
        <div className="mt-3 flex flex-wrap gap-1.5">
          {["resume.pdf", "job-description.docx", "background"].map((d) => (
            <span key={d} className="rounded-md border border-line bg-tint/[0.03] px-1.5 py-0.5 font-mono text-[10px] text-fg-muted">
              {d}
            </span>
          ))}
        </div>
      </div>
    </div>
  );
}
