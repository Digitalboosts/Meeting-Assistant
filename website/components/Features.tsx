"use client";

import { motion } from "motion/react";
import {
  AppWindow,
  BadgeCheck,
  FileText,
  Gauge,
  Hand,
  MessageCircleQuestion,
  ScanSearch,
  Zap,
} from "lucide-react";
import type { ReactNode } from "react";
import { Reveal, SectionHeading, Serif, trackSpotlight } from "./ui";

export function Features() {
  return (
    <section id="features" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="pointer-events-none absolute left-1/2 top-1/3 -z-10 h-[500px] w-[800px] -translate-x-1/2 rounded-full bg-sky/10 blur-[140px]" />
      <div className="mx-auto max-w-6xl px-4 sm:px-6">
        <SectionHeading
          eyebrow="Features"
          title={
            <>
              Built for the moments
              <br className="hidden sm:block" /> you <Serif>can&apos;t</Serif> pause.
            </>
          }
          sub="Every detail is there to keep you present in the conversation, not staring at a second screen."
        />

        <div className="mt-16 grid auto-rows-[minmax(0,auto)] gap-5 md:grid-cols-6">
          {/* Grounded answers — large */}
          <Card className="md:col-span-4 md:row-span-2" delay={0}>
            <CardHead
              icon={FileText}
              title="Grounded in your story"
              body="Upload your resume (PDF, DOCX or TXT), paste the job description and add the details the resume leaves out. Answers explain your projects, map them to the role and draft STAR stories. They never invent employers, titles or metrics."
            />
            <div className="mt-7 grid gap-3 sm:grid-cols-[1fr_1.4fr]">
              <div className="space-y-2">
                {[
                  { n: "Resume", f: "resume.pdf", c: "text-iris-soft" },
                  { n: "Job description", f: "senior-eng.docx", c: "text-sky" },
                  { n: "Background", f: "projects, my exact role", c: "text-mint" },
                ].map((d, i) => (
                  <motion.div
                    key={d.n}
                    initial={{ opacity: 0, y: 8 }}
                    whileInView={{ opacity: 1, y: 0 }}
                    viewport={{ once: true }}
                    transition={{ delay: 0.15 + i * 0.12 }}
                    className="flex items-center gap-3 rounded-xl border border-line bg-tint/[0.025] px-3 py-2.5"
                  >
                    <FileText className={`size-4 ${d.c}`} />
                    <div className="min-w-0">
                      <div className="text-[13px] font-medium">{d.n}</div>
                      <div className="truncate font-mono text-[10.5px] text-fg-dim">{d.f}</div>
                    </div>
                    <BadgeCheck className="ml-auto size-4 text-mint/80" />
                  </motion.div>
                ))}
              </div>
              <div className="rounded-2xl border border-line bg-ink-950/60 p-4 text-[13px] leading-relaxed">
                <div className="mb-2 font-mono text-[10px] uppercase tracking-[0.16em] text-fg-dim">
                  “What was your contribution?”
                </div>
                <p className="text-fg/90">
                  I owned the retry pipeline end to end, from the queue design to the alerting. Another engineer built the
                  dashboard. We cut on-call pages by <span className="rounded bg-tint/10 px-1 font-mono">[metric]</span>.
                </p>
                <p className="mt-3 rounded-lg border border-amber/25 bg-amber/10 px-2.5 py-1.5 text-[11.5px] text-amber">
                  Missing detail: the page reduction isn&apos;t in your documents.
                </p>
              </div>
            </div>
            <div className="mt-auto pt-7">
              <div className="flex flex-wrap gap-2 border-t border-line pt-5">
                {["Introductions", "STAR stories", "Project deep-dives", "Role fit", "Follow-ups", "Conflict notes"].map((t) => (
                  <span key={t} className="rounded-full border border-line bg-tint/[0.03] px-3 py-1 text-[12px] text-fg-muted">
                    {t}
                  </span>
                ))}
              </div>
            </div>
          </Card>

          {/* Fact check */}
          <Card className="md:col-span-2" delay={0.08}>
            <CardHead
              icon={ScanSearch}
              title="Fact check, built in"
              body="Any number in an answer that isn't in your documents gets flagged before you say it."
            />
            <div className="mt-5 rounded-xl border border-amber/25 bg-amber/[0.07] px-3 py-2.5 font-mono text-[12px] text-amber">
              ⚠ Check before saying: 18%
            </div>
          </Card>

          {/* Languages */}
          <Card className="md:col-span-2" delay={0.12}>
            <CardHead
              icon={MessageCircleQuestion}
              title="Speaks Hinglish"
              body="Auto-detect the spoken language. Answer in English, Hindi (Devanagari) or Roman Hinglish."
            />
            <div className="mt-5 flex flex-wrap gap-2">
              {["English", "हिन्दी", "Hinglish", "Auto-detect"].map((l, i) => (
                <span
                  key={l}
                  className={`rounded-full border px-3 py-1 text-[12px] ${
                    i === 2 ? "border-iris/40 bg-iris/15 text-iris-soft" : "border-line bg-tint/[0.03] text-fg-muted"
                  }`}
                >
                  {l}
                </span>
              ))}
            </div>
          </Card>

          {/* Modes */}
          <Card className="md:col-span-3" delay={0.05}>
            <CardHead
              icon={Hand}
              title="Manual or automatic"
              body="In Manual mode, detected questions land in an editable box and you choose when to generate. Automatic mode answers each completed question once, including requests like “Explain closures”."
            />
            <ModeToggle />
          </Card>

          {/* Live mode */}
          <Card className="md:col-span-3" delay={0.1}>
            <CardHead
              icon={Zap}
              title="Utterance or Live"
              body="Get a clean line after each pause, or stream partial text while people speak with the Gemini Live API."
            />
            <div className="mt-5 space-y-1.5 text-[13px]">
              <p className="text-fg">Rahul: So how would you scale this to a million users?</p>
              <p className="italic text-fg-dim">
                Rahul: And what about the database lay
                <span className="ml-0.5 inline-block h-[1em] w-[2px] translate-y-[2px] animate-blink bg-sky" />
              </p>
            </div>
          </Card>

          {/* Answer window */}
          <Card className="md:col-span-2" delay={0.05}>
            <CardHead
              icon={AppWindow}
              title="A window that fits you"
              body="A resizable answer window with its own Copy, Regenerate, text size and Always-on-top. It remembers where you left it."
            />
          </Card>

          {/* Ask anything */}
          <Card className="md:col-span-2" delay={0.1}>
            <CardHead
              icon={MessageCircleQuestion}
              title="Ask anything"
              body="Type your own question in the popup and press Enter. It uses the same model, profile and answer settings."
            />
          </Card>

          {/* Cost */}
          <Card className="md:col-span-2" delay={0.15}>
            <CardHead
              icon={Gauge}
              title="Costs you can see"
              body="The status bar shows real token usage reported by Gemini. Retries never double-bill on a timeout."
            />
          </Card>
        </div>
      </div>
    </section>
  );
}

