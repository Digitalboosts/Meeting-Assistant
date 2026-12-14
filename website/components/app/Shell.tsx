"use client";

import { useState } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import {
  LogOut,
  Menu,
  X,
  LayoutDashboard,
  SlidersHorizontal,
  FileText,
  CreditCard,
  MonitorSmartphone,
  Download,
  Gauge,
  Users,
} from "lucide-react";
import { Logo, ThemeToggle } from "@/components/ui";
import { api } from "./api";

interface NavItem {
  href: string;
  label: string;
  icon: React.ComponentType<{ className?: string }>;
}

// Nav lives here (a Client Component) because icon components can't cross the
// server→client boundary. Layouts pass only a plain `section` string.
const NAV: Record<"dashboard" | "admin", NavItem[]> = {
  dashboard: [
    { href: "/dashboard", label: "Overview", icon: LayoutDashboard },
    { href: "/dashboard/settings", label: "Meeting settings", icon: SlidersHorizontal },
    { href: "/dashboard/profile", label: "Resume & context", icon: FileText },
    { href: "/dashboard/billing", label: "Plan & billing", icon: CreditCard },
    { href: "/dashboard/devices", label: "Devices", icon: MonitorSmartphone },
    { href: "/dashboard/download", label: "Download app", icon: Download },
  ],
  admin: [
    { href: "/admin", label: "Overview", icon: Gauge },
    { href: "/admin/users", label: "Users", icon: Users },
  ],
};

export default function Shell({
  section,
  user,
  children,
}: {
  section: "dashboard" | "admin";
  user: { name: string | null; email: string; role: string };
  children: React.ReactNode;
}) {
  const items = NAV[section];
  const pathname = usePathname();
  const router = useRouter();
  const [open, setOpen] = useState(false);

  async function logout() {
    await api("/api/auth/logout", { method: "POST" }).catch(() => {});
    router.replace("/login");
    router.refresh();
  }

  const nav = (
    <nav className="flex flex-col gap-1">
      {items.map((it) => {
        const active = pathname === it.href;
        const Icon = it.icon;
        return (
          <Link
            key={it.href}
            href={it.href}
            onClick={() => setOpen(false)}
            className={`flex items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium transition-colors ${
              active ? "bg-tint/[0.08] text-fg" : "text-fg-muted hover:bg-tint/[0.04] hover:text-fg"
            }`}
          >
            <Icon className="size-[18px]" />
            {it.label}
          </Link>
        );
      })}
    </nav>
  );

  return (
    <div className="min-h-screen">
      {/* Top bar (mobile) */}
      <header className="flex items-center justify-between border-b border-line px-4 py-3 lg:hidden">
        <Logo />
        <button onClick={() => setOpen((v) => !v)} className="rounded-lg border border-line p-2 text-fg">
          {open ? <X className="size-5" /> : <Menu className="size-5" />}
        </button>
      </header>

      <div className="mx-auto flex max-w-7xl gap-0">
        {/* Sidebar */}
        <aside
          className={`${open ? "block" : "hidden"} fixed inset-x-0 top-[57px] z-40 border-b border-line bg-ink-950 p-4 lg:static lg:block lg:w-64 lg:shrink-0 lg:border-b-0 lg:border-r lg:p-6`}
        >
          <div className="mb-6 hidden lg:block">
            <Link href="/">
              <Logo />
            </Link>
          </div>
          {nav}
          <div className="mt-6 border-t border-line pt-4">
            <div className="mb-3 px-1">
              <div className="truncate text-sm font-medium text-fg">{user.name || "Account"}</div>
              <div className="truncate text-xs text-fg-dim">{user.email}</div>
            </div>
            <div className="flex items-center gap-2 px-1">
              <ThemeToggle />
              <button
                onClick={logout}
                className="inline-flex h-9 items-center gap-2 rounded-full border border-line px-3.5 text-sm text-fg-muted transition-colors hover:bg-tint/[0.05] hover:text-fg"
              >
                <LogOut className="size-4" /> Sign out
              </button>
            </div>
          </div>
        </aside>

        {/* Content */}
        <main className="min-w-0 flex-1 px-4 py-6 sm:px-8 sm:py-10">{children}</main>
      </div>
    </div>
  );
}
