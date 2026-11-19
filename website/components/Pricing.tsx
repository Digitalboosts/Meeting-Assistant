"use client";

import { useState } from "react";
import { AnimatePresence, motion } from "motion/react";
import { ArrowRight, Check, KeyRound } from "lucide-react";
import { Reveal, SectionHeading, Serif, Windows } from "./ui";
import { formatPrice, pricing, site, yearlySavingsPct } from "@/lib/site";

type Billing = "monthly" | "yearly";

export function Pricing() {
  const [billing, setBilling] = useState<Billing>("yearly");
  const yearly = billing === "yearly";
  const perMonth = yearly ? pricing.yearly.price / 12 : pricing.monthly.price;
  const checkout = yearly ? pricing.yearly.checkoutUrl : pricing.monthly.checkoutUrl;

  return (
    <section id="pricing" className="relative scroll-mt-24 py-20 sm:py-28">
      <div className="pointer-events-none absolute left-1/2 top-1/2 -z-10 h-[600px] w-[900px] -translate-x-1/2 -translate-y-1/2 rounded-full bg-[conic-gradient(from_120deg,#8b7cff,#5cc8ff,#3ee6a8,#8b7cff)] blur-[160px] aurora-opacity" />
      <div className="mx-auto max-w-6xl px-4 sm:px-6">
        <SectionHeading
          eyebrow="Pricing"
          title={
            <>
              One plan. <Serif>Everything included.</Serif>
            </>
          }
          sub="Every feature, on every plan. Pay monthly, or go yearly and save."
        />

        {/* billing toggle */}
        <Reveal delay={0.05} className="mt-10 flex justify-center">
          <div className="relative inline-flex rounded-full border border-line bg-ink-900/80 p-1 shadow-[var(--card-shadow)] backdrop-blur">
            {(["monthly", "yearly"] as const).map((b) => (
              <button
                key={b}
                type="button"
                onClick={() => setBilling(b)}
                aria-pressed={billing === b}
                className="relative flex items-center gap-2 rounded-full px-5 py-2 text-sm font-medium"
              >
                {billing === b && (
                  <motion.span
                    layoutId="billing-pill"
                    className="absolute inset-0 rounded-full bg-inverse"
                    transition={{ type: "spring", stiffness: 420, damping: 34 }}
                  />
                )}
                <span className={`relative capitalize ${billing === b ? "text-on-inverse" : "text-fg-muted"}`}>{b}</span>
                {b === "yearly" && yearlySavingsPct > 0 && (
                  <span className="relative rounded-full bg-mint/15 px-2 py-0.5 text-[11px] font-semibold text-mint">
                    Save {yearlySavingsPct}%
                  </span>
                )}
              </button>
            ))}
          </div>
        </Reveal>

        <div className="mx-auto mt-10 grid max-w-5xl gap-5 lg:grid-cols-[1.35fr_0.65fr]">
          {/* main plan */}
          <Reveal delay={0.1}>
            <div className="conic-border h-full rounded-[28px]">
              <div className="relative h-full overflow-hidden rounded-[28px] bg-ink-900 p-7 sm:p-10">
                <div className="pointer-events-none absolute -right-24 -top-24 size-72 rounded-full bg-iris/20 blur-[90px]" />

                <div className="relative flex flex-wrap items-center justify-between gap-3">
                  <div className="flex items-center gap-2">
                    <span className="text-lg font-semibold tracking-tight">Meeting Assistant Pro</span>
                    {yearly && (
                      <motion.span
                        initial={{ opacity: 0, scale: 0.8 }}
                        animate={{ opacity: 1, scale: 1 }}
                        className="rounded-full bg-gradient-to-r from-iris to-sky px-2.5 py-0.5 text-[11px] font-semibold text-white"
                      >
                        Best value
                      </motion.span>
                    )}
                  </div>
                  <span className="flex items-center gap-1.5 text-xs text-fg-dim">
                    <Windows className="size-3.5" /> Windows 10 &amp; 11
                  </span>
                </div>

                <div className="relative mt-8 flex items-end gap-3">
                  <div className="relative h-[4.5rem] overflow-hidden sm:h-20">
                    <AnimatePresence mode="popLayout" initial={false}>
                      <motion.span
                        key={billing}
                        initial={{ y: "100%", opacity: 0, filter: "blur(6px)" }}
                        animate={{ y: "0%", opacity: 1, filter: "blur(0px)" }}
                        exit={{ y: "-100%", opacity: 0, filter: "blur(6px)" }}
                        transition={{ duration: 0.45, ease: [0.16, 1, 0.3, 1] }}
                        className="block text-6xl font-semibold leading-none tracking-[-0.05em] tabular-nums sm:text-7xl"
                      >
                        {formatPrice(perMonth)}
                      </motion.span>
                    </AnimatePresence>
                  </div>
                  <div className="pb-2 text-sm leading-tight text-fg-muted">
                    / month
                    <AnimatePresence mode="wait" initial={false}>
                      <motion.div
                        key={billing}
                        initial={{ opacity: 0, y: 4 }}
                        animate={{ opacity: 1, y: 0 }}
                        exit={{ opacity: 0, y: -4 }}
                        className="mt-1 text-xs text-fg-dim"
                      >
                        {yearly ? (
                          <>
                            {formatPrice(pricing.yearly.price)} billed yearly{" "}
                            <span className="line-through opacity-70">{formatPrice(pricing.monthly.price * 12)}</span>
                          </>
                        ) : (
                          "billed monthly"
                        )}
                      </motion.div>
                    </AnimatePresence>
                  </div>
                </div>

                <a
                  href={checkout}
                  className="group relative mt-8 flex h-13 items-center justify-center gap-2 overflow-hidden rounded-2xl bg-inverse py-3.5 text-[15px] font-semibold text-on-inverse shadow-[0_14px_40px_-12px_color-mix(in_srgb,var(--iris)_70%,transparent)] transition-transform hover:scale-[1.01] active:scale-[0.99]"
                >
                  <span className="absolute inset-0 -translate-x-full bg-gradient-to-r from-transparent via-iris/30 to-transparent transition-transform duration-700 group-hover:translate-x-full" />
                  <span className="relative">Get {yearly ? "Yearly" : "Monthly"}</span>
                  <ArrowRight className="relative size-4 transition-transform group-hover:translate-x-1" />
                </a>

                <div className="relative mt-9 border-t border-line pt-7">
                  <p className="mb-4 font-mono text-[11px] uppercase tracking-[0.16em] text-fg-dim">Everything included</p>
                  <ul className="grid gap-3 sm:grid-cols-2">
                    {pricing.features.map((f, i) => (
                      <motion.li
                        key={f}
                        initial={{ opacity: 0, x: -8 }}
                        whileInView={{ opacity: 1, x: 0 }}
                        viewport={{ once: true }}
                        transition={{ delay: 0.1 + i * 0.05 }}
                        className="flex items-start gap-2.5 text-[14px] text-fg/90"
                      >
                        <span className="mt-0.5 grid size-4 shrink-0 place-items-center rounded-full bg-mint/15">
                          <Check className="size-3 text-mint" strokeWidth={3} />
                        </span>
                        {f}
                      </motion.li>
                    ))}
                  </ul>
                </div>
              </div>
            </div>
          </Reveal>

          {/* gemini note */}
          <Reveal delay={0.18}>
            <div className="ring-gradient flex h-full flex-col rounded-[28px] bg-ink-900/70 p-7 backdrop-blur">
              <span className="grid size-11 place-items-center rounded-2xl bg-sky/10 text-sky ring-1 ring-sky/20">
                <KeyRound className="size-5" />
              </span>
              <h3 className="mt-5 text-lg font-semibold tracking-tight">Plus your own Gemini key</h3>
              <p className="mt-2.5 text-[14px] leading-relaxed text-fg-muted">
                Transcription and answers run on Google Gemini with an API key you create. Google bills that usage to you
                directly. Some models have a free tier with rate limits.
              </p>
              <ul className="mt-5 space-y-2.5 text-[13.5px] text-fg-muted">
                {["Key stays in Windows Credential Manager", "Live token usage in the status bar", "Never turns on billing for you"].map(
                  (t) => (
                    <li key={t} className="flex items-start gap-2">
                      <Check className="mt-0.5 size-3.5 shrink-0 text-sky" strokeWidth={3} />
                      {t}
                    </li>
                  ),
                )}
              </ul>
              <a
                href={site.apiKeyUrl}
                target="_blank"
                rel="noreferrer"
                className="mt-auto inline-flex items-center gap-1.5 pt-7 text-sm font-medium text-iris-soft hover:underline"
              >
                Create a key in AI Studio ↗
              </a>
            </div>
          </Reveal>
        </div>
      </div>
    </section>
  );
}
