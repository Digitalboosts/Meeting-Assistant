"use client";

import { useEffect, useRef, useState } from "react";
import { Upload } from "lucide-react";
import { Panel, Label, TextArea, Toggle, Button, Banner } from "@/components/app/kit";
import { api } from "@/components/app/api";

function UploadBtn({ onText, onError }: { onText: (t: string) => void; onError: (m: string) => void }) {
  const ref = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  async function pick(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file) return;
    setBusy(true);
    try {
      const fd = new FormData();
      fd.append("file", file);
      const res = await fetch("/api/dashboard/upload", { method: "POST", body: fd });
      const data = await res.json();
      if (!res.ok) throw new Error(data?.error || "Upload failed");
      onText(data.text);
    } catch (err) {
      onError(err instanceof Error ? err.message : "Upload failed");
    } finally {
      setBusy(false);
      if (ref.current) ref.current.value = "";
    }
  }
  return (
    <>
      <input ref={ref} type="file" accept=".pdf,.docx,.txt" className="hidden" onChange={pick} />
      <button
        type="button"
        onClick={() => ref.current?.click()}
        disabled={busy}
        className="inline-flex h-9 items-center gap-2 rounded-full border border-line-strong bg-tint/[0.03] px-3.5 text-xs font-medium text-fg transition-colors hover:bg-tint/[0.07] disabled:opacity-50"
      >
        <Upload className="size-3.5" />
        {busy ? "Reading…" : "Upload PDF/DOCX"}
      </button>
    </>
  );
}

type Profile = {
  useProfileContext: boolean;
  includeResume: boolean;
  includeJd: boolean;
  includeBackground: boolean;
  resumeText: string;
  jdText: string;
  backgroundText: string;
};

const KEYS: (keyof Profile)[] = [
  "useProfileContext",
  "includeResume",
  "includeJd",
  "includeBackground",
  "resumeText",
  "jdText",
  "backgroundText",
];

export default function ProfilePage() {
  const [p, setP] = useState<Profile | null>(null);
  const [msg, setMsg] = useState<{ kind: "success" | "error"; text: string } | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    api<{ config: Record<string, unknown> }>("/api/dashboard/config")
      .then((r) => {
        const picked = Object.fromEntries(KEYS.map((k) => [k, r.config[k]])) as Profile;
        setP(picked);
      })
      .catch((e) => setMsg({ kind: "error", text: e.message }));
  }, []);

  function set<K extends keyof Profile>(k: K, v: Profile[K]) {
    setP((prev) => (prev ? { ...prev, [k]: v } : prev));
  }

  async function save() {
    if (!p) return;
    setSaving(true);
    setMsg(null);
    try {
      await api("/api/dashboard/config", { method: "PUT", body: p });
      setMsg({ kind: "success", text: "Saved. Answers will now be grounded in these documents." });
    } catch (e) {
      setMsg({ kind: "error", text: e instanceof Error ? e.message : "Save failed." });
    } finally {
      setSaving(false);
    }
  }

  if (!p) return <p className="text-sm text-fg-muted">Loading…</p>;

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">Resume &amp; context</h1>
        <p className="mt-1 text-sm text-fg-muted">
          Paste your resume, the job description and any extra background. Answers stay grounded in these — the
          assistant is told never to invent facts.
        </p>
      </div>

      {msg && <Banner kind={msg.kind}>{msg.text}</Banner>}

      <Panel title="Grounding" desc="Turn context on, and choose which documents to include.">
        <div className="space-y-3">
          <Toggle
            checked={p.useProfileContext}
            onChange={(v) => set("useProfileContext", v)}
            label="Use my documents in answers"
            desc="When on, the documents below are sent with every answer request."
          />
          <div className="grid gap-3 sm:grid-cols-3">
            <Toggle checked={p.includeResume} onChange={(v) => set("includeResume", v)} label="Resume" />
            <Toggle checked={p.includeJd} onChange={(v) => set("includeJd", v)} label="Job description" />
            <Toggle checked={p.includeBackground} onChange={(v) => set("includeBackground", v)} label="Background" />
          </div>
        </div>
      </Panel>

      <Panel
        title="Resume"
        action={
          <UploadBtn
            onText={(t) => set("resumeText", t)}
            onError={(m) => setMsg({ kind: "error", text: m })}
          />
        }
      >
        <Label hint="upload or paste">Your experience</Label>
        <TextArea
          value={p.resumeText}
          onChange={(e) => set("resumeText", e.target.value)}
          placeholder="Upload a PDF/DOCX or paste your resume here…"
          rows={8}
        />
      </Panel>

      <Panel
        title="Job description"
        action={
          <UploadBtn onText={(t) => set("jdText", t)} onError={(m) => setMsg({ kind: "error", text: m })} />
        }
      >
        <Label hint="the role's requirements">Job description</Label>
        <TextArea
          value={p.jdText}
          onChange={(e) => set("jdText", e.target.value)}
          placeholder="Upload or paste the job description…"
          rows={6}
        />
      </Panel>

      <Panel title="Additional background">
        <Label hint="projects, contributions, metrics">Extra details</Label>
        <TextArea
          value={p.backgroundText}
          onChange={(e) => set("backgroundText", e.target.value)}
          placeholder="Anything your resume leaves out: each project's purpose, your exact contribution, outcomes…"
          rows={6}
        />
      </Panel>

      <div className="flex justify-end">
        <Button onClick={save} disabled={saving}>
          {saving ? "Saving…" : "Save context"}
        </Button>
      </div>
    </div>
  );
}
