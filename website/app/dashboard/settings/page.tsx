"use client";

import { useEffect, useState } from "react";
import { Panel, Label, Select, TextInput, Toggle, Button, Banner } from "@/components/app/kit";
import { api } from "@/components/app/api";

type Config = {
  transcribeModel: string;
  answerModel: string;
  spokenLangHint: string;
  answerLanguage: string;
  answerLength: string;
  autoAnswer: boolean;
};

export default function SettingsPage() {
  const [c, setC] = useState<Config | null>(null);
  const [msg, setMsg] = useState<{ kind: "success" | "error"; text: string } | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    api<{ config: Config }>("/api/dashboard/config").then((r) => setC(r.config)).catch((e) => setMsg({ kind: "error", text: e.message }));
  }, []);

  function set<K extends keyof Config>(k: K, v: Config[K]) {
    setC((p) => (p ? { ...p, [k]: v } : p));
  }

  async function save() {
    if (!c) return;
    setSaving(true);
    setMsg(null);
    try {
      await api("/api/dashboard/config", { method: "PUT", body: c });
      setMsg({ kind: "success", text: "Settings saved. The desktop app picks these up automatically." });
    } catch (e) {
      setMsg({ kind: "error", text: e instanceof Error ? e.message : "Save failed." });
    } finally {
      setSaving(false);
    }
  }

  if (!c) return <p className="text-sm text-fg-muted">Loading…</p>;

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">Meeting settings</h1>
        <p className="mt-1 text-sm text-fg-muted">
          Everything the desktop app uses during a call. No configuration happens in the app itself.
        </p>
      </div>

      {msg && <Banner kind={msg.kind}>{msg.text}</Banner>}

      <Panel title="Languages" desc="How speech is transcribed and how answers are written.">
        <div className="grid gap-4 sm:grid-cols-3">
          <div>
            <Label>Spoken language</Label>
            <Select value={c.spokenLangHint} onChange={(e) => set("spokenLangHint", e.target.value)}>
              <option value="auto">Auto-detect</option>
              <option value="en-IN+hi">English (India) + Hindi</option>
              <option value="en">English</option>
              <option value="hi">Hindi</option>
            </Select>
          </div>
          <div>
            <Label>Answer language</Label>
            <Select value={c.answerLanguage} onChange={(e) => set("answerLanguage", e.target.value)}>
              <option value="en">English</option>
              <option value="hi">Hindi (Devanagari)</option>
              <option value="hinglish">Hinglish (Roman)</option>
            </Select>
          </div>
          <div>
            <Label>Answer length</Label>
            <Select value={c.answerLength} onChange={(e) => set("answerLength", e.target.value)}>
              <option value="short">Short</option>
              <option value="detailed">Detailed</option>
            </Select>
          </div>
        </div>
      </Panel>

      <Panel title="Models" desc="Gemini model IDs. Defaults are fast and cheap; change only if you know what you want.">
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <Label hint="speech → text">Transcription model</Label>
            <TextInput value={c.transcribeModel} onChange={(e) => set("transcribeModel", e.target.value)} />
          </div>
          <div>
            <Label hint="question → answer">Answer model</Label>
            <TextInput value={c.answerModel} onChange={(e) => set("answerModel", e.target.value)} />
          </div>
        </div>
      </Panel>

      <Panel title="Answer mode" desc="How answers are triggered in a call.">
        <Toggle
          checked={c.autoAnswer}
          onChange={(v) => set("autoAnswer", v)}
          label="Automatic answers"
          desc="Answer every detected question automatically. Off = you press a key to answer."
        />
      </Panel>

      <div className="flex justify-end">
        <Button onClick={save} disabled={saving}>
          {saving ? "Saving…" : "Save settings"}
        </Button>
      </div>
    </div>
  );
}
