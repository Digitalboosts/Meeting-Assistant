"use client";

import { useEffect, useState } from "react";
import { Check } from "lucide-react";
import { Card, Button, Banner } from "@/components/app/kit";
import { api } from "@/components/app/api";
import { PLANS } from "@/lib/plans";
import { formatPrice } from "@/lib/site";

function loadRazorpay(): Promise<boolean> {
  return new Promise((resolve) => {
    if ((window as any).Razorpay) return resolve(true);
    const s = document.createElement("script");
    s.src = "https://checkout.razorpay.com/v1/checkout.js";
    s.onload = () => resolve(true);
    s.onerror = () => resolve(false);
    document.body.appendChild(s);
  });
}

interface PlanState {
  tier: string;
  name: string;
  status: string;
  currentPeriodEnd: string | null;
  cancelAtPeriodEnd: boolean;
  isPaid: boolean;
}

export default function BillingPage() {
  const [plan, setPlan] = useState<string>("");
  const [status, setStatus] = useState<string>("");
  const [ps, setPs] = useState<PlanState | null>(null);
  const [msg, setMsg] = useState<{ kind: "info" | "success" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  async function refresh() {
    const s = await api<{ plan: PlanState }>("/api/dashboard/summary");
    setPlan(s.plan.tier);
    setStatus(s.plan.status);
    setPs(s.plan);
  }
  useEffect(() => {
    refresh().catch(() => {});
  }, []);

  async function cancel() {
    if (!confirm("Cancel your plan? You keep access until the end of the current period.")) return;
    setBusy("cancel");
    setMsg(null);
    try {
      await api("/api/billing/cancel", { method: "POST" });
      setMsg({ kind: "info", text: "Cancellation scheduled. You keep Pro access until your period ends." });
      await refresh();
    } catch (e) {
      setMsg({ kind: "error", text: e instanceof Error ? e.message : "Could not cancel." });
    } finally {
      setBusy(null);
    }
  }

  async function subscribe(tier: "MONTHLY" | "YEARLY") {
    setBusy(tier);
    setMsg(null);
    try {
      const res = await api<{ keyId: string; subscriptionId: string; shortUrl: string | null }>(
        "/api/billing/subscribe",
        { method: "POST", body: { tier } },
      );
      const ok = await loadRazorpay();
      if (!ok || !(window as any).Razorpay) {
        if (res.shortUrl) window.open(res.shortUrl, "_blank");
        else setMsg({ kind: "error", text: "Could not open checkout. Try again." });
        return;
      }
      const rzp = new (window as any).Razorpay({
        key: res.keyId,
        subscription_id: res.subscriptionId,
        name: "Meeting Assistant",
        description: PLANS[tier].name,
        theme: { color: "#8b7cff" },
        handler: () => {
          setMsg({
            kind: "success",
            text: "Payment received! Your plan activates within a few seconds once confirmed.",
          });
          setTimeout(() => refresh().catch(() => {}), 4000);
        },
      });
      rzp.on("payment.failed", () => setMsg({ kind: "error", text: "Payment failed or cancelled." }));
      rzp.open();
    } catch (e) {
      setMsg({ kind: "error", text: e instanceof Error ? e.message : "Could not start checkout." });
    } finally {
      setBusy(null);
    }
  }

  const tiers: ("MONTHLY" | "YEARLY")[] = ["MONTHLY", "YEARLY"];

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">Plan &amp; billing</h1>
        <p className="mt-1 text-sm text-fg-muted">
          You&apos;re on <span className="font-medium text-fg">{PLANS[plan as keyof typeof PLANS]?.name ?? "Free trial"}</span>
          {status && status !== "ACTIVE" ? ` (${status.toLowerCase()})` : ""}.
        </p>
      </div>

      {msg && <Banner kind={msg.kind}>{msg.text}</Banner>}

      {ps?.isPaid && ps.status === "ACTIVE" && (
        <Card>
          <div className="flex flex-col items-start justify-between gap-3 sm:flex-row sm:items-center">
            <div className="text-sm text-fg-muted">
              {ps.cancelAtPeriodEnd ? (
                <>
                  Your plan is <span className="font-medium text-amber">set to cancel</span>
                  {ps.currentPeriodEnd ? ` on ${new Date(ps.currentPeriodEnd).toLocaleDateString("en-IN")}` : ""}.
                </>
              ) : (
                <>
                  Renews{ps.currentPeriodEnd ? ` on ${new Date(ps.currentPeriodEnd).toLocaleDateString("en-IN")}` : " automatically"}.
                </>
              )}
            </div>
            {!ps.cancelAtPeriodEnd && (
              <Button variant="danger" onClick={cancel} disabled={busy === "cancel"}>
                {busy === "cancel" ? "Cancelling…" : "Cancel plan"}
              </Button>
            )}
          </div>
        </Card>
      )}

      <div className="grid gap-4 sm:grid-cols-2">
        {tiers.map((tier) => {
          const p = PLANS[tier];
          const current = plan === tier && status === "ACTIVE";
          return (
            <Card key={tier} className={current ? "!bg-iris/[0.06]" : ""}>
              <div className="flex items-baseline justify-between">
                <h3 className="text-lg font-semibold text-fg">{p.name}</h3>
                {tier === "YEARLY" && (
                  <span className="rounded-full bg-mint/15 px-2.5 py-1 text-xs font-medium text-mint">2 months free</span>
                )}
              </div>
              <div className="mt-3 flex items-baseline gap-1">
                <span className="text-3xl font-semibold text-fg">{formatPrice(p.priceInr ?? 0)}</span>
                <span className="text-sm text-fg-muted">/{p.period}</span>
              </div>
              <ul className="mt-4 space-y-2">
                {p.features.map((f) => (
                  <li key={f} className="flex items-start gap-2 text-sm text-fg-muted">
                    <Check className="mt-0.5 size-4 shrink-0 text-mint" />
                    {f}
                  </li>
                ))}
              </ul>
              <div className="mt-5">
                {current ? (
                  <Button variant="ghost" disabled className="w-full">
                    Current plan
                  </Button>
                ) : (
                  <Button onClick={() => subscribe(tier)} disabled={busy !== null} className="w-full">
                    {busy === tier ? "Opening checkout…" : `Choose ${p.name}`}
                  </Button>
                )}
              </div>
            </Card>
          );
        })}
      </div>

      <p className="text-xs text-fg-dim">
        Payments are processed securely by Razorpay. Your plan activates automatically once payment is confirmed.
        You can cancel anytime; access continues until the end of the paid period.
      </p>
    </div>
  );
}
