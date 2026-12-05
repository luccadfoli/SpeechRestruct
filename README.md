# SpeechRestruct

## macOS preview port

The native Mac app and GitHub build workflow are in [macos](macos/README.md). Windows and Mac live in this repository with shared editing instructions and separate native applications. Push the files to run macOS compile checks, then use **Actions → Build macOS → Run workflow** with an existing release tag to build full Apple silicon and Intel DMGs. The website enables Mac buttons when those assets exist. The port was prepared on Windows and still needs compilation and real-Mac validation; it is not a verified production release.

## Install

Download `SpeechRestruct-Setup.exe` from GitHub Releases and run it on Windows 11 or Windows 10 22H2 (x64). The installer includes Whisper Small English for speech recognition, llama.cpp for local editing, and the recommended **Qwen2.5 1.5B Instruct** model. It installs the signed Microsoft C++ runtime if Windows needs it. The recommended path works offline after installation without an Ollama download or a separate model setup step.

The wizard asks which local model you want and where to place the shortcut: Desktop, Start menu, or another folder. Open that shortcut to launch the app. If the app is already running, the shortcut brings up settings.

## Use your own model

Open **Local AI** in SpeechRestruct, choose an option below, then click **Test model** and **Save**. The test uses a fixed sample sentence. You can switch back to **Recommended — Qwen2.5 1.5B Instruct** at any time. The installer keeps the recommended model available whichever option you choose.

| Option | What to enter |
| --- | --- |
| **My GGUF model file** | Browse to a chat or instruction-tuned `.gguf` file on this PC. SpeechRestruct reads it where it is and does not copy it. Select it again if you move the file. |
| **My installed Ollama model** | Start Ollama. If needed, run `ollama pull llama3.2:1b`, then run `ollama list`. Enter the exact model tag and Ollama's local address, normally `http://127.0.0.1:11434`. Use a downloaded model. |
| **My OpenAI-compatible local server** | Load a model and start a server in LM Studio or llama.cpp on this PC. Enter its base address, such as `http://127.0.0.1:1234/v1`, and the exact model ID returned by `curl.exe http://127.0.0.1:1234/v1/models`. The endpoint must support chat completions and allow local requests without an API key. |

Prefer a small instruction-tuned model. Large models can take more RAM and time to load. Use locally hosted weights for the server options. SpeechRestruct connects to loopback addresses only.

## Dictate

By default the indicator sits centered above the taskbar. Click to open the resizable settings window, or drag it elsewhere. It hides automatically when a foreground app fills its monitor and returns when you leave full screen. The dictation shortcut remains active. **Remember indicator position** controls whether it stays there after a restart. **Reset position** puts it back above the taskbar. Closing settings leaves dictation available in the background. **Quit** closes the indicator, stops dictation and local workers started by the app, and keeps saved history. A separately running Ollama instance is independent.

- Hold **Ctrl + Win** and speak. Release to finish.
- Quickly tap that combination twice to start hands-free dictation. Press the combination again to finish.
- Press **Esc** during dictation to cancel.
- Press **Alt+Shift+Z** in a text field to paste your last transcript again.
- **Restruct-Sure (recommended)** is selected by default and organizes clear lists. Choose **Clean up** for lighter editing. Explicit cues such as “first, next, lastly” or “number one, number two” become bullets in either mode. A clear aside such as “by the way” stays outside the list.
- To replace your last thought while dictating, say **“scratch that”** or **“oh wait, never mind”**, then say the replacement. SpeechRestruct keeps earlier thoughts and list items.

SpeechRestruct uses Whisper for speech-to-text and your chosen local model for editing. The app pastes only the edited result into the field that had focus when dictation started. It keeps the raw audio and raw transcript in memory. If the local model cannot edit the transcript after a retry, SpeechRestruct uses built-in cleanup for filler words, punctuation, spoken lists, and clock times. If focus changes or Windows blocks insertion, open the edited entry in **History** and click **Copy text**. Password fields are excluded.

The sidebar shows the **100 most recent edited results**, with a short description and the opening words. Click an entry to read it, or choose **Back to main** to return to settings. Windows protects the history file for the current user. **Clear history** removes all saved entries.

Open **Dictionary** to add a name or term. If SpeechRestruct repeatedly hears it wrong, fill in **Often heard as** to create a whole-word or phrase correction. The dictionary stays on this computer and is protected by Windows for the current user.

Open **Microphone** to choose an input or use the Windows default. Select **Test microphone** for a short live level check. The check discards the audio without transcribing it. If a chosen input is unplugged, reconnect it or select another one.

