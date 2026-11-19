"use client";

import { useEffect, useState } from "react";
import { AnimatePresence, motion, useReducedMotion } from "motion/react";
import { Eye, EyeOff, Info, Lock, MonitorUp } from "lucide-react";
import { Reveal, SectionHeading, Serif } from "./ui";

type View = "you" | "them";

export function Stealth() {
  const [view, setView] = useState<View>("you");
  const [auto, setAuto] = useState(true);
  const reduce = useReducedMotion();

  useEffect(() => {
    if (!auto || reduce) return;
    const t = setInterval(() => setView((v) => (v === "you" ? "them" : "you")), 3200);
    return () => clearInterval(t);
  }, [auto, reduce]);

  const pick = (v: View) => {
    setAuto(false);
    setView(v);
  };

  return (
    <section id="stealth" className="relative scroll-mt-24 overflow-hidden py-20 sm:py-28">
      <div className="pointer-events-none absolute right-[-10%] top-20 -z-10 h-[520px] w-[520px] rounded-full bg-mint/10 blur-[140px]" />
      <div className="mx-auto grid max-w-6xl items-center gap-14 px-4 sm:px-6 lg:grid-cols-[1fr_1.15fr]">
        <div>
          <SectionHeading
            align="left"
            eyebrow="Screen share"
            title={
              <>
                Share your screen.
                <br />
                <Serif>Keep your notes.</Serif>
              </>
            }
            sub="The private popup asks Windows to leave it out of every capture. You still see it on your monitor, but Zoom, Teams, Google Meet, OBS and Snipping Tool don't, even when you share your entire screen."
          />

          <Reveal delay={0.1} className="mt-8 inline-flex rounded-full border border-line bg-ink-900/70 p-1">
            {(
              [
                { v: "you", label: "On your monitor", icon: Eye },
                { v: "them", label: "In the meeting", icon: EyeOff },
              ] as const
            ).map((o) => (
              <button
                key={o.v}
                type="button"
                onClick={() => pick(o.v)}
                aria-pressed={view === o.v}
                className="relative flex items-center gap-2 rounded-full px-4 py-2 text-sm"
              >
                {view === o.v && (
                  <motion.span
                    layoutId="stealth-pill"
                    className="absolute inset-0 rounded-full bg-inverse"
                    transition={{ type: "spring", stiffness: 400, damping: 34 }}
                  />
                )}
                <span className={`relative flex items-center gap-2 ${view === o.v ? "text-on-inverse" : "text-fg-muted"}`}>
                  <o.icon className="size-4" />
                  {o.label}
                </span>
              </button>
            ))}
          </Reveal>

          <Reveal delay={0.15} className="mt-8 space-y-3">
            {[
              "Protection covers the popup only. Minimise the main and answer windows before sharing your entire screen.",
              "On Windows 10 builds older than 2004, viewers see a black box instead. The badge turns amber to tell you.",
              "Nothing hides a window from a camera or phone pointed at your screen.",
            ].map((t) => (
              <p key={t} className="flex gap-3 text-[14px] leading-relaxed text-fg-muted">
                <Info className="mt-0.5 size-4 shrink-0 text-fg-dim" />
                {t}
              </p>
            ))}
          </Reveal>
        </div>

        <Reveal delay={0.1}>
          <div
            className={`relative overflow-hidden rounded-[24px] p-[2px] transition-colors duration-500 ${
              view === "them" ? "bg-[#ff5f57]/70" : "bg-line-strong"
            }`}
          >
            <div className="force-dark relative aspect-[4/3] overflow-hidden rounded-[22px] bg-[radial-gradient(120%_80%_at_20%_0%,#2a2350_0%,#0d0d1a_55%,#07070c_100%)]">
              {/* label */}
              <div className="absolute left-1/2 top-3 z-20 -translate-x-1/2">
                <AnimatePresence mode="wait">
                  <motion.div
                    key={view}
                    initial={{ opacity: 0, y: -6 }}
                    animate={{ opacity: 1, y: 0 }}
                    exit={{ opacity: 0, y: -6 }}
                    className={`flex items-center gap-1.5 rounded-full px-3 py-1 text-[11px] font-medium backdrop-blur ${
                      view === "them" ? "bg-[#ff5f57]/20 text-[#ffb0ab]" : "bg-tint/10 text-fg"
                    }`}
                  >
                    {view === "them" ? <MonitorUp className="size-3.5" /> : <Eye className="size-3.5" />}
                    {view === "them" ? "What participants see" : "What you see"}
                  </motion.div>
                </AnimatePresence>
              </div>

              {/* editor window */}
              <div className="absolute left-[6%] top-[14%] h-[72%] w-[70%] overflow-hidden rounded-xl border border-tint/10 bg-[#0f0f1a]/95 shadow-2xl">
                <div className="flex items-center gap-1.5 border-b border-tint/5 px-3 py-2">
                  <span className="size-2 rounded-full bg-tint/15" />
                  <span className="size-2 rounded-full bg-tint/15" />
                  <span className="size-2 rounded-full bg-tint/15" />
                  <span className="ml-2 font-mono text-[10px] text-fg-dim">solution.ts</span>
                </div>
                <div className="space-y-1.5 p-3 font-mono text-[10px] leading-relaxed sm:text-[11px]">
                  {[
                    ["text-iris-soft", "export function lru(cap: number) {"],
                    ["text-fg-muted", "  const map = new Map<string, number>();"],
                    ["text-fg-muted", "  return {"],
                    ["text-sky", "    get(k: string) {"],
                    ["text-fg-muted", "      if (!map.has(k)) return -1;"],
                    ["text-fg-muted", "      const v = map.get(k)!;"],
                    ["text-fg-muted", "      map.delete(k); map.set(k, v);"],
                    ["text-fg-muted", "      return v;"],
                    ["text-sky", "    },"],
                  ].map(([c, t], i) => (
                    <div key={i} className={`${c} whitespace-pre`}>
                      <span className="mr-3 text-fg-dim/60">{i + 1}</span>
                      {t}
                    </div>
                  ))}
                </div>
              </div>

              {/* popup */}
              <motion.div
                animate={
                  view === "you"
                    ? { opacity: 1, scale: 1, filter: "blur(0px)" }
                    : { opacity: 0, scale: 0.94, filter: "blur(10px)" }
                }
                transition={{ duration: 0.55, ease: [0.16, 1, 0.3, 1] }}
                className="absolute bottom-[8%] right-[5%] w-[48%] rounded-xl border border-mint/25 bg-[#0b0b14]/95 p-3 shadow-[0_20px_60px_-10px_rgb(0_0_0/0.9),0_0_40px_-12px_rgb(62_230_168/0.5)]"
              >
                <div className="mb-2 flex items-center justify-between">
                  <span className="flex items-center gap-1 text-[10px] font-medium text-fg">
                    <Lock className="size-3 text-mint" /> Private
                  </span>
                  <span className="rounded-full bg-mint/15 px-1.5 py-0.5 text-[9px] text-mint">Hidden</span>
                </div>
                <p className="text-[10.5px] font-medium leading-snug text-fg sm:text-[11.5px]">
                  Why use a Map for an LRU cache?
                </p>
                <p className="mt-1.5 text-[10px] leading-relaxed text-fg-muted sm:text-[11px]">
                  A Map keeps insertion order, so deleting and re-setting a key moves it to the end. The first key is
                  always the least recently used.
                </p>
              </motion.div>

              {/* where it would be */}
              <AnimatePresence>
                {view === "them" && (
                  <motion.div
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1 }}
                    exit={{ opacity: 0 }}
                    className="absolute bottom-[8%] right-[5%] grid h-[30%] w-[48%] place-items-center rounded-xl border border-dashed border-tint/10"
                  >
                    <span className="font-mono text-[10px] text-fg-dim">nothing here</span>
                  </motion.div>
                )}
              </AnimatePresence>
            </div>
          </div>
        </Reveal>
      </div>
    </section>
  );
}
