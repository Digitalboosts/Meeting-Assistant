# Meeting Assistant

A personal Windows desktop app that listens to the audio **Zoom plays on your speakers or headphones**, transcribes the other participants with **Google Gemini**, detects questions, and shows **AI-suggested answers** in a separate, resizable window.

- Captures playback audio with **WASAPI loopback**, so it works with headphones. The microphone is never opened.
- You bring your own Gemini API key. It is stored in **Windows Credential Manager** and nowhere else.
- No Zoom integration, browser extension, OpenAI account or backend server is needed.

> **Status:** I compiled the source and ran the automated tests (174 passed, all with Gemini mocked). I have **not** run the app on Windows, with real audio, with Zoom, or against the live Gemini API. Do the [manual checklist](docs/TESTING.md) before you rely on it.

---

## 1. Requirements

| | |
|---|---|
| OS | Windows 10 version 1809 or later (64-bit), or Windows 11 x64. WASAPI event-driven loopback needs Windows 10 1703+. .NET 10 supports these versions. |
| To run the portable build | Nothing else. The `.exe` is self-contained. |
| To build from source | [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (x64), version 10.0.100 or later. Visual Studio 2022 17.14+/2026 is optional. |
| Gemini | An API key from [Google AI Studio](https://aistudio.google.com/apikey). |

A **Google AI Pro** (or other Gemini app) subscription is separate from Gemini **API** access. It does not give you API quota. Your API limits are shown in AI Studio → *Rate limits*.

---

## 2. Install or build

### Option A — portable executable

1. Copy `MeetingAssistant.exe` (from `artifacts/publish/win-x64/` or the `MeetingAssistant-win-x64-portable.zip`) to any folder.
2. Double-click it. SmartScreen may warn because the exe is unsigned: click **More info → Run anyway** only if you built it yourself or trust where it came from.

### Option B — build from source (PowerShell)

```powershell
cd "path\to\Meeting Assistant"
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1          # restore + build + run tests
.\src\MeetingAssistant.App\bin\Release\net10.0-windows\MeetingAssistant.exe
```

To make a self-contained, single-file portable build plus a zip:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1
# -> artifacts\publish\win-x64\MeetingAssistant.exe
# -> artifacts\MeetingAssistant-win-x64-portable.zip
```

The equivalent raw commands:

```powershell
dotnet test tests\MeetingAssistant.Core.Tests\MeetingAssistant.Core.Tests.csproj -c Release
dotnet publish src\MeetingAssistant.App\MeetingAssistant.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none `
  -o artifacts\publish\win-x64
```

---

## 3. First launch

A short reminder appears once:
- Get participants' permission before you transcribe them.
- Device loopback captures **all** audio on the selected device.
- Audio and text you submit are processed by Google.

You can read it again on the **Privacy & Help** tab.

**Without a key**, local audio testing works. Gemini features tell you that a key is required.

---

## 4. Enter your Gemini key (stays on your PC)

1. Create a key at <https://aistudio.google.com/apikey>. Do **not** paste it into chats, issues or files.
2. In the app, open **Settings**, paste the key into the masked **API key** box, and click **Save / Replace key**.
   - The key goes straight into Windows Credential Manager as `MeetingAssistant/GeminiApiKey` (generic credential, your Windows user only).
   - It is never written to `settings.json`, logs or crash messages, and it is sent only in the `x-goog-api-key` HTTPS header.
3. Click **Test Connection**. This makes free metadata calls only. It checks two things separately:
   - **Authentication:** whether the key is accepted.
   - **Model access:** whether each selected model is visible to the key.
4. Click **Test model access**. This sends one tiny, *billable* request per workflow: a 1-second silent clip, a "reply OK" prompt and, in Live mode, a Live session setup. A model can be listed but still unusable, for example with no free-tier quota (`limit: 0`), the wrong modality or a restricted key. This step proves real access.

To **replace** the key, save a new one. To **delete** it, click **Delete key**.

---

## 5. Choosing models

Defaults were checked against Google's documentation on **2026-10-03** (models, transcription, Live API and pricing pages). You can type any other model ID into the model boxes.

| Purpose | Default | Notes |
|---|---|---|
| Utterance transcription | `gemini-3.5-transcribe` | Dedicated speech-to-text on the Interactions API (`POST /v1beta/interactions`). Auto language detection across 85+ locales, including Hindi and code-switching. Free tier listed. Paid ≈ $0.005/min (Google's estimate). |
| Alternative transcription | `gemini-3.5-flash-lite` | Select *General audio model with transcription prompt*. Prompted for faithful, verbatim output in the original script. Free tier listed. Paid $0.30 per 1M input tokens. |
| Live transcription | `gemini-3.5-transcribe-live` | Live API WebSocket. Interim and final transcripts. 10-minute sessions, reconnected automatically. Free tier listed. Paid ≈ $0.009/min. |
| Answers | `gemini-3.5-flash-lite` | Fast and cheap; thinking defaults to *minimal*. Use `gemini-3.8-flash` for higher quality (more expensive and slower; thinking levels low, medium or high). |

- "Free tier listed" means Google's pricing page lists a free tier for the model. **It does not mean your project has free quota.** Check AI Studio.
- On the free tier, Google's pricing page says content **may be used to improve Google's products**.
- The app **never** enables billing and never switches to another model by itself. If a model fails, you get an explanation (invalid key, restricted key, model not found, unsupported modality, rate limited, daily quota exhausted, billing required or region unsupported), and you choose what to do.

**Language:** *Spoken language hint* can be Auto-detect (the default, good for Hinglish), English (India) + Hindi, English, or Hindi. *Answer language* can be English, Hindi (Devanagari) or Hinglish (Roman script). *Answer length* is Short (the default) or Detailed.

---

## 6. Match the capture device to Zoom

1. In Zoom, open **Settings → Audio → Speaker** and note the device, e.g. *Headphones (Realtek)* or *AirPods*.
   - If Zoom says *Same as System*, pick **Windows default playback device** in Meeting Assistant.
2. In Meeting Assistant, choose the same device in **Playback device**.
   - The list shows which device is the Windows *default* and which is the *default communications* device.
   - Click **Refresh** after you plug in headphones or connect Bluetooth.
3. The device is remembered by its stable Windows endpoint ID.
   - If it is unplugged, it appears as *(not connected)*. Capture resumes automatically when it comes back during a session.

Loopback captures **everything** played on that device, including notification sounds, music and other calls. Mute other apps, or send Zoom to its own device.

---

## 7. Test each stage separately

| Stage | How to test it | What you should see |
|---|---|---|
| **Capture (no key, no network)** | Click **Test Audio**, then play a YouTube video through the chosen device. | The level meter moves, "· speech" appears while someone talks, and the hint line counts detected speech segments. Nothing is sent to Gemini. |
| **Gemini access** | Settings → **Test Connection**, then **Test model access**. | Each check shows **Passed** or a specific reason for failure. |
| **Transcription** | Press **Start Listening (F5)** and play a short English clip, then a Hindi or Hinglish clip. | A gray *"Transcribing…"* line appears after each pause, then the real text replaces it. |
| **Answers** | Pick a detected question (or select transcript lines and click **Use selected as question**), edit it if needed, then **Generate Answer** (Ctrl+Enter). | The answer streams in with code blocks rendered, and **Copy** and **Regenerate** work. |

If speech is missed or noise triggers segments, adjust **Speech threshold** in Settings (−45 dBFS by default; raise it to around −38 for noisy audio, or lower it to around −50 for quiet speakers). Use Test Audio to check the result.

---

## 8. Using it in a meeting

- **Utterance mode** (default): a transcript line appears after each pause (800 ms by default). The beginning of speech is preserved with a 400 ms pre-roll.
- **Live mode**: partial text (italic) streams while people speak, and final lines are committed when they pause. This needs Live-API model access. If it is not available, the app stops with an explanation and you can switch back to Utterance mode.
- **Manual answer mode** (the default on first launch): questions are detected and filled into the editable box, but an answer is generated only when you click **Generate Answer**.
- **Automatic answer mode**: each completed question or request is answered once. This includes requests like "Explain closures" that have no question mark.
  - Greetings, filler and meeting logistics ("can you hear me?") are ignored.
  - Multi-part and follow-up questions are grouped within a short settle time (1.5 s by default).
  - At most one answer is generated at a time with one waiting; a newer question replaces the waiting one, and you are told when that happens.
  - The current answer stays visible (under *Previous answer*) while a replacement streams in.
- **Resume, job description and background**: see [section 8a](#8a-profile--job-context). The assistant is instructed **never to invent** your experience. If a fact is missing, it adds a **Missing detail** note and uses `[placeholders]`.
- **Stop (Shift+F5)** ends capture immediately, discards queued audio, and cancels active requests. Late responses are ignored. Requests that already reached Google may still be processed and billed.
- **Clear Session** removes the transcript, questions and answers. Results that arrive late from earlier requests cannot repopulate it.
- **Export…** saves the transcript and Q&A as text. This only happens when you click it; nothing is saved automatically.

### The separate answer window

Click **Answer window ⧉** (Ctrl+Shift+A). It is resizable and remembers its position. It has its own Copy, Regenerate and text-size buttons (Ctrl +/−), and an optional **Always on top**.

### The private popup (hidden from screen sharing)

Click **Private popup 🔒** (Ctrl+Shift+P). It is a compact, dark, always-on-top window that shows only:

- the **question** (detected from the meeting, or one you typed), and
- the **suggested answer**, which streams in as Gemini writes it.

At the bottom there is an **Ask anything…** box. Type a question and press **Enter** to get an answer. Typed questions use the same model, profile context and answer settings as **Generate Answer**. Automatic mode keeps filling the popup with detected questions.

- Drag the header to move it. Drag an edge to resize. Position and size are remembered.
- Header buttons: text size A−/A+, Copy (Ctrl+Shift+C), Regenerate (Ctrl+R), Close (Esc).
- The popup is not on the taskbar. Reopen it with the button or Ctrl+Shift+P.
- The header badge shows the capture-protection status (see [section 9](#9-screen-sharing--what-is-and-isnt-hidden)).

---

## 8a. Profile & Job Context

Open the **Profile & Job Context** tab. It has three inputs.

| Input | What to put there | How it is used |
|---|---|---|
| **Resume** | Upload a PDF, DOCX or TXT (max 10 MB), or paste the text. | Your stated experience. This is the only basis, together with Additional Background, for first-person claims. |
| **Job description** | Upload or paste the job description. | The employer's **requirements**. It is never treated as skills you have. |
| **Additional Background / Project Details** | Type what the resume leaves out: each project's purpose and technologies, **your exact contribution** (and what others did), challenges and solutions, and verified outcomes or metrics. | Also your stated experience. |

**Workflow**
1. **Upload…** or **Paste** a document. The extracted text appears in the box underneath for **preview and editing**.
   - Uploading again **replaces** the document. **Remove** clears it immediately, including from answers that are being generated.
2. Tick **Use profile context in answers**. Choose what to include: resume only, JD only, background only, or any combination.
3. Click **Apply Context**.
   - Edits do nothing until you apply them. The yellow **UNAPPLIED CHANGES** banner and the "edited — not applied" labels show when your edits are pending.
   - The green status line shows the active version, which documents are loaded, and the approximate token size.
4. Ask questions in Manual or Automatic mode. Each answer's status line shows which context version it used, e.g. `context v3: Resume + JD + Background`.

**What the answers do with it**
- Explain your projects and experience.
- Relate them to the job's requirements.
- Draft introductions and behavioral answers (STAR when your facts support each part).
- Answer follow-ups. Follow-ups always use the **currently applied** context.

**What the answers must not do**
- Invent employers, titles, qualifications, contributions, achievements, metrics or tools.
- Present general knowledge or JD requirements as your experience.

When a personal fact is missing, the answer adds a **Missing detail:** line and a `[placeholder]`. When documents disagree, it adds a **Conflict:** line.

**Fact check:** after each answer, the app flags any number, percentage or amount that appears nowhere in your documents or the question, e.g. *"⚠ Check before saying: 18%"*. This is a local heuristic, not a guarantee. Always read the answer yourself.

**Versioning:** Apply, turning context on or off, and Remove each create a new context version. An answer that was being generated with the old version is **cancelled**, and its late result is ignored. Press **Regenerate** to answer again with the current context.

**Document handling (local, offline)**
- **PDF:** read with PdfPig. Text is rebuilt line by line, keeping section order, dates and bullets. **Scanned or image-only PDFs are not OCR'd.** You get a clear message asking you to paste the text or upload a text-based PDF or DOCX.
- **DOCX:** read with the Open XML SDK. Headings, bullets, tables and the page header (contact details) are kept. Tracked deletions, field codes and embedded objects are ignored.
- **TXT:** UTF-8 or UTF-16. Other encodings are read as Latin-1, with a warning.
- **Rejected with an explanation:**
  - password-protected PDFs and Office files;
  - macro-enabled files (`.docm`, or macro-enabled content renamed `.docx`);
  - legacy `.doc` files;
  - corrupt or renamed files;
  - binary data;
  - files over 10 MB, or text over 300,000 characters.
- **Nothing is executed:** no macros, scripts or embedded content are run, and text inside documents is treated as data, never as instructions.

**Long documents**
- If the applied text fits the budget, it is sent **verbatim**. The budget is 12,000 estimated tokens, capped at ¼ of the model's input limit.
- If it doesn't fit, each answer gets a **verbatim outline** (headings, role/date lines, skills) plus the **original excerpts most relevant to the question**.
- The prompt states exactly which sections were left out, so nothing is silently truncated.
- Derived outlines and excerpts are cached by content hash and rebuilt only when the text changes.

**Privacy**
- By default, documents and extracted text stay **in memory only**. The original file bytes are discarded right after extraction.
- **Remember on this Windows account** saves the *applied* profile to `%LOCALAPPDATA%\MeetingAssistant\profile.dat`, encrypted with **user-scoped Windows DPAPI**. Only your Windows account on this PC can decrypt it.
- **Delete Saved Profile** removes that file and turns remembering off.
- Logs never contain document text; they record only kind, format and size.
- **When context is ON, the applied text is sent to Google Gemini with every answer request.**

**Upgrading from the first version:** the old plain-text "background" field in Settings is moved once into **Additional Background**. If you had chosen to remember it, it is stored encrypted, and the plain-text copy is removed from `settings.json`.

### Check answers against your documents with real Gemini (optional)

The automated tests only check what the app **sends** to Gemini. To see what Gemini actually **answers**, run the evaluation tool. It uses fictional sample documents (in `docs/samples`) or your own files:

```powershell
$env:GEMINI_API_KEY = "<your key>"     # this PowerShell window only; never commit it
dotnet run --project tools\MeetingAssistant.ProfileEval -- --model gemini-3.5-flash-lite
# options: --resume my.pdf --jd jd.docx --background notes.txt     --dry-run (print prompts, no key, no cost)
```

It asks five questions and applies automatic checks:
- "Tell me about yourself."
- "Explain the project mentioned in your resume."
- "What was your contribution?"
- "How does your experience match this role?"
- A question about revenue and user numbers that the resume doesn't contain.

The checks look for: facts used; no claimed Kubernetes experience (the JD requires it but the resume doesn't have it); a "Missing detail" note; no unsupported numbers; and a planted "5 years vs. dates" conflict. It writes a Markdown report. Each question is one billable request.

---

## 9. Screen sharing — what is and isn't hidden

- **The private popup is excluded from screen capture.** It calls the Windows API `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)`. You still see it on your monitor, but Zoom, Teams, Google Meet, OBS, Snipping Tool and other capture tools leave it out, **even when you share your entire screen**.
  - The badge reads **Hidden from screen share** (green) when protection is active.
  - On Windows 10 versions older than 2004 (build 19041), viewers see a **black box** instead (amber badge). Update Windows to hide it fully.
  - If Windows refuses (red badge, and a warning in the main window), the popup is captured normally.
- **The protection covers only the popup.** The main window and the separate answer window are captured normally. Minimise them before you share your entire screen.
- **Sharing a specific application window** in Zoom (for example only your IDE or browser) also leaves the other app windows out.
- Nothing hides a window from a camera or phone pointed at your screen, or from capture done on another device.
- **Always on top** only keeps a window above others; it is not what hides the popup.

**Visibility test (manual):** join a test meeting from a second device. Open the private popup, type a test question and share your **entire screen**, with the popup on each monitor. Check on the second device that the popup is not visible. I have **not** verified this on a real system (it is built on the documented Windows API). Trust only what you observe yourself.

---

## 10. Privacy and security

- Audio and transcripts are kept **in memory only**. The transcript is bounded to the last 500 lines and is discarded on Clear or exit.
- Requests use `store: false`, so Interactions are not stored server-side for later retrieval.
- Audio segments are sent inline (base64 WAV). No files are uploaded, so nothing needs deleting remotely.
- Transcripts, resume, job description and background text are treated as **untrusted**:
  - They are wrapped in delimiters, and the model is told to ignore instructions inside them.
  - The model has no tools, and the app never executes or acts on model output.
  - Spoken instructions therefore cannot reveal the key (the key is never part of any prompt), change settings, run commands or read files.
- **Diagnostic logs** are in `%LOCALAPPDATA%\MeetingAssistant\logs`. They contain metadata only (event names, error kinds and HTTP codes). They never contain keys, transcripts, answers, resume, job-description or background text, and every line also passes a key redactor. The last 5 daily files are kept.
- This is a **personal bring-your-own-key** app. Never build a shared key into a copy for other people.

### Delete saved credentials and local settings

- In the app: **Settings → Delete all local data** removes the key, the encrypted saved profile (`profile.dat`), `settings.json` and the logs.
- Only the profile: **Profile & Job Context → Delete Saved Profile** (and **Remove** to clear it from memory).
- Manually:

  ```powershell
  cmdkey /list | findstr MeetingAssistant          # shows the stored credential, if any
  cmdkey /delete:MeetingAssistant/GeminiApiKey     # or: Control Panel → Credential Manager → Windows Credentials
  Remove-Item -Recurse "$env:LOCALAPPDATA\MeetingAssistant"
  ```

---

## 11. Cost controls

The status bar shows:
- request counts and seconds of audio sent;
- **actual token usage reported by Gemini**;
- an estimate clearly labelled *"if billed at paid-tier list prices (verified 2026-10-03)"*. When a response has no usage data, the estimate is based on audio length (25 or 32 tokens per second).

Free-tier usage is not charged but is rate-limited. Nothing here promises unlimited free use.

Other cost controls:
- Silence is never uploaded. A local voice-activity detector sends only speech segments, at least 350 ms of speech and at most 20 s each.
- The transcription queue is bounded (4 segments by default). When it is full, the oldest segment is **skipped and marked in the transcript**, never silently lost.
- **Retries:**
  - Only failures the server explicitly reported are retried: `429 rate_limit_exceeded`, `500` and `503`. At most 3 attempts, honouring `Retry-After`/`RetryInfo`.
  - Connection failures that happen before the request is sent are also retried.
  - Invalid keys, daily quota, billing and invalid requests are **never** retried.
  - **Timeouts and dropped connections are not retried automatically**, to avoid duplicate billing. Failed segments get a **Retry** button instead.

---

## 12. Troubleshooting

| Symptom | What to check |
|---|---|
| Meter does not move | Wrong device: match Zoom's *Speaker*. Check that sound actually plays on that device and that the device is not muted. Exclusive-mode apps can block loopback, so turn off *Allow applications to take exclusive control* in the Sound control panel. DRM-protected streams may be silent in loopback. |
| Meter moves but no transcript lines | Is Test Audio (not Start Listening) still running? Is the threshold too high? Is a key saved? See the Activity tab. |
| "No free-tier quota (limit 0)" / "billing required" | Your project has no free quota for that model. Pick another model or enable billing yourself in AI Studio. |
| "Rate limit reached" | Wait. The app pauses transcription for the time Gemini requests and keeps a bounded queue. Lower the request rate by using a longer silence setting. |
| "Daily quota exhausted" | The session stops. Wait for the reset or change the model. |
| Live mode stops immediately | Your key may not have Live access to `gemini-3.5-transcribe-live`. Use Utterance mode. |
| Hindi appears in Roman script, or the reverse | Set *Spoken language hint* to Hindi or English (India) + Hindi, or use the general-audio-model engine, which writes Hindi in Devanagari. |
| Bluetooth headset sounds bad or capture stops | Headsets switch to the "Hands-Free" profile during calls. Select the device Zoom actually uses (often the *Headset* endpoint), then Refresh. Capture restarts automatically on device or format changes. |
| SmartScreen blocks the exe | The build is unsigned. Build from source yourself, or choose *More info → Run anyway* if you trust the file. |
| Corporate proxy | Uses the Windows system proxy through .NET's `HttpClient`. TLS inspection proxies may block WebSockets (Live mode). |

---

## 13. Architecture

```
MeetingAssistant.sln
├─ src/MeetingAssistant.Core        (net10.0, platform-neutral, unit-tested)
│   Audio/   SampleConverter, StreamingResampler (windowed-sinc → 16 kHz), WavEncoder, AudioSegmenter (RMS VAD, pre-roll, min/max)
│   Gemini/  GeminiRestClient (x-goog-api-key, timeouts, safe retries), GeminiTranscriptionService (Interactions API),
│            GeminiAnswerService (SSE streaming), GeminiLiveTranscriber (Live API WebSocket), GeminiConnectionTester,
│            InteractionParser, GeminiErrorMapper, PromptBuilder, ModelCatalog
│   Session/ SessionController (capture → segment → bounded queue → transcribe → questions → answers; Stop/Clear epochs),
│            QuestionDetector, QuestionCoordinator, AnswerCoordinator, TranscriptDeduplicator, BoundedWorkQueue, UsageTracker, MarkdownLite
│   Profile/ DocumentTextExtractor (PDF/DOCX/TXT), ProfileContextService (draft vs. versioned applied snapshot, cache,
│            outline + excerpt selection), ProfileStore (encrypted via IDataProtector), AnswerFactCheck, ProfileMigration
│   Settings/ AppSettings + SettingsService (JSON, no secrets)
├─ src/MeetingAssistant.App         (net10.0-windows, WPF, MVVM + Microsoft.Extensions.DependencyInjection)
│   Services/ AudioDeviceService (NAudio MMDeviceEnumerator + notifications), LoopbackCaptureService (WasapiLoopbackCapture),
│             SecureCredentialStore (Credential Manager P/Invoke), DpapiProtector (profile encryption)
│   ViewModels/, Views/ (MainWindow, AnswerWindow, AnswerPopup), Infrastructure/ (Markdown → FlowDocument)
├─ tests/MeetingAssistant.Core.Tests (xUnit, Gemini mocked)
└─ tools/MeetingAssistant.ProfileEval (opt-in REAL Gemini evaluation of profile answers)
```

How the main pieces fit together:
- **Audio callback:** the capture callback only converts the format and enqueues the audio. No I/O or network happens there.
- **Processing task:** a background task resamples and segments the audio, and synthesises silence, because loopback delivers no packets while nothing plays.
- **Network work:** a separate worker does all transcription requests.
- **UI updates:** every UI update goes through the dispatcher and is checked against a session epoch. This is how Stop and Clear reject late results.

### Dependencies (pinned)

| Package | Version | Used for |
|---|---|---|
| .NET SDK / runtime | 10.0 (LTS) | `global.json` pins 10.0.100 with `latestFeature` roll-forward |
| NAudio.Core, NAudio.Wasapi | 2.4.0 | WASAPI loopback and device enumeration. The 2.x line has documented loopback APIs; 3.x was released in Aug 2026 and was not adopted yet. |
| Microsoft.Extensions.DependencyInjection | 10.0.12 | DI container |
| UglyToad.PdfPig | 0.1.16 | Local PDF text extraction (maintained; no OCR) |
| DocumentFormat.OpenXml | 3.5.1 | Local DOCX text extraction (Microsoft Open XML SDK) |
| System.Security.Cryptography.ProtectedData | 10.0.12 | User-scoped DPAPI encryption of the optional saved profile |
| xunit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 2.9.3 / 3.1.5 / 18.10.1 | Tests only |

Gemini is called with `HttpClient`, `ClientWebSocket` and `System.Text.Json` directly. No Gemini SDK is required.

---

## 14. Known limitations

- **Untested on Windows:** I built it on macOS. I did not run the UI, capture, Credential Manager, Zoom, or real Gemini calls (see [docs/TESTING.md](docs/TESTING.md)).
- **Device-wide loopback only:** per-application (process) loopback capture is not implemented.
- **Inline audio with `gemini-3.5-transcribe`:** the transcription guide's examples use uploaded file URIs. This app sends audio **inline**, which the Interactions API documents as a general input method (≤100 MB). If your key/model rejects inline audio, switch the engine to *General audio model*.
- **Live-mode message handling:** final transcripts are accumulated and committed on `turnComplete`, local end-of-speech, or 1.2 s of quiet. The exact server behaviour should be confirmed with the manual checklist.
- **Heuristic question detection:** it is local and free but imperfect, for example for rhetorical questions or questions without cue words. Manual mode is the default for this reason.
- **Answer quality:** answers are AI-generated and can be wrong. Always review them.
- **Unsigned executable:** the published exe is not code-signed.
- **Profile & Job Context limits:**
  - No OCR, so scanned PDFs must be pasted as text.
  - Multi-column PDF resumes can come out in mixed reading order. Check the preview.
  - Text in Word text boxes or shapes may be missed.
  - Long-document excerpt selection uses keyword overlap, not embeddings.
  - The "Missing detail" and "Conflict" behaviour depends on Gemini following instructions. It has only been checked in the prompt, not against the live API.
  - The number fact check is heuristic.
