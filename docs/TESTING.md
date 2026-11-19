# Test report and Windows manual checklist

The automated tests last ran on 2026-10-04 on macOS (arm64) with .NET SDK 10.0.401.

That machine cannot run WPF, WASAPI or Credential Manager. Results are therefore split into:
- **automated tests:** platform-neutral logic, with Gemini mocked;
- **build verification:** compiling the Windows app;
- **manual Windows checks:** not run.

## 1. Build verification

| Item | Result |
|---|---|
| `dotnet build MeetingAssistant.sln -c Release` (Core, WPF App, Tests) | **Passed** — 0 warnings, 0 errors. The WPF project was compiled with `EnableWindowsTargeting`. |
| `dotnet publish … -r win-x64 --self-contained -p:PublishSingleFile=true` | **Passed** — produced `MeetingAssistant.exe`, about 65 MB, `PE32+ executable (GUI) x86-64, for MS Windows`. |
| App launched on Windows | **Not Run** (no Windows environment available) |

## 2. Automated tests — 174 Passed, 0 Failed, 0 Skipped (125 original + 49 for Profile & Job Context)

The Gemini HTTP and WebSocket endpoints, the audio device and the dispatcher are replaced with fakes in these tests. The production services are the real implementations.

| Area (required by the spec) | Test class(es) | Result |
|---|---|---|
| Segmentation and preserving the start of speech | `AudioSegmenterTests` — pre-roll keeps the exact onset samples; finalises after the silence interval only; short trail | Passed (10) |
| Silence suppression and maximum segment handling | `AudioSegmenterTests` — silence/low noise never emitted; short clicks discarded; 45 s of speech split into contiguous, flagged ≤20 s segments with no lost samples; soft cut at a quiet frame; synthetic silence for packet-less loopback | Passed |
| Format conversion | `ResamplerTests`, `SampleConversionTests` — 48 k→16 k frequency and level preserved; 12 kHz is not aliased; 44.1 k input; chunking-invariant; PCM16/24/float down-mix; WAV header | Passed (7) |
| Transcript deduplication | `TranscriptDeduplicatorTests` | Passed (3) |
| Question detection and grouping | `QuestionDetectorTests` (English, Hindi, Hinglish, imperatives without "?", greetings, filler, logistics, first-person statements); `QuestionCoordinatorTests` (multi-part, forced-cut continuation, duplicates, settle time) | Passed (29) |
| Queue bounds | `BoundedWorkQueueTests`, `SessionControllerTests.Transcription_backlog_is_bounded_and_skips_are_visible` | Passed |
| Stop/Clear cancellation and stale-result rejection | `SessionControllerTests` (Stop cancels in-flight work and late text never appears; no submissions after Stop; Clear invalidates old work while listening continues); `AnswerCoordinatorTests` (latest-wins, one answer per question, a manual request interrupts, stale results ignored) | Passed (15) |
| Gemini response parsing and error handling | `InteractionParserTests`, `GeminiErrorMapperTests`, `GeminiAnswerServiceTests`, `LiveProtocolTests` | Passed (33) |
| Retry and billing safety | `GeminiRestClientTests` — key only in the header; bounded retries of server-reported 429/503 only; `Retry-After` honoured; no retry for auth, quota, billing or invalid requests; no retry for ambiguous timeouts or dropped connections | Passed (12) |
| Prompt-injection hardening, settings, redaction, cost labels | `PromptBuilderTests`, `SettingsServiceTests`, `RedactorTests`, `UsageTrackerTests`, `GeminiServiceRequestTests` | Passed (11) |

Run them yourself:

```powershell
dotnet test tests\MeetingAssistant.Core.Tests\MeetingAssistant.Core.Tests.csproj -c Release
```

### Profile & Job Context (added 2026-10-04) — 49 Passed

All Gemini calls are **mocked**. These tests verify what the app extracts, stores and **sends**. They do not verify Gemini's answers.

