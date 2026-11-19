"use client";

import { useState } from "react";
import { AnimatePresence, motion, useReducedMotion } from "motion/react";
import { Briefcase, Code2, Handshake, Languages, Lock, Sparkles } from "lucide-react";
import { Reveal, SectionHeading, Serif } from "./ui";

const DURATION = 7; // seconds per tab

const cases = [
  {
    icon: Briefcase,
    title: "Job interviews",
    blurb: "Introductions, project deep-dives and STAR stories drawn from your resume.",
    question: "So, tell me a little about yourself.",
    answer:
      "I'm a backend engineer with four years in payments. Most recently I led the move of our order service to an event-driven design, and I enjoy owning systems end to end, from design reviews to on-call.",
    sources: ["resume.pdf", "background"],
  },
  {
    icon: Code2,
    title: "Technical rounds",
    blurb: "Crisp explanations with code blocks when a concept needs one.",
    question: "What's the difference between a process and a thread?",
    answer:
      "A process has its own memory space. Threads live inside a process and share its memory, so they're cheaper to create and switch between, but you need locks or other synchronisation to share data safely.",
    sources: ["general knowledge"],
  },
  {
    icon: Handshake,
    title: "Client & stakeholder calls",
    blurb: "Put product facts in Background and answer follow-ups without digging through docs.",
    question: "Does your platform support single sign-on today?",
    answer:
      "Yes. SAML-based SSO is available on the current release, and SCIM provisioning is in progress. I can share the setup guide after the call. Missing detail: SCIM release date [confirm].",
    sources: ["background"],
  },
  {
    icon: Languages,
    title: "Hinglish conversations",
    blurb: "Understands mixed speech and answers in English, Hindi or Roman Hinglish.",
    question: "Aap caching ke liye Redis kyun choose karoge?",
    answer:
      "Redis in-memory hai, isliye reads bahut fast hote hain. TTL support built-in hai, aur sorted sets ya pub/sub jaise data structures bhi milte hain, jo leaderboards aur notifications mein kaam aate hain.",
    sources: ["Answer language: Hinglish"],
  },
];