function Card({ children, className = "", delay = 0 }: { children: ReactNode; className?: string; delay?: number }) {
  return (
    <Reveal delay={delay} className={className}>
      <div
        onMouseMove={trackSpotlight}
        className="spotlight ring-gradient flex h-full flex-col rounded-3xl bg-ink-900/60 p-6 transition-colors hover:bg-ink-900/80 sm:p-7"
      >
        {children}
      </div>
    </Reveal>
  );
}

function CardHead({ icon: Icon, title, body }: { icon: typeof FileText; title: string; body: string }) {
  return (
    <>
      <span className="mb-5 grid size-10 place-items-center rounded-xl bg-tint/[0.05] text-iris-soft ring-1 ring-tint/10">
        <Icon className="size-5" />
      </span>
      <h3 className="text-lg font-semibold tracking-tight">{title}</h3>
      <p className="mt-2 text-[14.5px] leading-relaxed text-fg-muted">{body}</p>
    </>
  );
}

function ModeToggle() {
  return (
    <div className="mt-5 inline-flex rounded-full border border-line bg-ink-950/60 p-1 text-[12.5px]">
      <span className="rounded-full bg-inverse px-3.5 py-1.5 font-medium text-on-inverse">Manual</span>
      <span className="px-3.5 py-1.5 text-fg-muted">Automatic</span>
    </div>
  );
}
