# SpeechRestruct for macOS — initial preview port

This folder is a native Swift/AppKit/SwiftUI app targeting macOS 13.3 and later. Windows and Mac stay in the same repository and produce different applications. The Windows executable is not converted into a Mac executable. The Mac build uses the same restructuring instructions and five examples exported from the Windows prompt source into `shared/dictation.json`.

**Verification status:** prepared on Windows. Shared-prompt parity, website download logic, metadata and shell syntax can be checked here. Swift compilation, microphone capture, global shortcuts, Accessibility insertion, Dock/full-screen behavior and signing must be validated on macOS. No ready-to-install Mac disk image has been produced on this Windows computer. The GitHub workflow performs the Mac builds after you push these files.

## Install the full preview

1. Download `SpeechRestruct-macOS-arm64.dmg` for an Apple silicon M-series Mac, or `SpeechRestruct-macOS-x64.dmg` for an Intel Mac.
2. Open the disk image and drag SpeechRestruct into Applications. Open the app from Applications, not from inside the disk image.
3. Choose **Qwen2.5 1.5B Instruct (recommended)** or your own local model. Full DMGs bundle the speech engine, editing runtime and recommended models; Homebrew, Python and Ollama are not required for the recommended option.
4. Use **Enable microphone & Accessibility**, then enable SpeechRestruct in System Settings → Privacy & Security → Microphone and Accessibility. These are user-controlled system permissions; the application cannot grant them to itself.
5. Focus a normal text field and hold **Control + Option**, then release to finish. Double-tap for hands-free capture. Escape cancels. Capture continues while the local editor loads; transcription and restructuring run after recording stops. Raw speech is not inserted or saved.
6. Click the floating control or menu-bar waveform to open settings. Closing settings keeps the app running. Quit stops its owned workers. External model-server processes are independent.

Early previews use ad-hoc signing, not an Apple Developer ID or notarization. macOS may block an unnotarized download. Do not disable Gatekeeper or system protections. For normal public distribution, sign and notarize with your Apple Developer credentials; Apple's explanation is available at [Safely open apps on your Mac](https://support.apple.com/en-us/102445).

## Use your own AI

Open **Local AI**. You can switch back to the included recommended model at any time.

- **GGUF file:** select an instruction-tuned GGUF. It remains in its original folder and is loaded by the bundled runtime; no duplicate model is made. Keep it in that location, or choose it again after moving it. Models must fit available memory and the configured context.
- **Ollama:** install/start Ollama yourself, download a suitable instruction model there, enter its exact installed model ID and `http://127.0.0.1:11434`.
- **LM Studio / OpenAI-compatible server:** load your model in the server app, start its local HTTP server and enter its exact model ID plus its base URL, typically `http://127.0.0.1:1234/v1`.
- Click **Test model** before dictating. Only loopback HTTP endpoints are accepted; redirects and remote endpoints are rejected. Custom servers may differ in their chat templates, model quality and context limits.

If editing fails after retry, the app retains the transcript only in memory and offers **Retry local AI**. Cancelling or quitting clears that pending transcript. The latest 100 edited results are encrypted with an AES-GCM key stored in the user's Keychain. Secure text fields are excluded from insertion. If focus changes, the result stays in History for copying.

## Build locally on a Mac

Install Xcode command-line tools and CMake. From the repository root:

```sh
python3 scripts/export-prompts.py --check
bash macos/build.sh arm64
```

That is a **compile-only check**; it does not package runtimes or models. For a complete app and disk image:

```sh
BUNDLE_RUNTIME=1 bash macos/build.sh arm64
# Or, for Intel:
BUNDLE_RUNTIME=1 bash macos/build.sh x86_64
```

Outputs are under ignored `.local/macos/<architecture>`. The full build compiles pinned whisper.cpp and llama.cpp tags into static CPU executables, downloads models from their public upstream repositories, records model SHA-256 checksums, includes notices, and checks runtime architecture/linkage. CPU builds are intentional for this first portable preview; Apple Silicon GPU acceleration is not enabled yet. The official Qwen GGUF may have different conversion metadata from the Windows Ollama-distributed GGUF and needs its own quality evaluation.

## Build and release through GitHub

1. Commit/push the new `macos`, `shared`, `scripts`, `.github/workflows/macos.yml`, website changes, and updated docs. Keep models, build directories and app bundles out of Git; `.local` is already ignored.
2. Open **Actions → Build macOS**. The initial push runs compile checks for both architectures. Fix any reported compiler or build errors before proceeding; this workflow has not yet run from the Windows development session.
3. Create a GitHub prerelease, for example **v0.10.0-macos-preview**. A draft release is useful while testing.
4. In **Actions → Build macOS → Run workflow**, enter that existing release tag. The full build creates the two DMGs and attaches each with a checksum. Model downloads and compiling both runtimes can take considerably longer than the compile-only check.
5. Download the correct DMG on real Macs and validate the checklist below. If using a draft, publish it after validation.
6. With GitHub Pages using `main /docs`, the pushed website discovers public uploaded DMGs and enables their Mac download buttons. Before assets exist, buttons remain inactive. Its counter aggregates Windows and both Mac installer downloads across releases; source archives and checksum files do not count. API caching/rate limits may delay refreshed counts.

The release workflow uploads assets but does not silently replace an existing asset. Rerun failed jobs after a partial architecture failure. Updating Apple signing/notarization requires your developer certificate and notarization credentials; they are not present in the repository.

## Real-Mac acceptance checklist

- Both architecture builds compile and open from Applications on macOS 13.3+.
- First launch offers default/custom model choice; default dictation works offline.
- Permissions can be denied/regranted; the app shows an actionable status instead of silently failing.
- Shortcut works while another app is focused, in either modifier-key order; hands-free and Escape behave correctly.
- No early raw transcript appears; final text inserts into TextEdit and a browser field; focus changes and password fields prevent insertion.
- Silence, unplugged microphone, long recordings and an unavailable custom model fail recoverably. The current capture limit is five minutes.
- Lists, corrections, names and conditions preserve intent with the bundled Mac conversion.
- Dictation history stops at 100, supports individual deletion, persists encrypted, and reopens after restart.
- Chat with AI opens a separate encrypted history of up to 100 conversations. Check typed/voice turns, follow-up context, pinning, renaming, individual deletion and pinned-chat protection at capacity.
- Floating control opens settings, drags, remembers/resets position, and hides in full-screen apps.
- Start-at-login works with macOS Login Items; closing settings keeps dictation available; Quit leaves no owned worker running.
- Activity Monitor confirms model memory is reclaimed after processing.

This is an initial port, not established feature parity. The Windows personal dictionary and microphone-device picker are not yet ported; the Mac uses the system-default microphone. Its RAM display currently labels app peak memory and system capacity, not combined live worker memory. As on Windows, transcripts above 6,000 characters are split into model-sized pieces with limited prior context; corrections spanning pieces are not guaranteed. These gaps must be addressed before calling this a full production Mac release.
