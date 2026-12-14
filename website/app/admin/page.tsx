"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Stat, Card } from "@/components/app/kit";
import { api } from "@/components/app/api";

interface Stats {
  subscribers: { total: number; active: number; trial: number; cancelled: number; newThisWeek: number };
  plans: { monthly: number; yearly: number };
  revenueInr: { allTime: number; thisMonth: number };
}

const inr = (n: number) => "₹" + n.toLocaleString("en-IN");

export default function AdminOverview() {
  const [s, setS] = useState<Stats | null>(null);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    api<Stats>("/api/admin/stats").then(setS).catch((e) => setErr(e.message));
  }, []);

  if (err) return <p className="text-sm text-red-300">{err}</p>;
  if (!s) return <p className="text-sm text-fg-muted">Loading…</p>;

  return (
    <div className="space-y-8">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">Admin overview</h1>
        <p className="mt-1 text-sm text-fg-muted">Subscriptions, revenue and users across the product.</p>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Stat label="Total users" value={s.subscribers.total} sub={`+${s.subscribers.newThisWeek} this week`} />
        <Stat label="Active subscribers" value={s.subscribers.active} sub={`${s.subscribers.trial} on trial`} />
        <Stat label="Revenue (this month)" value={inr(s.revenueInr.thisMonth)} sub={`${inr(s.revenueInr.allTime)} all-time`} />
        <Stat label="Cancelled / expired" value={s.subscribers.cancelled} />
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <Card>
          <h3 className="mb-4 text-base font-semibold text-fg">Active plans</h3>
          <div className="space-y-3">
            <Row label="Pro Monthly (₹499)" value={s.plans.monthly} />
            <Row label="Pro Yearly (₹3999)" value={s.plans.yearly} />
          </div>
        </Card>
        <Card>
          <h3 className="mb-2 text-base font-semibold text-fg">Users</h3>
          <p className="text-sm text-fg-muted">
            See every account, their plan, status and today&apos;s usage.
          </p>
          <Link href="/admin/users" className="mt-3 inline-block text-sm text-iris-soft hover:underline">
            Open user list →
          </Link>
        </Card>
      </div>
    </div>
  );
}

function Row({ label, value }: { label: string; value: number }) {
  return (
    <div className="flex items-center justify-between border-b border-line pb-3 last:border-0 last:pb-0">
      <span className="text-sm text-fg-muted">{label}</span>
      <span className="text-lg font-semibold text-fg">{value}</span>
    </div>
  );
}
