"use client";

import { useEffect, useState } from "react";
import { AnimatePresence, motion } from "motion/react";
import { ArrowRight, Menu, X } from "lucide-react";
import { Logo, ThemeToggle } from "./ui";
import { site } from "@/lib/site";

const links = [
  { href: "#how", label: "How it works" },
  { href: "#features", label: "Features" },
  { href: "#use-cases", label: "Use cases" },
  { href: "#stealth", label: "Screen share" },
  { href: "#pricing", label: "Pricing" },
  { href: "#faq", label: "FAQ" },
];

export function Nav() {
  const [scrolled, setScrolled] = useState(false);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const onScroll = () => setScrolled(window.scrollY > 12);
    onScroll();
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  return (
    <header className="fixed inset-x-0 top-0 z-50 flex justify-center px-4 pt-4">
      <nav
        className={`flex w-full max-w-6xl items-center justify-between rounded-full px-3 py-2 pl-4 transition-all duration-500 ${
          scrolled ? "glass shadow-[var(--nav-shadow)]" : "border border-transparent"
        }`}
      >
        <a href="#top" aria-label={`${site.name} home`}>
          <Logo />
        </a>

        <ul className="hidden items-center gap-0.5 lg:flex">
          {links.map((l) => (
            <li key={l.href}>
              <a
                href={l.href}
                className="rounded-full px-3.5 py-2 text-sm text-fg-muted transition-colors hover:bg-tint/[0.05] hover:text-fg"
              >
                {l.label}
              </a>
            </li>
          ))}
        </ul>

        <div className="flex items-center gap-2">
          <ThemeToggle />
          <a
            href="/login"
            className="hidden h-9 items-center rounded-full px-3.5 text-sm font-medium text-fg-muted transition-colors hover:text-fg sm:inline-flex"
          >
            Sign in
          </a>
          <a
            href="/signup"
            className="hidden h-9 items-center gap-1.5 rounded-full bg-inverse px-4 text-sm font-medium text-on-inverse transition-transform hover:scale-[1.03] sm:inline-flex"
          >
            Get started <ArrowRight className="size-3.5" />
          </a>
          <button
            type="button"
            className="grid size-9 place-items-center rounded-full text-fg lg:hidden"
            onClick={() => setOpen((o) => !o)}
            aria-label={open ? "Close menu" : "Open menu"}
            aria-expanded={open}
          >
            {open ? <X className="size-5" /> : <Menu className="size-5" />}
          </button>
        </div>
      </nav>

      <AnimatePresence>
        {open && (
          <motion.div
            initial={{ opacity: 0, y: -8, scale: 0.98 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: -8, scale: 0.98 }}
            transition={{ duration: 0.2 }}
            className="glass absolute inset-x-4 top-[72px] rounded-3xl p-3 lg:hidden"
          >
            {links.map((l) => (
              <a
                key={l.href}
                href={l.href}
                onClick={() => setOpen(false)}
                className="block rounded-2xl px-4 py-3 text-fg-muted hover:bg-tint/[0.05] hover:text-fg"
              >
                {l.label}
              </a>
            ))}
            <a
              href="/login"
              onClick={() => setOpen(false)}
              className="mt-2 flex h-11 items-center justify-center rounded-2xl border border-line-strong font-medium text-fg"
            >
              Sign in
            </a>
            <a
              href="/signup"
              onClick={() => setOpen(false)}
              className="mt-2 flex h-11 items-center justify-center gap-2 rounded-2xl bg-inverse font-medium text-on-inverse"
            >
              Get started <ArrowRight className="size-4" />
            </a>
          </motion.div>
        )}
      </AnimatePresence>
    </header>
  );
}
