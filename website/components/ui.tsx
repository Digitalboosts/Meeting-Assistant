"use client";

import {
  AnimatePresence,
  animate,
  motion,
  useInView,
  useReducedMotion,
  useScroll,
  useSpring,
} from "motion/react";
import { Moon, Sun } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import type { ReactNode, MouseEvent } from "react";

export function Logo({ className = "" }: { className?: string }) {
  return (
    <span className={`inline-flex items-center gap-2.5 ${className}`}>
      <span className="relative grid size-8 place-items-center rounded-[10px] bg-ink-800 ring-1 ring-tint/10 shadow-[0_0_24px_-6px_rgb(139_124_255/0.7)]">
        <svg viewBox="0 0 24 24" className="size-[18px]" aria-hidden>
          <defs>
            <linearGradient id="lg" x1="0" y1="0" x2="1" y2="1">
              <stop offset="0" stopColor="#b4abff" />
              <stop offset="1" stopColor="#5cc8ff" />
            </linearGradient>
          </defs>
          <g fill="url(#lg)">
            <rect x="3" y="9" width="3" height="6" rx="1.5" />
            <rect x="8" y="5" width="3" height="14" rx="1.5" />
            <rect x="13" y="7" width="3" height="10" rx="1.5" />
            <rect x="18" y="10" width="3" height="4" rx="1.5" />
          </g>
        </svg>
      </span>
      <span className="text-[15px] font-semibold tracking-tight text-fg">Meeting Assistant</span>
    </span>
  );
}

export function Reveal({
  children,
  delay = 0,
  y = 24,
  className = "",
}: {
  children: ReactNode;
  delay?: number;
  y?: number;
  className?: string;
}) {
  const reduce = useReducedMotion();
  return (
    <motion.div
      className={className}
      initial={reduce ? false : { opacity: 0, y, filter: "blur(6px)" }}
      whileInView={{ opacity: 1, y: 0, filter: "blur(0px)" }}
      viewport={{ once: true, margin: "-80px" }}
      transition={{ duration: 0.8, delay, ease: [0.16, 1, 0.3, 1] }}
    >
      {children}
    </motion.div>
  );
}

export function Eyebrow({ children }: { children: ReactNode }) {
  return (
    <span className="inline-flex items-center gap-2 rounded-full border border-line bg-tint/[0.03] px-3 py-1 font-mono text-[11px] uppercase tracking-[0.18em] text-fg-muted">
      <span className="size-1.5 rounded-full bg-iris shadow-[0_0_10px_2px_rgb(139_124_255/0.7)]" />
      {children}
    </span>
  );
}

export function SectionHeading({
  eyebrow,
  title,
  sub,
  align = "center",
}: {
  eyebrow: string;
  title: ReactNode;
  sub?: ReactNode;
  align?: "center" | "left";
}) {
  const a = align === "center" ? "items-center text-center mx-auto" : "items-start text-left";
  return (
    <Reveal className={`flex max-w-3xl flex-col gap-5 ${a}`}>
      <Eyebrow>{eyebrow}</Eyebrow>
      <h2 className="text-balance text-4xl font-semibold leading-[1.05] tracking-[-0.035em] text-fg sm:text-5xl md:text-[3.5rem]">
        {title}
      </h2>
      {sub && <p className="max-w-2xl text-pretty text-lg leading-relaxed text-fg-muted">{sub}</p>}
    </Reveal>
  );
}

export function Serif({ children }: { children: ReactNode }) {
  return <span className="font-serif font-normal italic tracking-[-0.01em]">{children}</span>;
}

/** Primary CTA: gently follows the cursor (magnetic) and sweeps a shine on hover. */
export function ButtonPrimary({ href, children }: { href: string; children: ReactNode }) {
  const reduce = useReducedMotion();
  const x = useSpring(0, { stiffness: 250, damping: 18 });
  const y = useSpring(0, { stiffness: 250, damping: 18 });
  return (
    <motion.a
      href={href}
      style={reduce ? undefined : { x, y }}
      onMouseMove={(e) => {
        if (reduce) return;
        const r = e.currentTarget.getBoundingClientRect();
        x.set((e.clientX - r.left - r.width / 2) * 0.22);
        y.set((e.clientY - r.top - r.height / 2) * 0.3);
      }}
      onMouseLeave={() => {
        x.set(0);
        y.set(0);
      }}
      whileTap={{ scale: 0.97 }}
      className="group relative inline-flex h-12 items-center justify-center gap-2 overflow-hidden rounded-full bg-inverse px-6 text-[15px] font-medium text-on-inverse shadow-[0_0_0_1px_color-mix(in_srgb,var(--tint)_18%,transparent),0_12px_40px_-8px_color-mix(in_srgb,var(--iris)_65%,transparent)]"
    >
      <span className="absolute inset-0 -translate-x-full bg-gradient-to-r from-transparent via-iris/30 to-transparent transition-transform duration-700 group-hover:translate-x-full" />
      <span className="relative inline-flex items-center gap-2">{children}</span>
    </motion.a>
  );
}

