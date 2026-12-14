"use client";

import { useState } from "react";
import { AnimatePresence, motion } from "motion/react";
import { ArrowRight, Download, Headphones, KeyRound, Play, Plus } from "lucide-react";
import { ButtonGhost, ButtonPrimary, Logo, Reveal, SectionHeading, Serif, Windows } from "./ui";
import { site } from "@/lib/site";

const steps = [
  {
    icon: Download,
    title: "Pick a plan & download",
    body: "Go monthly or yearly, then grab one portable, self-contained .exe. Nothing to install.",
  },
  {
    icon: KeyRound,
    title: "Add your Gemini key",
    body: "Create one in Google AI Studio, paste it into Settings and click Test Connection.",
  },
  {
    icon: Headphones,
    title: "Match Zoom's speaker",
    body: "Pick the same playback device Zoom uses. Test Audio shows the meter move.",
  },
  {
    icon: Play,
    title: "Press F5",
    body: "Start listening. Questions appear as they're asked, with answers ready to read.",
  },
];

export function GetStarted() {
  return (
    <section id="download" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6">
        <SectionHeading
          eyebrow="Get started"
          title={
            <>
              Ready in <Serif>under five minutes.</Serif>
            </>
          }
        />

        <div className="relative mt-16 grid gap-5 md:grid-cols-4">
          <div className="pointer-events-none absolute left-[12%] right-[12%] top-7 hidden h-px bg-gradient-to-r from-iris/0 via-iris/50 to-sky/0 md:block" />
          {steps.map((s, i) => (
            <Reveal key={s.title} delay={i * 0.08}>
              <div className="relative flex flex-col items-center text-center md:px-2">
                <span className="relative grid size-14 place-items-center rounded-2xl bg-ink-900 ring-1 ring-tint/10 shadow-[0_0_40px_-10px_rgb(139_124_255/0.6)]">
                  <s.icon className="size-6 text-iris-soft" />
                  <span className="absolute -right-2 -top-2 grid size-6 place-items-center rounded-full bg-inverse font-mono text-[11px] font-semibold text-on-inverse">
                    {i + 1}
                  </span>
                </span>
                <h3 className="mt-6 font-semibold tracking-tight">{s.title}</h3>
                <p className="mt-2 text-[14px] leading-relaxed text-fg-muted">{s.body}</p>
              </div>
            </Reveal>
          ))}
        </div>

        <Reveal delay={0.1} className="mt-14 flex flex-wrap items-center justify-center gap-x-8 gap-y-2 font-mono text-xs text-fg-dim">
          <span>Windows 10 (1809+) or Windows 11 · x64</span>
          <span>Portable, self-contained .exe</span>
          <a href={site.apiKeyUrl} target="_blank" rel="noreferrer" className="text-iris-soft hover:underline">
            Get a Gemini API key ↗
          </a>
        </Reveal>
      </div>
    </section>
  );
}

const faqs = [
  {
    q: "Do I need a Zoom plugin, bot or browser extension?",
    a: "No. Meeting Assistant captures what your PC plays with WASAPI loopback, so it works with Zoom, Teams, Meet or anything else that plays audio, including on headphones and Bluetooth.",
  },
  {
    q: "How does pricing work?",
    a: "Meeting Assistant is a paid app with monthly and yearly plans, and every feature is in both. Gemini usage is separate: it runs on your own API key and Google bills it to you directly. Some models have a rate-limited free tier. The app never turns on billing or switches models by itself. A Google AI Pro subscription doesn't include API quota.",
  },
  {
    q: "Will the answers make things up about me?",
    a: "The assistant is told never to invent your experience. When a fact is missing, the answer says so with a Missing detail note and a [placeholder]. When your documents disagree, it adds a Conflict note. Numbers that aren't in your documents are flagged too. Always read the answer before you use it.",
  },
  {
    q: "Can people on the call see the popup?",
    a: "On Windows 10 version 2004 or later and Windows 11, the private popup is excluded from screen capture, even when you share your entire screen. The badge shows the protection status. The main window and answer window aren't hidden, so minimise them before sharing. Test with a second device before you rely on it.",
  },
  {
    q: "What gets sent to Google?",
    a: "Speech segments (never silence), and if you turn profile context on, your applied resume, job description and background with each answer request. Requests use store: false. Your key is never part of any prompt.",
  },
  {
    q: "Does it work with Hindi and Hinglish?",
    a: "Yes. Auto-detect handles mixed speech well, or you can set English (India) + Hindi, English, or Hindi. Answers can be in English, Hindi (Devanagari) or Roman-script Hinglish.",
  },
  {
    q: "Is it OK to transcribe people?",
    a: "Get participants' permission before you transcribe them, and follow your local laws and any rules that apply to the meeting. Loopback captures all audio on the selected device, so mute anything else you don't want sent.",
  },
];