SpeechRestruct records the complete utterance without transcribing or restructuring partial chunks. When you release Ctrl + Win, it transcribes the full recording locally, applies your dictionary, then sends the complete transcript to the selected local model in one restructuring pass when it fits the model context. Very long transcripts are split into context-sized pieces. Only the finished edited text is inserted into the field that was focused when dictation began; raw speech stays in memory and is not saved. Each recording has a five-minute limit.

The RAM bar overlays SpeechRestruct and its own model workers on top of total system RAM usage. The overlay is green below 25%, orange from 25% through 50%, and red above 50% of total RAM. When a custom model is estimated to need more than 75% of total RAM, the app suggests the recommended model. Estimates use available model size information, so some local servers cannot provide one.

**Start at Windows sign-in** is enabled on first launch. Turn it off in settings to remove the sign-in entry. The bundled editor starts loading while you record and stays available while the full recording is transcribed and edited. The speech engine loads for transcription after recording ends. Both release their model memory when processing finishes. Uninstall SpeechRestruct from Windows Settings. It retains the local dictionary and history so an upgrade or reinstall can recover them.

## AI chats and separate histories

Choose **Chat with AI** to type or speak to the currently selected local model.
**Talk** records a message; **Stop & send** transcribes and sends it. This is a
conversation, so the model answers rather than restructuring your message. Chat
answers stay in the app and are never pasted into another application.

The app keeps two separate histories:

- **Dictations:** the latest **100 edited results**. Open an entry to copy it or
  delete that individual result. Clear history affects dictations only.
- **AI chats:** up to **100 conversations**, with individual **Pin**, **Rename**
  and **Delete** controls. Pinned chats sort first and are protected from automatic
  removal. At the limit, a new chat removes the least recently updated unpinned
  conversation. If all 100 are pinned, unpin or delete one first.

Chat history is encrypted separately from dictation history, using Windows user
protection or AES-GCM with a Keychain key on Mac. Old dictations are never used as
chat context. Conversations persist across app restarts. Only recent complete
turns fit the selected model's context; older turns stay saved for reading, and
the app indicates when the model cannot see the full conversation. Individual
messages are limited to 3,000 characters. Use Stop to cancel, and Retry after a
failed answer. Raw voice audio is not saved.

Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\Run-ChatTests.ps1`
for encrypted persistence, retention, pin protection, rename/delete, disk-failure
rollback, context trimming and local-provider protocol checks. Add `-Model` to
test a follow-up question with bundled Qwen. Mac changes require GitHub's macOS
build and on-device checks.

## Quick Ask AI

Hover over the speech bubble to reveal the round up-arrow. Move onto the arrow to open the menu, then choose **Ask AI (current model)**. You can also click the arrow or right-click the bubble to open the menu. Speak your question and click **Stop and ask** or press **Ctrl + Win**. The currently selected local model answers in a small window. Close it with **X** or **Esc**. The question and answer stay out of dictation history, and the app keeps the answer in the window until you close it.

## Build and release

Dictation uses the local model's edited response directly. The model chooses the layout and resolves spoken corrections. Its output is accepted without content validation. Failed model requests can still retry and use built-in cleanup.

Restruct-Sure uses short editing instructions and five demonstration messages for corrections, questions, and lists. The complete transcript, including correction cues, reaches the model after dictionary replacements. The bundled server and OpenAI-compatible providers receive chat messages; Ollama uses its chat endpoint for this mode. Clean up and Ask AI keep their separate instructions.

See [the iteration study](tests/ITERATION_REPORT.md) for measured results and known failures. Common generated-case checks improved, but complex correction handling remains unreliable; the study does not establish an improved full V3 semantic score. The study tests text editing, not microphone transcription.

Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Run-FormatterTests.ps1` for the independent development cases and validation checks. This requires the local runtime and bundled model. Test artifacts go under the ignored `.local` directory. Freeze source hashes, prompts and model weights before evaluating a new held-out benchmark. Pass only its raw transcript to the formatter and score the output separately.

Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\native\Build.ps1` on Windows. To build setup, place the release's `Whisper` and `LocalAI` folders beside `SpeechRestruct.exe`, put the official signed `VC_redist.x64.exe` in `Prerequisites`, and compile `native\SpeechRestruct.iss` with Inno Setup 6.7.3. Keep the bundled model and runtime notices.

Inno Setup writes `SpeechRestruct-Setup.exe` to the project root. Upload it as a [GitHub Release asset](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository). Keep the filename across releases so the website can add their installer downloads together. When publishing a new version, update the tag in the installer link in `docs/index.html`. The preview executable and installer are unsigned. Compatibility with custom models depends on their chat template, available RAM, and ability to follow editing instructions.
