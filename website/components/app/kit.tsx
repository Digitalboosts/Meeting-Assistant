"use client";

import type { ReactNode, InputHTMLAttributes, TextareaHTMLAttributes, SelectHTMLAttributes } from "react";

export function Card({ children, className = "" }: { children: ReactNode; className?: string }) {
  return (
    <div className={`glass ring-gradient rounded-2xl p-5 sm:p-6 ${className}`}>{children}</div>
  );
}

export function Panel({
  title,
  desc,
  children,
  action,
}: {
  title: string;
  desc?: string;
  children: ReactNode;
  action?: ReactNode;
}) {
  return (
    <Card>
      <div className="mb-4 flex items-start justify-between gap-4">
        <div>
          <h3 className="text-base font-semibold text-fg">{title}</h3>
          {desc && <p className="mt-1 text-sm text-fg-muted">{desc}</p>}
        </div>
        {action}
      </div>
      {children}
    </Card>
  );
}

export function Label({ children, hint }: { children: ReactNode; hint?: string }) {
  return (
    <div className="mb-1.5 flex items-baseline justify-between gap-2">
      <span className="text-sm font-medium text-fg">{children}</span>
      {hint && <span className="text-xs text-fg-dim">{hint}</span>}
    </div>
  );
}

const fieldClass =
  "w-full rounded-xl border border-line-strong bg-tint/[0.02] px-3.5 py-2.5 text-sm text-fg placeholder:text-fg-dim outline-none transition-colors focus:border-iris/60 focus:bg-tint/[0.04]";

export function TextInput(props: InputHTMLAttributes<HTMLInputElement>) {
  return <input {...props} className={`${fieldClass} ${props.className ?? ""}`} />;
}

export function TextArea(props: TextareaHTMLAttributes<HTMLTextAreaElement>) {
  return <textarea {...props} className={`${fieldClass} min-h-28 resize-y font-mono text-[13px] leading-relaxed ${props.className ?? ""}`} />;
}

export function Select({ children, ...props }: SelectHTMLAttributes<HTMLSelectElement> & { children: ReactNode }) {
  return (
    <select {...props} className={`${fieldClass} appearance-none ${props.className ?? ""}`}>
      {children}
    </select>
  );
}

export function Toggle({
  checked,
  onChange,
  label,
  desc,
}: {
  checked: boolean;
  onChange: (v: boolean) => void;
  label: string;
  desc?: string;
}) {
  return (
    <button
      type="button"
      onClick={() => onChange(!checked)}
      className="flex w-full items-center justify-between gap-4 rounded-xl border border-line bg-tint/[0.02] px-3.5 py-3 text-left transition-colors hover:bg-tint/[0.04]"
    >
      <span>
        <span className="block text-sm font-medium text-fg">{label}</span>
        {desc && <span className="mt-0.5 block text-xs text-fg-muted">{desc}</span>}
      </span>
      <span
        className={`relative h-6 w-11 shrink-0 rounded-full transition-colors ${checked ? "bg-iris" : "bg-ink-700"}`}
      >
        <span
          className={`absolute top-0.5 size-5 rounded-full bg-white shadow transition-transform ${checked ? "translate-x-[22px]" : "translate-x-0.5"}`}
        />
      </span>
    </button>
  );
}

export function Button({
  children,
  onClick,
  type = "button",
  variant = "primary",
  disabled,
  className = "",
}: {
  children: ReactNode;
  onClick?: () => void;
  type?: "button" | "submit";
  variant?: "primary" | "ghost" | "danger";
  disabled?: boolean;
  className?: string;
}) {
  const styles =
    variant === "primary"
      ? "bg-inverse text-on-inverse hover:opacity-90"
      : variant === "danger"
        ? "border border-red-500/40 bg-red-500/10 text-red-300 hover:bg-red-500/20"
        : "border border-line-strong bg-tint/[0.03] text-fg hover:bg-tint/[0.07]";
  return (
    <button
      type={type}
      onClick={onClick}
      disabled={disabled}
      className={`inline-flex h-11 items-center justify-center gap-2 rounded-full px-5 text-sm font-medium transition-all disabled:cursor-not-allowed disabled:opacity-50 ${styles} ${className}`}
    >
      {children}
    </button>
  );
}

export function Stat({ label, value, sub }: { label: string; value: ReactNode; sub?: string }) {
  return (
    <Card className="!p-5">
      <div className="text-xs font-medium uppercase tracking-wider text-fg-dim">{label}</div>
      <div className="mt-2 text-3xl font-semibold tracking-tight text-fg">{value}</div>
      {sub && <div className="mt-1 text-xs text-fg-muted">{sub}</div>}
    </Card>
  );
}

export function Meter({ used, limit, unit }: { used: number; limit: number; unit: string }) {
  const pct = limit > 0 ? Math.min(100, Math.round((used / limit) * 100)) : 0;
  const tone = pct >= 90 ? "bg-amber" : "bg-gradient-to-r from-iris to-sky";
  return (
    <div>
      <div className="mb-1.5 flex justify-between text-xs text-fg-muted">
        <span>
          {used} / {limit} {unit}
        </span>
        <span>{pct}%</span>
      </div>
      <div className="h-2 w-full overflow-hidden rounded-full bg-ink-700">
        <div className={`h-full rounded-full ${tone}`} style={{ width: `${pct}%` }} />
      </div>
    </div>
  );
}

export function Banner({ kind, children }: { kind: "info" | "success" | "error"; children: ReactNode }) {
  const tone =
    kind === "success"
      ? "border-mint/40 bg-mint/10 text-mint"
      : kind === "error"
        ? "border-red-500/40 bg-red-500/10 text-red-300"
        : "border-sky/40 bg-sky/10 text-sky";
  return <div className={`rounded-xl border px-4 py-3 text-sm ${tone}`}>{children}</div>;
}