export function FAQ() {
  const [open, setOpen] = useState<number | null>(0);
  return (
    <section id="faq" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="mx-auto grid max-w-6xl gap-12 px-4 sm:px-6 lg:grid-cols-[0.8fr_1.2fr]">
        <div className="lg:sticky lg:top-32 lg:self-start">
          <SectionHeading
            align="left"
            eyebrow="FAQ"
            title={
              <>
                Questions, <Serif>answered.</Serif>
              </>
            }
            sub="Fittingly. Anything else is covered in the README that ships with the app."
          />
        </div>

        <div className="divide-y divide-line border-y border-line">
          {faqs.map((f, i) => {
            const isOpen = open === i;
            return (
              <div key={f.q}>
                <button
                  type="button"
                  onClick={() => setOpen(isOpen ? null : i)}
                  aria-expanded={isOpen}
                  className="flex w-full items-center justify-between gap-6 py-6 text-left"
                >
                  <span className={`text-[17px] font-medium tracking-tight transition-colors ${isOpen ? "text-fg" : "text-fg/85"}`}>
                    {f.q}
                  </span>
                  <span
                    className={`grid size-8 shrink-0 place-items-center rounded-full border border-line transition-all duration-300 ${
                      isOpen ? "rotate-45 bg-inverse text-on-inverse" : "text-fg-muted"
                    }`}
                  >
                    <Plus className="size-4" />
                  </span>
                </button>
                <AnimatePresence initial={false}>
                  {isOpen && (
                    <motion.div
                      initial={{ height: 0, opacity: 0 }}
                      animate={{ height: "auto", opacity: 1 }}
                      exit={{ height: 0, opacity: 0 }}
                      transition={{ duration: 0.35, ease: [0.16, 1, 0.3, 1] }}
                      className="overflow-hidden"
                    >
                      <p className="max-w-2xl pb-6 pr-12 text-[15px] leading-relaxed text-fg-muted">{f.a}</p>
                    </motion.div>
                  )}
                </AnimatePresence>
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
}

export function FinalCTA() {
  return (
    <section className="relative px-4 pb-24 pt-8 sm:px-6">
      <Reveal className="mx-auto max-w-6xl">
        <div className="ring-gradient relative overflow-hidden rounded-[32px] bg-ink-900 px-6 py-20 text-center sm:px-16 sm:py-28">
          <div className="pointer-events-none absolute inset-0">
            <div className="bg-grid absolute inset-0 opacity-60" />
            <div className="absolute left-1/2 top-full h-[500px] w-[900px] -translate-x-1/2 -translate-y-1/2 animate-aurora rounded-full bg-[conic-gradient(from_90deg,#8b7cff,#5cc8ff,#3ee6a8,#8b7cff)] aurora-opacity blur-[100px]" />
          </div>
          <div className="relative">
            <h2 className="mx-auto max-w-3xl text-balance text-4xl font-semibold leading-[1.02] tracking-[-0.04em] sm:text-6xl">
              Walk into your next call <Serif>prepared.</Serif>
            </h2>
            <p className="mx-auto mt-6 max-w-xl text-lg text-fg-muted">
              Monthly or yearly. Your key, your PC, your story.
            </p>
            <div className="mt-10 flex flex-col items-center justify-center gap-3 sm:flex-row">
              <ButtonPrimary href="#pricing">
                Get Meeting Assistant <ArrowRight className="size-4" />
              </ButtonPrimary>
              <ButtonGhost href={site.downloadUrl}>
                <Windows className="size-4" /> Already a member? Download
              </ButtonGhost>
            </div>
          </div>
        </div>
      </Reveal>
    </section>
  );
}

export function Footer() {
  return (
    <footer className="border-t border-line px-4 py-12 sm:px-6">
      <div className="mx-auto flex max-w-6xl flex-col gap-8 md:flex-row md:items-start md:justify-between">
        <div className="max-w-sm">
          <Logo />
          <p className="mt-4 text-sm leading-relaxed text-fg-dim">
            A private companion for your calls. Get participants&apos; permission before you transcribe them. Not
            affiliated with Zoom, Microsoft or Google.
          </p>
        </div>
        <div className="flex gap-x-14 gap-y-3 text-sm">
          <div className="grid gap-y-3">
            {[
              ["How it works", "#how"],
              ["Features", "#features"],
              ["Pricing", "#pricing"],
              ["FAQ", "#faq"],
            ].map(([l, h]) => (
              <a key={h} href={h} className="text-fg-muted transition-colors hover:text-fg">
                {l}
              </a>
            ))}
          </div>
          <div className="grid gap-y-3">
            {[
              ["Terms", "/terms"],
              ["Privacy", "/privacy"],
              ["Refunds", "/refund"],
              ["Contact", "/contact"],
            ].map(([l, h]) => (
              <a key={h} href={h} className="text-fg-muted transition-colors hover:text-fg">
                {l}
              </a>
            ))}
          </div>
        </div>
      </div>
      <div className="mx-auto mt-10 flex max-w-6xl items-center justify-between border-t border-line pt-6 font-mono text-xs text-fg-dim">
        <span>© {new Date().getFullYear()} Meeting Assistant</span>
        <span>Windows &amp; macOS</span>
      </div>
    </footer>
  );
}
