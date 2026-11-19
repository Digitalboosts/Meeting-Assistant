"use client";

import { useRef } from "react";
import { motion, useReducedMotion, useScroll, useSpring, useTransform } from "motion/react";
import { ArrowRight, EyeOff, Languages, ShieldCheck } from "lucide-react";
import { ButtonGhost, ButtonPrimary, Serif } from "./ui";
import { LiveDemo } from "./LiveDemo";
import { formatPrice, pricing } from "@/lib/site";

const ease = [0.16, 1, 0.3, 1] as const;

function Words({
  text,
  delay,
  className = "",
  gradient = false,
}: {
  text: string;
  delay: number;
  className?: string;
  gradient?: boolean;
}) {
  const reduce = useReducedMotion();
  const words = text.split(" ");
  const n = words.length;
  return (
    <span className={className}>
      {words.map((w, i) => (
        <span key={i} className="inline-block overflow-hidden pb-[0.12em] align-bottom">
          <motion.span
            className={`inline-block ${gradient ? "text-gradient" : ""}`}
            // One gradient spread across all words, so it reads as continuous.
            style={
              gradient
                ? { backgroundSize: `${n * 100}% 100%`, backgroundPosition: `${n > 1 ? (i / (n - 1)) * 100 : 0}% 0` }
                : undefined
            }
            initial={reduce ? false : { y: "105%", rotate: 4 }}
            animate={{ y: "0%", rotate: 0 }}
            transition={{ duration: 0.9, delay: delay + i * 0.07, ease }}
          >
            {w}
            {i < n - 1 ? " " : ""}
          </motion.span>
        </span>
      ))}
    </span>
  );
}