| Requirement | Tests | Result |
|---|---|---|
| Document extraction | `DocumentExtractionTests` (20). Real PDFs are generated in-test with PdfPig and real DOCX files with the Open XML SDK. Covers: line, date and section order; multi-page; headings, bullets, tables and header contact details; tracked deletions excluded; UTF-8, UTF-16 and Latin-1 TXT | Passed |
| Extraction failures | Same class: image-only ("scanned") PDF gets an explicit no-text error and is never a silent success; hand-built encrypted PDF is reported password-protected; corrupt or renamed PDF/DOCX/TXT; password-protected Office container; macro-enabled package even when renamed `.docx`; `.doc`/`.rtf`/`.exe`; size and length limits | Passed |
| Resume-only, JD-only and combined context; include toggles | `ProfileContextSelectionTests` | Passed |
| Disabled context excluded from requests | `ProfileContextSelectionTests.Disabled_context…`, `ProfileInvalidationTests.Disabling_context…` | Passed |
| Unapplied edits not used until Apply; versions | `ProfileContextSelectionTests.Edits_need_apply…` | Passed |
| Context updates invalidate stale answers | `ProfileInvalidationTests`: Apply, disable and remove cancel the in-flight request; its late result never shows; the next request uses the new snapshot; stale jobs are rejected | Passed (5) |
| Removal clears text, applied context and derived cache | `ProfileContextSelectionTests.Removing_a_document…` | Passed |
| Cache reuse | `…Derived_context_is_cached…` (rebuilt only when text changes) | Passed |
| Long documents | `LongDocumentTests` (3): roughly 25k-token resume against a 4k budget; verbatim outline keeps names, dates and headings; the relevant excerpt is retrieved verbatim; omission note present; stays within budget; short docs are sent verbatim; conservative token estimates and model-limit budget | Passed |
| Secure optional persistence | `ProfileStoreTests` (3): encrypted file contains no plaintext and round-trips; tampered or foreign files fail safely; delete; migration of the v1.0 plain-text background into the encrypted profile. **A fake protector stands in for DPAPI**, because DPAPI is not available on macOS. | Passed |
| Prompt evidence rules and injection hardening | `FictionalScenarioPromptTests`, `PromptBuilderTests` | Passed |
| Fictional scenarios (requirement 14) — **prompt construction only** | `FictionalScenarioPromptTests`: for all four supported questions the prompt contains the needed facts and the contribution boundary; Kubernetes appears only inside the JD; for the absent-metric question no revenue or user figures exist in the context, and the Missing-detail rule is present | Passed |
| Number fact check | `AnswerFactCheckTests` | Passed |

#### Real Gemini evaluation — **Not Run**

`tools/MeetingAssistant.ProfileEval` runs the five fictional scenarios against the live API and applies automatic checks:
- facts used;
- no claimed Kubernetes experience;
- contribution limited to the batching module;
- a "Missing detail" note for the revenue/users question;
- no unsupported numbers;
- the planted "5 years" vs. dates conflict.

It was not run because no API key is available in this environment. Only `--dry-run` was executed: it printed the exact prompts, with no network calls. **Whether Gemini actually follows the no-fabrication, Missing-detail and Conflict instructions is unverified.**

## 3. Windows manual checklist (all **Not Run**)

Record **Passed**, **Failed** or **Not Run** for each item, with notes.

