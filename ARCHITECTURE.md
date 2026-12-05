# SpeechRestruct preview architecture

The release is a 64-bit Windows Forms application built against .NET Framework 4.8. `native/Build.ps1` compiles the executable. Place the release's `Whisper` and `LocalAI` folders next to the rebuilt executable for runtime tests.

## Capture, formatting, and paste

1. The global shortcut captures the focused field. Windows microphone audio stays in memory until recording stops; partial transcription and insertion are disabled.
2. Whisper Small English receives the complete recording through a local process pipe after capture stops.
3. After recording stops, the selected formatter receives the complete transcript over loopback, with dictionary replacements applied. Restruct-Sure uses editing instructions and five demonstration messages from `native/DictationInstructions.cs`. Qwen chooses the edited text and layout; content is not rejected by word-order checks. The default starts the bundled llama.cpp runtime with Qwen2.5 1.5B Instruct. A user GGUF uses the same runtime without copying the file. External Ollama and OpenAI-compatible servers use their own local chat endpoints. Raw text is excluded from paste and history. Text above the formatter's 6,000-character window is split; the runtime context is 4,096 tokens.
4. Paste checks the destination and excludes password fields. If focus changes or insertion fails, the edited result is available in history.

## Local state

- Settings and the optional remembered indicator coordinates live under the current user's Windows registry profile.
- The history file in local app data contains up to fifty edited events, newest first. Windows DPAPI protects the data for the current user. Saves replace the previous file atomically.
- The packaged speech and editing models run on CPU and load on demand. The app stops the local worker it launched when editing completes. External model servers are managed by their owners.

## Preview checks

The compiled app accepts `--smoke-test`, `--history-test`, `--fidelity-test`, `--pipeline-test`, and `--insert-test`. These exercise the UI, bounded encrypted history, formatter, generated-speech pipeline, and controlled clipboard insertion. The insertion check opens a temporary test editor and restores the clipboard.

The preview is unsigned. The checks do not replace a live microphone test on each target PC and do not establish compatibility with every Windows application.

## macOS port

`macos/Sources` contains a native SwiftUI/AppKit application with AVAudioEngine capture, Accessibility destination checks and paste, a floating panel, a menu-bar item, local worker management, custom local-model connections and Keychain-backed encrypted history. `scripts/export-prompts.py` exports the Windows prompt source into `shared/dictation.json`; CI checks parity before building the Mac app. `.github/workflows/macos.yml` compiles Apple silicon and Intel applications on a macOS runner and can attach complete DMGs to a specified release. Refer to `macos/README.md` for current verification limits and parity gaps.
