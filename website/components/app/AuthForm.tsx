"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Logo } from "@/components/ui";
import { Card, Label, TextInput, Button, Banner } from "./kit";
import { api } from "./api";

export default function AuthForm({ mode }: { mode: "login" | "signup" }) {
  const router = useRouter();
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const isSignup = mode === "signup";

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setErr(null);
    setBusy(true);
    try {
      const url = isSignup ? "/api/auth/signup" : "/api/auth/login";
      const res = await api<{ user: { role?: string } }>(url, {
        method: "POST",
        body: isSignup ? { name, email, password } : { email, password },
      });
      router.replace(res.user?.role === "ADMIN" ? "/admin" : "/dashboard");
      router.refresh();
    } catch (e) {
      setErr(e instanceof Error ? e.message : "Something went wrong.");
      setBusy(false);
    }
  }

  return (
    <main className="relative flex min-h-screen items-center justify-center px-4 py-16">
      <div className="pointer-events-none absolute inset-0 bg-grid opacity-50" aria-hidden />
      <div className="relative w-full max-w-md">
        <Link href="/" className="mb-8 flex justify-center">
          <Logo />
        </Link>
        <Card>
          <h1 className="text-xl font-semibold tracking-tight text-fg">
            {isSignup ? "Create your account" : "Welcome back"}
          </h1>
          <p className="mt-1 text-sm text-fg-muted">
            {isSignup ? "Start your free trial — no card required." : "Sign in to your dashboard."}
          </p>

          <form onSubmit={submit} className="mt-6 flex flex-col gap-4">
            {isSignup && (
              <div>
                <Label>Name</Label>
                <TextInput value={name} onChange={(e) => setName(e.target.value)} placeholder="Your name" autoComplete="name" />
              </div>
            )}
            <div>
              <Label>Email</Label>
              <TextInput
                type="email"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder="you@example.com"
                autoComplete="email"
              />
            </div>
            <div>
              <Label>Password</Label>
              <TextInput
                type="password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder={isSignup ? "At least 8 characters" : "Your password"}
                autoComplete={isSignup ? "new-password" : "current-password"}
              />
            </div>
            {err && <Banner kind="error">{err}</Banner>}
            <Button type="submit" disabled={busy} className="mt-1 w-full">
              {busy ? "Please wait…" : isSignup ? "Create account" : "Sign in"}
            </Button>
          </form>

          <p className="mt-5 text-center text-sm text-fg-muted">
            {isSignup ? (
              <>
                Already have an account?{" "}
                <Link href="/login" className="text-iris-soft hover:underline">
                  Sign in
                </Link>
              </>
            ) : (
              <>
                New here?{" "}
                <Link href="/signup" className="text-iris-soft hover:underline">
                  Create an account
                </Link>
              </>
            )}
          </p>
        </Card>
      </div>
    </main>
  );
}
