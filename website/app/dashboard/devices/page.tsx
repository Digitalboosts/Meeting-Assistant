"use client";

import { useEffect, useState } from "react";
import { MonitorSmartphone } from "lucide-react";
import { Card, Button, Banner } from "@/components/app/kit";
import { api } from "@/components/app/api";

interface Device {
  id: string;
  label: string;
  lastSeenAt: string | null;
  createdAt: string;
}

export default function DevicesPage() {
  const [devices, setDevices] = useState<Device[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  async function load() {
    const r = await api<{ devices: Device[] }>("/api/dashboard/devices");
    setDevices(r.devices);
  }
  useEffect(() => {
    load().catch((e) => setMsg(e.message));
  }, []);

  async function revoke(id: string) {
    if (!confirm("Sign this device out? The app will stop working until it signs in again.")) return;
    setBusy(id);
    try {
      await api(`/api/dashboard/devices?id=${id}`, { method: "DELETE" });
      await load();
    } catch (e) {
      setMsg(e instanceof Error ? e.message : "Could not revoke.");
    } finally {
      setBusy(null);
    }
  }

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">Devices</h1>
        <p className="mt-1 text-sm text-fg-muted">
          Desktop apps signed in to your account. Revoke any you don&apos;t recognise.
        </p>
      </div>

      {msg && <Banner kind="error">{msg}</Banner>}

      {devices.length === 0 ? (
        <Card>
          <p className="text-sm text-fg-muted">
            No devices yet. Install the desktop app and sign in — it&apos;ll appear here.
          </p>
        </Card>
      ) : (
        <div className="space-y-3">
          {devices.map((d) => (
            <Card key={d.id} className="!p-4">
              <div className="flex items-center justify-between gap-4">
                <div className="flex items-center gap-3">
                  <MonitorSmartphone className="size-5 text-fg-muted" />
                  <div>
                    <div className="text-sm font-medium text-fg">{d.label}</div>
                    <div className="text-xs text-fg-dim">
                      Added {new Date(d.createdAt).toLocaleDateString("en-IN")}
                      {d.lastSeenAt ? ` · last used ${new Date(d.lastSeenAt).toLocaleString("en-IN")}` : " · not used yet"}
                    </div>
                  </div>
                </div>
                <Button variant="danger" onClick={() => revoke(d.id)} disabled={busy === d.id}>
                  {busy === d.id ? "…" : "Revoke"}
                </Button>
              </div>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