export function Hero() {
  const reduce = useReducedMotion();
  const demoRef = useRef<HTMLDivElement>(null);

  // Mouse-driven 3D tilt for the demo (desktop pointers only).
  const rx = useSpring(0, { stiffness: 120, damping: 20 });
  const ry = useSpring(0, { stiffness: 120, damping: 20 });

  // Demo rises out of the page as you start scrolling.
  const { scrollYProgress } = useScroll({ target: demoRef, offset: ["start end", "start 30%"] });
  const tiltIn = useTransform(scrollYProgress, [0, 1], [14, 0]);
  const scaleIn = useTransform(scrollYProgress, [0, 1], [0.94, 1]);
  const rotateX = useTransform(() => tiltIn.get() + rx.get());

  const up = (d: number) =>
    reduce
      ? {}
      : {
          initial: { opacity: 0, y: 22, filter: "blur(8px)" },
          animate: { opacity: 1, y: 0, filter: "blur(0px)" },
          transition: { duration: 0.9, delay: d, ease },
        };

  return (
    <section id="top" className="relative overflow-hidden pb-24 pt-32 sm:pt-40">
      {/* backdrop */}
      <div className="pointer-events-none absolute inset-0 -z-10">
        <div className="bg-grid absolute inset-0" />
        <div className="aurora-opacity absolute left-1/2 top-[-18%] h-[720px] w-[1100px] -translate-x-1/2 animate-aurora rounded-full bg-[conic-gradient(from_200deg_at_50%_50%,#8b7cff_0deg,#5cc8ff_110deg,#3ee6a8_200deg,#ff7ac6_290deg,#8b7cff_360deg)] blur-[120px]" />
        <div className="absolute inset-x-0 bottom-0 h-64 bg-gradient-to-b from-transparent to-ink-950" />
      </div>

      <div className="mx-auto flex max-w-6xl flex-col items-center px-4 text-center sm:px-6">
        <motion.a
          href="#stealth"
          {...up(0)}
          className="group mb-8 inline-flex items-center gap-2 rounded-full border border-line bg-tint/[0.03] py-1 pl-1 pr-3 text-[13px] text-fg-muted backdrop-blur transition-colors hover:border-line-strong hover:text-fg"
        >
          <span className="rounded-full bg-mint/15 px-2 py-0.5 text-[11px] font-medium text-mint">New</span>
          Private popup, hidden from screen share
          <ArrowRight className="size-3.5 transition-transform group-hover:translate-x-0.5" />
        </motion.a>

        <h1 className="max-w-5xl text-balance text-[2.9rem] font-semibold leading-[0.98] tracking-[-0.045em] sm:text-7xl md:text-[5.6rem]">
          <Words text="Hear the question." delay={0.05} gradient />
          <br />
          <Serif>
            <Words text="See the answer." delay={0.3} className="text-fg" />
          </Serif>
        </h1>

        <motion.p
          {...up(0.5)}
          className="mt-7 max-w-2xl text-pretty text-lg leading-relaxed text-fg-muted sm:text-xl"
        >
          Meeting Assistant listens to what your call plays, transcribes it with Google Gemini, and streams answers
          grounded in <em className="not-italic text-fg">your own resume</em> into a popup only you can see.
        </motion.p>

        <motion.div {...up(0.6)} className="mt-10 flex flex-col items-center gap-3 sm:flex-row">
          <ButtonPrimary href="#pricing">
            Get Meeting Assistant <ArrowRight className="size-4" />
          </ButtonPrimary>
          <ButtonGhost href="#how">See how it works</ButtonGhost>
        </motion.div>

        <motion.p {...up(0.7)} className="mt-5 font-mono text-xs text-fg-dim">
          From {formatPrice(pricing.yearly.price / 12)}/mo billed yearly · Windows 10 &amp; 11 · No mic access
        </motion.p>
      </div>

      <motion.div
        ref={demoRef}
        className="relative mt-16 px-4 sm:mt-20 sm:px-6"
        initial={reduce ? false : { opacity: 0, y: 60 }}
        animate={{ opacity: 1, y: 0 }}
        transition={{ duration: 1.2, delay: 0.55, ease }}
        style={reduce ? undefined : { rotateX, rotateY: ry, scale: scaleIn, transformPerspective: 1600 }}
        onPointerMove={(e) => {
          if (reduce || e.pointerType !== "mouse") return;
          const r = e.currentTarget.getBoundingClientRect();
          ry.set(((e.clientX - r.left) / r.width - 0.5) * 6);
          rx.set(-((e.clientY - r.top) / r.height - 0.5) * 5);
        }}
        onPointerLeave={() => {
          rx.set(0);
          ry.set(0);
        }}
      >
        <FloatingChip className="left-[2%] top-[18%]" delay={1.4} icon={Languages} label="Hinglish understood" tone="sky" />
        <FloatingChip className="right-[1%] top-[6%]" delay={1.6} icon={EyeOff} label="Invisible to Zoom, Teams, Meet" tone="mint" />
        <FloatingChip className="bottom-[16%] left-[4%]" delay={1.8} icon={ShieldCheck} label="Never invents your experience" tone="iris" />
        <LiveDemo />
      </motion.div>
    </section>
  );
}

const tones = {
  sky: "text-sky bg-sky/10 border-sky/25",
  mint: "text-mint bg-mint/10 border-mint/25",
  iris: "text-iris-soft bg-iris/10 border-iris/25",
};

function FloatingChip({
  className,
  delay,
  icon: Icon,
  label,
  tone,
}: {
  className: string;
  delay: number;
  icon: typeof EyeOff;
  label: string;
  tone: keyof typeof tones;
}) {
  return (
    <motion.div
      className={`pointer-events-none absolute z-20 hidden xl:block ${className}`}
      initial={{ opacity: 0, scale: 0.8, y: 10 }}
      animate={{ opacity: 1, scale: 1, y: 0 }}
      transition={{ delay, duration: 0.6, ease }}
    >
      <div
        className={`glass flex animate-float items-center gap-2 rounded-full border px-3.5 py-2 text-[12.5px] font-medium shadow-[var(--card-shadow)] ${tones[tone]}`}
        style={{ animationDelay: `${delay}s` }}
      >
        <Icon className="size-3.5" />
        {label}
      </div>
    </motion.div>
  );
}
