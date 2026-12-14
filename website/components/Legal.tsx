import Link from "next/link";
import { ArrowLeft } from "lucide-react";
import { Logo } from "@/components/ui";

// Shared chrome for the legal pages (Terms, Privacy, Refund, Contact).
export function LegalPage({
  title,
  updated,
  children,
}: {
  title: string;
  updated: string;
  children: React.ReactNode;
}) {
  return (
    <div className="mx-auto max-w-3xl px-5 py-12 sm:py-16">
      <div className="mb-10 flex items-center justify-between">
        <Link href="/">
          <Logo />
        </Link>
        <Link href="/" className="inline-flex items-center gap-1.5 text-sm text-fg-muted hover:text-fg">
          <ArrowLeft className="size-4" /> Back
        </Link>
      </div>
      <h1 className="text-3xl font-semibold tracking-tight text-fg">{title}</h1>
      <p className="mt-2 text-sm text-fg-dim">Last updated: {updated}</p>
      <div className="legal mt-8 space-y-5 text-sm leading-relaxed text-fg-muted">{children}</div>
    </div>
  );
}

export function H2({ children }: { children: React.ReactNode }) {
  return <h2 className="pt-4 text-lg font-semibold text-fg">{children}</h2>;
}
