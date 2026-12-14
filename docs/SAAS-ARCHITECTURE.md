# Meeting Assistant — SaaS Architecture & Build Plan

This turns the personal bring-your-own-key desktop app into a hosted product with
subscriptions, a user dashboard, and a super-admin console.

## Decisions (locked)

| Decision | Choice |
|---|---|
| AI cost model | **We provide the AI.** One Gemini key lives on the server. Users subscribe; usage is metered and capped per plan. The key is **never** shipped to clients. |
| Payments | **Razorpay** (India-first: UPI + cards). Recurring subscriptions + webhooks. |
| Desktop app | **Cross-platform (Windows + macOS)** via .NET / Avalonia, reusing `MeetingAssistant.Core`. |

## Shape

```
                         ┌───────────────────────────────────────────────┐
                         │  web app  (Next.js full-stack, ONE deploy)      │
   Browser ───────────▶  │   /                 marketing site (existing)  │
                         │   /login /signup    auth                        │
   User dashboard ─────▶ │   /dashboard        config, profile, usage, billing
   Super admin ────────▶ │   /admin            subscribers, revenue, users │
                         │   /api/*            REST + webhooks + AI proxy  │
                         └───────────────┬───────────────────────────────┘
                                         │ holds the Gemini key
                                         │ meters + caps usage per plan
   Desktop app ──────────────────────────┘
   (.NET / Avalonia)   captures audio → streams to /api/v1/* → shows Q&A popup
```

The desktop app is a **thin client**: it logs in, pulls the user's config, captures
meeting audio, sends it to our proxy, and renders only the **question + answer** popup.
All configuration lives in the dashboard.

## Build stages

- [x] **Stage 1 — Backend foundation** (DONE — builds + smoke-tested)
  - [x] DB schema (Prisma): User, Subscription, UsageRecord, UserConfig, DeviceToken, Payment
  - [x] Email/password auth (cookie session via `jose`, hashing via `bcryptjs`)
  - [x] Plan definitions + per-day usage caps
  - [x] Dashboard: overview, meeting settings, resume/context, billing, download
  - [x] Super-admin: counts, revenue, searchable user list
  - [x] Razorpay: create subscription + verify webhook
  - [x] Metered Gemini proxy: `/api/v1/transcribe`, `/api/v1/answer` (SSE), `/api/v1/config`
  - [x] Device login for the desktop app
  - [x] Seed script (`npm run db:seed`) → first super-admin + demo data
- [x] **Stage 2 — Web production-ready** (DONE — builds + smoke-tested)
  - [x] Resume/JD upload with server-side text extraction (PDF via pdfjs-dist 3.x legacy, DOCX via mammoth, TXT) — all three verified
  - [x] Subscription cancel/manage (cancel at period end) + renewal date in UI
  - [x] Device management (list + revoke device tokens)
  - [x] Legal pages required for Razorpay activation: `/terms`, `/privacy`, `/refund`, `/contact` (review-ready templates — fill `company` in `lib/site.ts`)
  - [x] Footer + nav updated for the hosted, cross-platform model
- [x] **Stage 3 — Desktop app (Avalonia)** (compiles on macOS for both `net10.0` and `net10.0-windows`; 0 errors)
  - [x] Project `src/MeetingAssistant.Desktop`, reuses `Core` (resampler, segmenter, WAV, question detector)
  - [x] Sign-in window → device token (saved locally) → opens popup
  - [x] **Q&A-only popup**: question + streamed answer + "Ask anything" box + listen pause/resume; draggable, topmost, no taskbar
  - [x] `MeetingPipeline`: capture → 16 kHz resample → VAD segment → `/api/v1/transcribe` → question detect → `/api/v1/answer` (SSE)
  - [x] Windows system-audio loopback (WASAPI via NAudio), Windows-only via multi-target + `#if WINDOWS`
  - [x] Screen-share exclusion on Windows (`SetWindowDisplayAffinity`)
  - [x] **macOS live capture** — CoreAudio `AudioQueue` input (`MacAudioCapture`), verified at runtime
        (`--selftest-audio` captured 48 kHz mono); user routes system audio via BlackHole
  - [x] macOS screen-share hide — `NSWindow.sharingType = None` via ObjC runtime; **runtime-verified** (`--selftest-sharing`: created a real NSWindow, sharingType flipped 1→0). Best-effort — confirm the visual result against a real Zoom/Meet share.
  - [ ] Not yet launched on a real screen (built headless here); run with `dotnet run --project src/MeetingAssistant.Desktop -f net10.0`
- [ ] **Stage 4 — Go-live**: production DB (Postgres), deploy, Razorpay live keys, seed the admin account.

> Note on PDF parsing: use **pdfjs-dist 3.x legacy** (`pdfjs-dist/legacy/build/pdf.js`). The newer `unpdf` / pdfjs 4.x builds require Node 22 globals (`Iterator`, `Promise.withResolvers`) and fail on Node 20.

## Environment variables (`website/.env`)

```
DATABASE_URL=            # file:./dev.db (dev)  |  postgres://... (prod)
AUTH_SECRET=             # random 32+ bytes, signs session cookies
GEMINI_API_KEY=          # the OWNER's key — server-side only
RAZORPAY_KEY_ID=
RAZORPAY_KEY_SECRET=
RAZORPAY_WEBHOOK_SECRET=
RAZORPAY_PLAN_MONTHLY=   # Razorpay plan id for ₹499/mo
RAZORPAY_PLAN_YEARLY=    # Razorpay plan id for ₹3999/yr
APP_URL=                 # https://yourdomain.com
```

## Run it locally

```bash
cd website
cp .env.example .env          # fill in AUTH_SECRET at minimum; GEMINI_API_KEY to get real answers
npm install
npm run db:push               # create the SQLite dev database
npm run db:seed               # create the super-admin (SEED_ADMIN_* in .env) + demo data
npm run dev                   # http://localhost:3000
```

- Marketing site: `/` · Sign up: `/signup` · Dashboard: `/dashboard` · Admin: `/admin`
- Admin login uses `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD`.
- `AGENTS.md` in `website/` is auto-generated by Next 16; harmless (disable via `agentRules:false` in next.config).

## Go-live checklist (Stage 4)

1. Switch `prisma/schema.prisma` datasource to `postgresql`, set `DATABASE_URL` to a managed Postgres (Neon/Supabase/Render).
2. Set real `GEMINI_API_KEY`, `AUTH_SECRET` (`openssl rand -base64 48`), `APP_URL`.
3. Razorpay: create the two Plans (₹499/mo, ₹3999/yr), put their ids in `RAZORPAY_PLAN_*`; set live keys; add webhook → `https://yourdomain.com/api/billing/webhook` with events `subscription.*` and `payment.captured`; set `RAZORPAY_WEBHOOK_SECRET`.
4. Deploy (Vercel/Render), run `prisma migrate deploy` + seed the admin.

## Known hard problem (desktop, macOS)

System-audio (loopback) capture is easy on Windows (WASAPI) but restricted on macOS:
it needs either macOS 13+ ScreenCaptureKit audio or a virtual device (e.g. BlackHole).
The screen-share-hiding feature is also Windows-reliable and only best-effort on macOS.
Tracked in Stage 3.