| # | Step | Expected | Result |
|---|---|---|---|
| 1 | Start the app with no key saved. Choose a device and click **Test Audio**. Play speech on that device. | The meter moves. "speech" shows while someone talks. The segment count increases. The Activity tab shows no network use. Gemini actions say a key is required. | Not Run |
| 2 | Settings → paste the key → **Save / Replace key**. | Status shows "Key saved … (ending xxxx)". `cmdkey /list` shows `MeetingAssistant/GeminiApiKey`. `settings.json` does not contain the key. | Not Run |
| 3 | **Test Connection**, then **Test model access**. | API key: Passed. Each model shows Passed, or a specific reason for failure (limit 0, not found, restricted …). | Not Run |
| 4 | Join a Zoom meeting using headphones. Select Zoom's Speaker device. **Start Listening**. | Status: Listening. The capture line names the device. | Not Run |
| 5 | Have another participant speak. | Transcript lines appear after pauses. No echo from your own microphone. | Not Run |
| 6 | English, then Hindi, then Hinglish speech. | The text is faithful in the original language. Try both language-hint settings. | Not Run |
| 7 | Manual mode: use a detected question → **Generate Answer**. | The answer streams. Code blocks are readable. Copy and Regenerate work. | Not Run |
| 8 | Automatic mode: ask "Explain closures" (no question mark), then say "hello everyone". | One answer for the request. No answer for the greeting. | Not Run |
| 9 | Ask a follow-up: "And how is that different in Python?" | The answer uses the previous question as context. | Not Run |
| 10 | **Stop** while a transcription or answer is running. Keep the audio playing. | Capture ends. No new transcript lines appear. A notice about possible billing of already-sent requests appears. Optionally, verify with a network monitor (e.g. Fiddler or Resource Monitor) that requests stop. | Not Run |
| 11 | Unplug or disconnect the headphones (or Bluetooth) while listening, then reconnect. | A "Trying to recover…" message appears, then "Audio capture resumed". If the device stays gone: an Error status with an explanation. | Not Run |
| 12 | Save an invalid key. Exhaust a quota, or use a model without free quota. Disconnect Wi-Fi during a request. | Each case shows a clear, specific message. There are no endless retries. A timeout offers **Retry** instead of resending automatically. | Not Run |
| 13 | Screen-share test with a second device: (a) share one application window; (b) share the entire screen; with the answer window on each monitor, Always on top on and off. | Record exactly what the second device sees. Expected: not visible in (a), visible in (b). **Not verified by me.** | Not Run |
| 13a | Open the **Private popup** (Ctrl+Shift+P). Type a question and press Enter. Share the **entire screen** to a second device, with the popup on each monitor. Take a screenshot with Snipping Tool. | The badge says "Hidden from screen share". The answer streams in the popup. The second device and the screenshot show what is behind the popup, not the popup itself. **Not verified by me.** | Not Run |
| 14 | **Live mode** (Settings → Transcription mode → Live). | Italic partial text, then final lines. If access is missing, it stops with an explanation suggesting Utterance mode. | Not Run |
| 15 | Settings → **Delete all local data**. | The key is gone from Credential Manager. `settings.json` is removed. The app is back to defaults. | Not Run |
| 16 | Keyboard only: Tab through the controls. Try F5, Shift+F5, Ctrl+Enter and Ctrl+Shift+A. Turn on Narrator. | All controls can be reached, and each has a spoken name. | Not Run |
| 17 | Profile tab: upload a text PDF, a DOCX and a TXT resume; a scanned PDF; a password-protected PDF; a `.docm`. | Text is shown for preview. The scanned, protected and macro files show specific errors and the text box stays unchanged. | Not Run |
| 18 | Edit the resume text without applying, then ask a question. | The banner says UNAPPLIED CHANGES, and the answer status shows the previous context version. | Not Run |
| 19 | Apply while an answer is streaming. | The answer is cancelled with a "profile context changed" message. Regenerate uses the new version. | Not Run |
| 20 | Turn on Remember, restart the app, turn it off, then use Delete Saved Profile. | The profile restores after restart. `profile.dat` is not readable text. Turning Remember off or using Delete removes the file. | Not Run |
| 21 | Run `tools\MeetingAssistant.ProfileEval` with your key. | Review each answer: real facts used, no invented metrics or Kubernetes experience, Missing detail and Conflict notes where expected. | Not Run |
