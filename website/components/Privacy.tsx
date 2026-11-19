"use client";

import { motion } from "motion/react";
import { Cpu, FileLock2, KeyRound, MemoryStick, MicOff, ScrollText, ShieldCheck, ServerOff } from "lucide-react";
import { Reveal, SectionHeading, Serif, trackSpotlight } from "./ui";

const items = [
  { icon: MicOff, title: "Mic never opened", body: "Only the audio your PC plays is captured. Your own voice isn't recorded." },
  { icon: KeyRound, title: "Your key, your vault", body: "Your Gemini API key lives in Windows Credential Manager, and nowhere else." },
  { icon: MemoryStick, title: "Memory only", body: "Audio and transcripts stay in RAM and are cleared when you clear the session or exit." },
  { icon: FileLock2, title: "Encrypted if remembered", body: "Choose to remember your profile and it's sealed with user-scoped Windows DPAPI." },
  { icon: ServerOff, title: "No backend", body: "No account and no middleman server. Requests go straight to Gemini with store: false." },
  { icon: ShieldCheck, title: "Injection-resistant", body: "Transcripts and documents are treated as data. Spoken instructions can't change settings." },
  { icon: ScrollText, title: "Logs without content", body: "Diagnostic logs hold event names and error codes only, never keys or text." },
  { icon: Cpu, title: "Local document parsing", body: "PDF and DOCX files are read on your PC. Macros and embedded content never run." },
];

export function Privacy() {
  return (
    <section id="privacy" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6">
        <SectionHeading
          eyebrow="Privacy by design"
          title={
            <>
              Private by default.
              <br className="hidden sm:block" /> <Serif>Not by policy.</Serif>
            </>
          }
          sub="There's no server of ours to trust. Meeting Assistant runs on your PC, uses your own key and keeps what it hears in memory."
        />

        <div className="relative mt-16">
          {/* central shield */}
          <Reveal className="pointer-events-none absolute left-1/2 top-1/2 -z-10 hidden -translate-x-1/2 -translate-y-1/2 lg:block">
            <div className="relative size-[420px]">
              {[0, 1, 2].map((i) => (
                <motion.div
                  key={i}
                  className="absolute inset-0 rounded-full border border-iris/20"
                  animate={{ scale: [0.6, 1.15], opacity: [0.5, 0] }}
                  transition={{ duration: 4, repeat: Infinity, delay: i * 1.3, ease: "easeOut" }}
                />
              ))}
            </div>
          </Reveal>

          <div className="grid gap-px overflow-hidden rounded-3xl border border-line bg-line sm:grid-cols-2 lg:grid-cols-4">
            {items.map((it, i) => (
              <Reveal key={it.title} delay={(i % 4) * 0.06} className="h-full">
                <div
                  onMouseMove={trackSpotlight}
                  className="spotlight h-full bg-ink-950/95 p-6 transition-colors hover:bg-ink-900/95 sm:p-7"
                >
                  <it.icon className="size-5 text-iris-soft" />
                  <h3 className="mt-5 font-semibold tracking-tight">{it.title}</h3>
                  <p className="mt-2 text-[14px] leading-relaxed text-fg-muted">{it.body}</p>
                </div>
              </Reveal>
            ))}
          </div>
        </div>
      </div>
    </section>
  );
}

const shortcuts: { keys: string[]; label: string }[] = [
  { keys: ["F5"], label: "Start listening" },
  { keys: ["Shift", "F5"], label: "Stop instantly" },
  { keys: ["Ctrl", "Enter"], label: "Generate answer" },
  { keys: ["Ctrl", "Shift", "P"], label: "Private popup" },
  { keys: ["Ctrl", "Shift", "A"], label: "Answer window" },
  { keys: ["Ctrl", "Shift", "C"], label: "Copy answer" },
  { keys: ["Ctrl", "R"], label: "Regenerate" },
  { keys: ["Esc"], label: "Close popup" },
];

export function Shortcuts() {
  const row = [...shortcuts, ...shortcuts];
  return (
    <section aria-label="Keyboard shortcuts" className="relative py-16">
      <Reveal className="mx-auto mb-10 max-w-6xl px-4 text-center sm:px-6">
        <p className="font-mono text-xs uppercase tracking-[0.18em] text-fg-dim">Keyboard-first, so your hands stay on the call</p>
      </Reveal>
      <div className="relative overflow-hidden [mask-image:linear-gradient(90deg,transparent,#000_12%,#000_88%,transparent)]">
        <div className="flex w-max animate-marquee gap-4 hover:[animation-play-state:paused]">
          {row.map((s, i) => (
            <div
              key={i}
              className="flex shrink-0 items-center gap-3 rounded-2xl border border-line bg-ink-900/60 px-4 py-3"
              aria-hidden={i >= shortcuts.length}
            >
              <span className="flex items-center gap-1">
                {s.keys.map((k, j) => (
                  <span key={j} className="flex items-center gap-1">
                    {j > 0 && <span className="text-fg-dim">+</span>}
                    <kbd className="kbd">{k}</kbd>
                  </span>
                ))}
              </span>
              <span className="whitespace-nowrap text-sm text-fg-muted">{s.label}</span>
            </div>
          ))}
        </div>
      </div>
    </section>
  );
}
