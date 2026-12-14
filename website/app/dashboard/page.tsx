"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Stat, Meter, Card, Button } from "@/components/app/kit";
import { api } from "@/components/app/api";

interface Summary {
  user: { name: string | null; email: string };
  plan: { tier: string; name: string; status: string; currentPeriodEnd: string | null };
  usage: {
    answers: { used: number; limit: number };
    transcriptionMinutes: { used: number; limit: number };
  };
  devices: number;
}

export default function OverviewPage() {
  const [s, setS] = useState<Summary | null>(null);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    api<Summary>("/api/dashboard/summary").then(setS).catch((e) => setErr(e.message));
  }, []);

  if (err) return <p className="text-sm text-red-300">{err}</p>;
  if (!s) return <p className="text-sm text-fg-muted">Loading…</p>;

  const onFree = s.plan.tier === "FREE";

  return (
    <div className="space-y-8">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">
          Hi{s.user.name ? `, ${s.user.name.split(" ")[0]}` : ""} 👋
        </h1>
        <p className="mt-1 text-sm text-fg-muted">Here&apos;s your account at a glance.</p>
      </div>

      <div className="grid gap-4 sm:grid-cols-3">
        <Stat label="Current plan" value={s.plan.name} sub={`Status: ${s.plan.status.toLowerCase()}`} />
        <Stat label="Answers today" value={`${s.usage.answers.used}`} sub={`of ${s.usage.answers.limit}`} />
        <Stat label="Active devices" value={s.devices} sub="desktop apps signed in" />
      </div>

      <Card>
        <h3 className="mb-4 text-base font-semibold text-fg">Today&apos;s usage</h3>
        <div className="space-y-5">
          <div>
            <div className="mb-1 text-sm text-fg">Answers</div>
            <Meter used={s.usage.answers.used} limit={s.usage.answers.limit} unit="answers" />
          </div>
          <div>
            <div className="mb-1 text-sm text-fg">Transcription</div>
            <Meter
              used={s.usage.transcriptionMinutes.used}
              limit={s.usage.transcriptionMinutes.limit}
              unit="min"
            />
          </div>
        </div>
        <p className="mt-4 text-xs text-fg-dim">Limits reset daily at 00:00 UTC.</p>
      </Card>

      {onFree && (
        <Card className="!bg-iris/[0.06]">
          <div className="flex flex-col items-start justify-between gap-4 sm:flex-row sm:items-center">
            <div>
              <h3 className="text-base font-semibold text-fg">You&apos;re on the free trial</h3>
              <p className="mt-1 text-sm text-fg-muted">
                Upgrade to Pro for 4 hours of transcription and 400 answers a day, plus resume grounding.
              </p>
            </div>
            <Link href="/dashboard/billing">
              <Button>Upgrade</Button>
            </Link>
          </div>
        </Card>
      )}

      <Card>
        <h3 className="mb-2 text-base font-semibold text-fg">Get started</h3>
        <ol className="list-decimal space-y-1.5 pl-5 text-sm text-fg-muted">
          <li>
            Set your languages and models in{" "}
            <Link href="/dashboard/settings" className="text-iris-soft hover:underline">
              Meeting settings
            </Link>
            .
          </li>
          <li>
            Paste your resume and job description in{" "}
            <Link href="/dashboard/profile" className="text-iris-soft hover:underline">
              Resume &amp; context
            </Link>{" "}
            for grounded answers.
          </li>
          <li>
            Install the{" "}
            <Link href="/dashboard/download" className="text-iris-soft hover:underline">
              desktop app
            </Link>{" "}
            and sign in — it pulls everything above automatically.
          </li>
        </ol>
      </Card>
    </div>
  );
}
