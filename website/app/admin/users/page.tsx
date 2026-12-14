"use client";

import { useEffect, useState } from "react";
import { Card, TextInput } from "@/components/app/kit";
import { api } from "@/components/app/api";

interface Row {
  id: string;
  email: string;
  name: string | null;
  role: string;
  createdAt: string;
  plan: string;
  status: string;
  periodEnd: string | null;
  devices: number;
  today: { answers: number; transcriptionMinutes: number };
}

const statusTone: Record<string, string> = {
  ACTIVE: "bg-mint/15 text-mint",
  TRIAL: "bg-sky/15 text-sky",
  PAST_DUE: "bg-amber/15 text-amber",
  CANCELLED: "bg-red-500/15 text-red-300",
  EXPIRED: "bg-ink-700 text-fg-dim",
};

export default function AdminUsers() {
  const [rows, setRows] = useState<Row[]>([]);
  const [total, setTotal] = useState(0);
  const [q, setQ] = useState("");
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    const t = setTimeout(() => {
      api<{ total: number; users: Row[] }>(`/api/admin/users?q=${encodeURIComponent(q)}`)
        .then((r) => {
          setRows(r.users);
          setTotal(r.total);
        })
        .catch((e) => setErr(e.message));
    }, 250);
    return () => clearTimeout(t);
  }, [q]);

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-fg">Users</h1>
          <p className="mt-1 text-sm text-fg-muted">{total} total accounts</p>
        </div>
        <div className="w-full max-w-xs">
          <TextInput placeholder="Search email or name…" value={q} onChange={(e) => setQ(e.target.value)} />
        </div>
      </div>

      {err && <p className="text-sm text-red-300">{err}</p>}

      <Card className="!p-0">
        <div className="overflow-x-auto">
          <table className="w-full min-w-[720px] text-sm">
            <thead>
              <tr className="border-b border-line text-left text-xs uppercase tracking-wider text-fg-dim">
                <th className="px-5 py-3 font-medium">User</th>
                <th className="px-5 py-3 font-medium">Plan</th>
                <th className="px-5 py-3 font-medium">Status</th>
                <th className="px-5 py-3 font-medium">Today</th>
                <th className="px-5 py-3 font-medium">Devices</th>
                <th className="px-5 py-3 font-medium">Joined</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((u) => (
                <tr key={u.id} className="border-b border-line/60 last:border-0">
                  <td className="px-5 py-3">
                    <div className="font-medium text-fg">{u.name || "—"}</div>
                    <div className="text-xs text-fg-dim">{u.email}</div>
                    {u.role === "ADMIN" && (
                      <span className="mt-1 inline-block rounded bg-iris/15 px-1.5 py-0.5 text-[10px] font-medium text-iris-soft">
                        ADMIN
                      </span>
                    )}
                  </td>
                  <td className="px-5 py-3 text-fg-muted">{u.plan}</td>
                  <td className="px-5 py-3">
                    <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${statusTone[u.status] ?? ""}`}>
                      {u.status.toLowerCase()}
                    </span>
                  </td>
                  <td className="px-5 py-3 text-fg-muted">
                    {u.today.answers} ans · {u.today.transcriptionMinutes} min
                  </td>
                  <td className="px-5 py-3 text-fg-muted">{u.devices}</td>
                  <td className="px-5 py-3 text-fg-dim">{new Date(u.createdAt).toLocaleDateString("en-IN")}</td>
                </tr>
              ))}
              {rows.length === 0 && (
                <tr>
                  <td colSpan={6} className="px-5 py-10 text-center text-fg-dim">
                    No users found.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      </Card>
    </div>
  );
}
