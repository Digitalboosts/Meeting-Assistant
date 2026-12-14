import { Apple } from "lucide-react";
import { Windows } from "@/components/ui";

export const metadata = { title: "Download | Meeting Assistant" };

// Stable "latest release" URLs — the GitHub Actions workflow (.github/workflows/desktop-release.yml)
// always publishes assets with these exact names, so these links never break across versions.
const REL = "https://github.com/Digitalboosts/Meeting-Assistant/releases/latest/download";
const WIN = `${REL}/MeetingAssistant-windows-x64.exe`;
const MAC_ARM = `${REL}/MeetingAssistant-macos-arm64.dmg`;
const MAC_INTEL = `${REL}/MeetingAssistant-macos-intel.dmg`;

export default function DownloadPage() {
  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight text-fg">Download the desktop app</h1>
        <p className="mt-1 text-sm text-fg-muted">
          Install, open it, and sign in with your account email and password. It pulls your settings and resume
          from this dashboard automatically — nothing to configure in the app.
        </p>
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <a
          href={WIN}
          className="glass ring-gradient flex items-center gap-4 rounded-2xl p-5 transition-transform hover:-translate-y-0.5"
        >
          <Windows className="size-8 text-sky" />
          <div>
            <div className="text-sm font-semibold text-fg">Windows 10/11</div>
            <div className="text-xs text-fg-dim">64-bit · .exe</div>
          </div>
        </a>
        <a
          href={MAC_ARM}
          className="glass ring-gradient flex items-center gap-4 rounded-2xl p-5 transition-transform hover:-translate-y-0.5"
        >
          <Apple className="size-8 text-fg" />
          <div>
            <div className="text-sm font-semibold text-fg">macOS</div>
            <div className="text-xs text-fg-dim">
              Apple Silicon · .dmg ·{" "}
              <a href={MAC_INTEL} className="underline hover:text-fg">
                Intel Mac
              </a>
            </div>
          </div>
        </a>
      </div>

      <div className="glass rounded-2xl p-5 text-sm text-fg-muted">
        <h3 className="mb-2 text-sm font-semibold text-fg">First launch</h3>
        <p>
          The app is not code-signed yet, so your OS shows a one-time warning:
        </p>
        <ul className="mt-2 list-disc space-y-1 pl-5">
          <li>
            <span className="font-medium text-fg">macOS:</span> right-click the app → <em>Open</em> → <em>Open</em>.
          </li>
          <li>
            <span className="font-medium text-fg">Windows:</span> on the SmartScreen prompt, click{" "}
            <em>More info</em> → <em>Run anyway</em>.
          </li>
        </ul>
      </div>

      <div className="glass rounded-2xl p-5 text-sm text-fg-muted">
        <h3 className="mb-2 text-sm font-semibold text-fg">How sign-in works</h3>
        <ol className="list-decimal space-y-1.5 pl-5">
          <li>Open the app and enter the same email &amp; password you use here.</li>
          <li>The app receives a secure device token — your Gemini usage runs on our servers, metered to your plan.</li>
          <li>Change any setting here and the app refreshes it on its own.</li>
        </ol>
      </div>
    </div>
  );
}
