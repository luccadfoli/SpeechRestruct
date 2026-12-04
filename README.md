# SpeechRestruct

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

The sidebar shows the **50 most recent edited results**, with a short description and the opening words. Click an entry to read it, or choose **Back to main** to return to settings. Windows protects the history file for the current user. **Clear history** removes all saved entries.

Open **Dictionary** to add a name or term. If SpeechRestruct repeatedly hears it wrong, fill in **Often heard as** to create a whole-word or phrase correction. The dictionary stays on this computer and is protected by Windows for the current user.

Open **Microphone** to choose an input or use the Windows default. Select **Test microphone** for a short live level check. The check discards the audio without transcribing it. If a chosen input is unplugged, reconnect it or select another one.

After roughly ten seconds, SpeechRestruct starts transcribing in the background with a three-second overlap between audio chunks. It can send complete edited sentences to the active field while you continue speaking. Hands-free dictation works best for live insertion across apps. Fields that require a paste shortcut receive the text after you release Ctrl + Win. Explicit lists and the unfinished end of a sentence wait for more context.

If the same words could match more than one overlap, SpeechRestruct reprocesses the recording. If the new transcript would change text already sent, or the active field changes, open History for the complete edited version. Each recording has a five-minute limit. Raw speech text stays in memory and only edited text is sent or saved.

The RAM bar overlays SpeechRestruct and its own model workers on top of total system RAM usage. The overlay is green below 25%, orange from 25% through 50%, and red above 50% of total RAM. When a custom model is estimated to need more than 75% of total RAM, the app suggests the recommended model. Estimates use available model size information, so some local servers cannot provide one.

**Start at Windows sign-in** is enabled on first launch. Turn it off in settings to remove the sign-in entry. The bundled editor starts loading while you record and stays available through processing. The speech engine loads when there is audio to transcribe. Both release their model memory when processing finishes. Uninstall SpeechRestruct from Windows Settings. It retains the local dictionary and history so an upgrade or reinstall can recover them.

## Ask AI

Hover over the speech bubble to reveal the round up-arrow. Move onto the arrow to open the menu, then choose **Ask AI (current model)**. You can also click the arrow or right-click the bubble to open the menu. Speak your question and click **Stop and ask** or press **Ctrl + Win**. The currently selected local model answers in a small window. Close it with **X** or **Esc**. The question and answer stay out of dictation history, and the app keeps the answer in the window until you close it.

## Build and release

Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\native\Build.ps1` on Windows. To build setup, place the release's `Whisper` and `LocalAI` folders beside `SpeechRestruct.exe`, put the official signed `VC_redist.x64.exe` in `Prerequisites`, and compile `native\SpeechRestruct.iss` with Inno Setup 6.7.3. Keep the bundled model and runtime notices.

Inno Setup writes `SpeechRestruct-Setup.exe` to the project root. Upload it as a [GitHub Release asset](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository). Keep the filename across releases so the website can add their installer downloads together. When publishing a new version, update the tag in the installer link in `docs/index.html`. The preview executable and installer are unsigned. Compatibility with custom models depends on their chat template, available RAM, and ability to follow editing instructions.