/** Thin gradient bar pinned to the top of the viewport that fills as you scroll. */
export function ScrollProgress() {
  const { scrollYProgress } = useScroll();
  const scaleX = useSpring(scrollYProgress, { stiffness: 120, damping: 28, restDelta: 0.001 });
  return (
    <motion.div
      aria-hidden
      style={{ scaleX }}
      className="fixed inset-x-0 top-0 z-[70] h-[2px] origin-left bg-gradient-to-r from-iris via-sky to-mint"
    />
  );
}

/** Counts up from 0 when scrolled into view. Non-numeric values render as-is. */
export function CountUp({ value, className = "" }: { value: string; className?: string }) {
  const ref = useRef<HTMLSpanElement>(null);
  const inView = useInView(ref, { once: true, margin: "-60px" });
  const reduce = useReducedMotion();
  const match = value.match(/^(\d+)(.*)$/);
  const target = match ? Number(match[1]) : 0;
  const suffix = match ? match[2] : "";
  const [n, setN] = useState(reduce || !match ? target : 0);

  useEffect(() => {
    if (!inView || reduce || !match) return;
    const controls = animate(0, target, {
      duration: target > 10 ? 1.6 : 0.9,
      ease: [0.16, 1, 0.3, 1],
      onUpdate: (v) => setN(Math.round(v)),
    });
    return () => controls.stop();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [inView, reduce, target]);

  return (
    <span ref={ref} className={className}>
      {match ? `${n}${suffix}` : value}
    </span>
  );
}

type Theme = "light" | "dark";

/** Sun/moon switch. The pre-paint script in layout.tsx applies the saved choice before first render. */
export function ThemeToggle() {
  const [theme, setTheme] = useState<Theme | null>(null);

  useEffect(() => {
    const explicit = document.documentElement.dataset.theme as Theme | undefined;
    setTheme(explicit ?? (window.matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark"));
  }, []);

  const toggle = () => {
    const next: Theme = theme === "light" ? "dark" : "light";
    document.documentElement.dataset.theme = next;
    try {
      localStorage.setItem("theme", next);
    } catch {}
    setTheme(next);
  };

  return (
    <button
      type="button"
      onClick={toggle}
      aria-label={theme === "light" ? "Switch to dark theme" : "Switch to light theme"}
      className="relative grid size-9 place-items-center overflow-hidden rounded-full border border-line bg-tint/[0.03] text-fg transition-colors hover:bg-tint/[0.08]"
    >
      <AnimatePresence mode="wait" initial={false}>
        {theme && (
          <motion.span
            key={theme}
            initial={{ y: 14, rotate: -90, opacity: 0 }}
            animate={{ y: 0, rotate: 0, opacity: 1 }}
            exit={{ y: -14, rotate: 90, opacity: 0 }}
            transition={{ duration: 0.25 }}
          >
            {theme === "light" ? <Moon className="size-4" /> : <Sun className="size-4" />}
          </motion.span>
        )}
      </AnimatePresence>
    </button>
  );
}

export function ButtonGhost({ href, children }: { href: string; children: ReactNode }) {
  return (
    <a
      href={href}
      className="inline-flex h-12 items-center justify-center gap-2 rounded-full border border-line-strong bg-tint/[0.03] px-6 text-[15px] font-medium text-fg transition-colors hover:bg-tint/[0.07]"
    >
      {children}
    </a>
  );
}

/** Tracks the cursor so `.spotlight` cards can paint a soft glow under it. */
export function trackSpotlight(e: MouseEvent<HTMLElement>) {
  const r = e.currentTarget.getBoundingClientRect();
  e.currentTarget.style.setProperty("--mx", `${e.clientX - r.left}px`);
  e.currentTarget.style.setProperty("--my", `${e.clientY - r.top}px`);
}

export function Windows({ className = "size-4" }: { className?: string }) {
  return (
    <svg viewBox="0 0 24 24" className={className} fill="currentColor" aria-hidden>
      <path d="M3 5.5 10.5 4.5v7H3zM11.5 4.4 21 3v8.5h-9.5zM3 12.5h7.5v7L3 18.5zM11.5 12.5H21V21l-9.5-1.4z" />
    </svg>
  );
}
