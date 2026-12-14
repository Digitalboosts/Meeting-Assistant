# Meeting Assistant — Desktop app (Avalonia)

Cross-platform (Windows + macOS) thin client. It signs in to your hosted backend,
captures the audio your meeting plays, streams it to the server for transcription and
answers, and shows a **popup with only the question and the answer**. All configuration
(languages, models, resume/JD) lives in the web dashboard — nothing is configured here.

The Gemini key is **never** in this app; it lives on the server.

## Build & run

Requires the .NET 10 SDK.

```bash
# point the app at your backend (defaults to http://localhost:3000)
export MEETING_ASSISTANT_BACKEND="https://your-domain.com"

dotnet run --project src/MeetingAssistant.Desktop
```

To publish a self-contained app:

```bash
# Windows
dotnet publish src/MeetingAssistant.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
# macOS (Apple Silicon)
dotnet publish src/MeetingAssistant.Desktop -c Release -r osx-arm64 --self-contained true
```

## What works where

| Feature | Windows | macOS |
|---|---|---|
| Sign in, pull config, Q&A popup, "Ask anything" typed questions | ✅ | ✅ |
| Live listening (system audio) | ✅ WASAPI loopback | ✅ CoreAudio AudioQueue (via BlackHole) |
| Hidden from screen share | ✅ `SetWindowDisplayAffinity` | ✅ `NSWindow.sharingType = None` (best-effort — confirm on a real share) |

### macOS: route system audio to the capture

macOS has no output loopback, so the app records an audio **input** device (`MacAudioCapture`,
CoreAudio AudioQueue). Point that input at your system output with a virtual device:

1. Install [BlackHole 2ch](https://existential.audio/blackhole/).
2. **Audio MIDI Setup** → create a **Multi-Output Device** = your speakers/headphones **+ BlackHole**
   (so you still hear the meeting). Set it as the system output, and set the meeting app's speaker to it.
3. **System Settings → Sound → Input → BlackHole 2ch** (or leave it as the default input).
4. Grant **Microphone** permission when prompted (capturing any input device needs it).

Headless self-tests (no GUI needed):

```bash
# audio capture + mic permission
dotnet run --project src/MeetingAssistant.Desktop -f net10.0 -- --selftest-audio
# -> "OK: capture interop works and samples are flowing."

# screen-share-hide mechanism (creates a real NSWindow, checks sharingType -> None)
dotnet run --project src/MeetingAssistant.Desktop -f net10.0 -- --selftest-sharing
# -> "sharingType: 1 -> 0 ... OK: screen-share-hide mechanism works at runtime."
```

When packaging a `.app`, include `NSMicrophoneUsageDescription` in its `Info.plist` so macOS shows a
proper permission prompt.

## Note on the solution file

`MeetingAssistant.sln` still references `src/MeetingAssistant.App` (an old WPF project that
was never committed). Build this project directly with `dotnet run --project ...` as above,
or remove the stale `MeetingAssistant.App` entry from the `.sln`.