export function UseCases() {
  const [active, setActive] = useState(0);
  const [paused, setPaused] = useState(false);
  const reduce = useReducedMotion();
  const c = cases[active];

  return (
    <section id="use-cases" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="pointer-events-none absolute left-[-10%] top-1/3 -z-10 h-[480px] w-[480px] rounded-full bg-iris/10 blur-[140px] glow-opacity" />
      <div className="mx-auto max-w-6xl px-4 sm:px-6">
        <SectionHeading
          eyebrow="Use cases"
          title={
            <>
              One assistant, <Serif>every kind of call.</Serif>
            </>
          }
          sub="Whatever the conversation, the question shows up on its own and the answer is waiting before you've finished nodding."
        />

        <div
          className="mt-16 grid items-start gap-6 lg:grid-cols-[0.9fr_1.1fr]"
          onMouseEnter={() => setPaused(true)}
          onMouseLeave={() => setPaused(false)}
        >
          <div className="flex flex-col gap-2" role="tablist" aria-label="Use cases">
            {cases.map((u, i) => {
              const on = i === active;
              return (
                <button
                  key={u.title}
                  role="tab"
                  aria-selected={on}
                  type="button"
                  onClick={() => setActive(i)}
                  className={`group relative overflow-hidden rounded-2xl border p-5 text-left transition-all duration-300 ${
                    on
                      ? "border-line-strong bg-ink-900 shadow-[var(--card-shadow)]"
                      : "border-transparent hover:bg-tint/[0.03]"
                  }`}
                >
                  <div className="flex items-center gap-3">
                    <span
                      className={`grid size-9 place-items-center rounded-xl transition-colors ${
                        on ? "bg-iris text-white" : "bg-tint/[0.05] text-fg-muted"
                      }`}
                    >
                      <u.icon className="size-[18px]" />
                    </span>
                    <span className={`font-semibold tracking-tight ${on ? "text-fg" : "text-fg-muted"}`}>{u.title}</span>
                  </div>
                  <AnimatePresence initial={false}>
                    {on && (
                      <motion.p
                        initial={{ height: 0, opacity: 0 }}
                        animate={{ height: "auto", opacity: 1 }}
                        exit={{ height: 0, opacity: 0 }}
                        transition={{ duration: 0.35, ease: [0.16, 1, 0.3, 1] }}
                        className="overflow-hidden pl-12 text-[14.5px] leading-relaxed text-fg-muted"
                      >
                        <span className="block pt-2">{u.blurb}</span>
                      </motion.p>
                    )}
                  </AnimatePresence>
                  {on && !reduce && (
                    <span
                      key={`bar-${active}`}
                      className="absolute inset-x-0 bottom-0 h-[2px] origin-left bg-gradient-to-r from-iris via-sky to-mint"
                      style={{
                        animation: `progress-fill ${DURATION}s linear forwards`,
                        animationPlayState: paused ? "paused" : "running",
                      }}
                      onAnimationEnd={() => setActive((a) => (a + 1) % cases.length)}
                    />
                  )}
                </button>
              );
            })}
          </div>

          <Reveal className="lg:sticky lg:top-28">
            <div className="force-dark ring-gradient relative overflow-hidden rounded-[24px] bg-[#0b0b14] p-1.5 shadow-[0_40px_100px_-30px_rgb(40_30_120/0.5)]">
              <div className="pointer-events-none absolute -right-20 -top-20 size-64 rounded-full bg-iris/30 blur-[80px]" />
              <div className="relative rounded-[19px] border border-line bg-ink-900/80">
                <div className="flex items-center justify-between border-b border-line px-5 py-3">
                  <span className="flex items-center gap-2 text-[13px] font-medium text-fg">
                    <Lock className="size-3.5 text-mint" /> Private popup
                  </span>
                  <span className="flex items-center gap-1.5 rounded-full border border-mint/25 bg-mint/10 px-2.5 py-1 text-[11px] text-mint">
                    <span className="size-1.5 rounded-full bg-mint" /> Hidden
                  </span>
                </div>

                <div className="min-h-[300px] px-5 py-5 sm:min-h-[280px]">
                  <AnimatePresence mode="wait">
                    <motion.div
                      key={active}
                      initial={{ opacity: 0, y: 12 }}
                      animate={{ opacity: 1, y: 0 }}
                      exit={{ opacity: 0, y: -12 }}
                      transition={{ duration: 0.35 }}
                    >
                      <div className="mb-1.5 flex items-center justify-between">
                        <span className="font-mono text-[10px] uppercase tracking-[0.16em] text-fg-dim">Question</span>
                        <span className="flex items-center gap-1 text-[11px] text-iris-soft">
                          <Sparkles className="size-3" /> detected
                        </span>
                      </div>
                      <p className="text-[17px] font-medium leading-snug text-fg">{c.question}</p>

                      <div className="my-5 h-px bg-gradient-to-r from-transparent via-line-strong to-transparent" />

                      <span className="font-mono text-[10px] uppercase tracking-[0.16em] text-fg-dim">Suggested answer</span>
                      <p className="mt-2 text-[15px] leading-relaxed text-fg/90">
                        {c.answer.split(" ").map((w, i) => (
                          <motion.span
                            key={i}
                            initial={reduce ? false : { opacity: 0, filter: "blur(4px)" }}
                            animate={{ opacity: 1, filter: "blur(0px)" }}
                            transition={{ delay: 0.15 + i * 0.025, duration: 0.3 }}
                          >
                            {w}{" "}
                          </motion.span>
                        ))}
                      </p>

                      <div className="mt-5 flex flex-wrap items-center gap-2">
                        <span className="text-[11px] text-fg-dim">Using</span>
                        {c.sources.map((s) => (
                          <span
                            key={s}
                            className="rounded-md border border-line bg-tint/[0.04] px-2 py-0.5 font-mono text-[10.5px] text-fg-muted"
                          >
                            {s}
                          </span>
                        ))}
                      </div>
                    </motion.div>
                  </AnimatePresence>
                </div>
              </div>
            </div>
          </Reveal>
        </div>
      </div>
    </section>
  );
}
