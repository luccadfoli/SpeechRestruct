import AppKit
import SwiftUI
import AVFoundation
import ApplicationServices
import ServiceManagement
import Darwin

@MainActor final class AppModel: ObservableObject {
    @Published var recording = false
    @Published var busy = false
    @Published var status = "Ready"
    @Published var level: Float = 0
    @Published var mode = UserDefaults.standard.object(forKey: "mode") as? Int ?? 2 { didSet { UserDefaults.standard.set(mode, forKey: "mode") } }
    @Published var options = LocalOptions() { didSet { if let data = try? JSONEncoder().encode(options) { UserDefaults.standard.set(data, forKey: "localAI") } } }
    @Published var configured = UserDefaults.standard.bool(forKey: "configured")
    @Published var rememberPosition = UserDefaults.standard.bool(forKey: "rememberPosition") { didSet { UserDefaults.standard.set(rememberPosition, forKey: "rememberPosition") } }
    @Published var history: [HistoryEntry] = []
    @Published var selected: UUID?
    @Published var answer: String?
    @Published var ram = ""
    @Published var ramShare = 0.0
    private var retryTranscript: String?
    private var retryOptions: LocalOptions?
    private var retryMode = 2
    private var retryAsk = false
    private var retryTarget: TextDestination?
    @Published var canRetry = false
    let engine = LocalEngine()
    let mic = MicrophoneCapture()
    lazy var chats = ChatModel(app: self)
    private var chatWindow: NSWindow?
    func openChat() {
        if chatWindow == nil {
            let window = NSWindow(contentViewController: NSHostingController(rootView: ChatView(model: chats)))
            window.title = "Chat with AI"; window.setContentSize(NSSize(width: 920, height: 640))
            window.delegate = chats
            window.styleMask = [.titled, .closable, .miniaturizable, .resizable]; window.isReleasedWhenClosed = false
            window.center(); chatWindow = window
        }
        chatWindow?.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true)
    }
    func openWebsite() {
        guard let url = URL(string: "https://luccadfoli.github.io/SpeechRestruct/") else { return }
        NSWorkspace.shared.open(url)
    }
    func deleteDictation(_ id: UUID) {
        let backup = history
        do { history.removeAll { $0.id == id }; try HistoryStore.save(history); if selected == id { selected = nil } }
        catch { history = backup; status = "Could not delete dictation: " + error.localizedDescription }
    }
    private var destination: TextDestination?
    private var asking = false
    private var warmup: Task<Void, Never>?
    private var operation: Task<Void, Never>?
    private var monitors: [Any] = []
    private var chord = false
    private var handsFree = false
    private var lastPress = Date.distantPast
    var showSettings: (() -> Void)?
    var resetIndicator: (() -> Void)?

    init() {
        if let data = UserDefaults.standard.data(forKey: "localAI"), let loaded = try? JSONDecoder().decode(LocalOptions.self, from: data) { options = loaded }
        do { history = try HistoryStore.load() } catch { status = error.localizedDescription }
        mic.level = { [weak self] value in self?.level = value }
        mic.reachedLimit = { [weak self] in self?.stop() }
        refreshRAM()
    }
    func enablePermissions() {
        AVCaptureDevice.requestAccess(for: .audio) { _ in }
        _ = AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
        installShortcut()
    }
    func installShortcut() {
        if !monitors.isEmpty { return }
        let handler: (NSEvent) -> Void = { [weak self] event in Task { @MainActor in self?.shortcut(event) } }
        if let global = NSEvent.addGlobalMonitorForEvents(matching: [.flagsChanged, .keyDown], handler: handler) { monitors.append(global) }
        if let local = NSEvent.addLocalMonitorForEvents(matching: [.flagsChanged, .keyDown], handler: { event in handler(event); return event }) { monitors.append(local) }
    }
    private func shortcut(_ event: NSEvent) {
        if event.type == .keyDown { if event.keyCode == 53 { cancel() }; return }
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        let pressed = flags.contains([.control, .option]) && !flags.contains(.command)
        if pressed && !chord {
            chord = true
            if busy { return }
            if recording && handsFree { stop(); return }
            if Date().timeIntervalSince(lastPress) < 0.4 { handsFree = true; if !recording { begin() } }
            else { handsFree = false; begin() }
            lastPress = Date()
        } else if !pressed && chord { chord = false; if recording && !handsFree { stop() } }
    }
    func begin(ask: Bool = false) {
        guard !chats.active else { status = "Finish your AI chat first."; return }
        guard configured else { showSettings?(); status = "Choose your local model to finish setup."; return }
        guard !recording && !busy else { return }
        guard AVCaptureDevice.authorizationStatus(for: .audio) == .authorized else { status = "Enable microphone access in Privacy & Security."; showSettings?(); return }
        guard AXIsProcessTrusted() else { status = "Enable Accessibility for the shortcut and typing into other apps."; showSettings?(); return }
        destination = ask ? nil : TextDestination.capture(); asking = ask
        do {
            try mic.start(); recording = true; level = 0; status = "Listening…"
            let settings = options
            warmup = Task { [engine] in try? await engine.warm(settings) }
        } catch { status = error.localizedDescription }
    }
    func stop() {
        guard recording else { return }
        recording = false; handsFree = false; level = 0
        guard let audio = mic.stop() else { status = "No speech detected."; warmup?.cancel(); Task { await engine.stop() }; return }
        busy = true; status = "Transcribing locally…"
        let settings = options, selectedMode = mode, target = destination, ask = asking
        operation = Task { [weak self] in
            guard let self = self else { return }
            defer { self.busy = false; self.operation = nil; self.refreshRAM() }
            do {
                var raw: String
                do { raw = try await self.engine.transcribe(audio) }
                catch { try Task.checkCancellation(); raw = try await self.engine.transcribe(audio) }
                try Task.checkCancellation()
                guard !raw.isEmpty else { throw AppFailure(message: "No speech was recognized.") }
                self.retryTranscript = raw; self.retryOptions = settings; self.retryMode = selectedMode
                self.retryAsk = ask; self.retryTarget = target; self.canRetry = true
                self.status = ask ? "Asking the local model…" : "Restructuring…"
                var result: String
                do { result = try await self.engine.edit(raw, options: settings, mode: selectedMode, asking: ask) }
                catch { try Task.checkCancellation(); result = try await self.engine.edit(raw, options: settings, mode: selectedMode, asking: ask) }
                try Task.checkCancellation()
                await self.engine.stop()
                self.retryTranscript = nil; self.retryOptions = nil; self.canRetry = false
                if ask { self.answer = result; self.showSettings?(); self.status = "Answer ready" }
                else {
                    self.history.insert(HistoryEntry(text: result), at: 0); self.history = Array(self.history.prefix(100))
                    let pasted = target?.paste(result) ?? false
                    self.status = pasted ? "Sent to your text field" : "Saved in History. Focus changed or this field cannot receive dictation."
                    do { try HistoryStore.save(self.history) } catch { self.status += " History could not be saved: \(error.localizedDescription)" }
                }
            } catch is CancellationError { await self.engine.stop(); self.status = "Cancelled" }
            catch { await self.engine.stop(); self.status = error.localizedDescription }
        }
    }
    func cancel() {
        if recording { _ = mic.stop(); recording = false }
        handsFree = false; warmup?.cancel(); operation?.cancel(); level = 0
        WorkerRegistry.shared.stopAll()
        Task { await engine.stop() }; status = "Cancelled"
        retryTranscript = nil; retryOptions = nil; canRetry = false
    }
    func retryFormatting() {
        guard !busy, !recording, let raw = retryTranscript, let settings = retryOptions else { return }
        busy = true; status = "Retrying local AI…"
        operation = Task {
            defer { self.busy = false; self.operation = nil }
            do {
                let result = try await engine.edit(raw, options: settings, mode: retryMode, asking: retryAsk)
                try Task.checkCancellation(); await engine.stop()
                if retryAsk { answer = result }
                else {
                    history.insert(HistoryEntry(text: result), at: 0); history = Array(history.prefix(100))
                    status = retryTarget?.paste(result) == true ? "Sent to your text field" : "Edited text is in History."
                    try HistoryStore.save(history)
                }
                retryTranscript = nil; retryOptions = nil; canRetry = false
            } catch { await engine.stop(); status = error.localizedDescription }
        }
    }
    func testModel() {
        guard !busy, !recording else { return }
        busy = true; status = "Testing local model…"
        let settings = options
        operation = Task {
            defer { self.busy = false; self.operation = nil }
            do {
                _ = try await engine.edit("Um, the local model is ready.", options: settings, mode: 1, asking: false)
                await engine.stop(); status = "Local model connected."
            } catch { await engine.stop(); status = error.localizedDescription }
        }
    }
    func finishSetup() { configured = true; UserDefaults.standard.set(true, forKey: "configured"); status = "Enable permissions, then focus a text field and hold Control + Option." }
    func chooseModel() {
        let panel = NSOpenPanel(); panel.allowedFileTypes = ["gguf"]; panel.canChooseDirectories = false
        if panel.runModal() == .OK, let url = panel.url { options.modelPath = url.path; options.provider = "gguf" }
    }
    func setLogin(_ enabled: Bool) {
        do { if enabled { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } }
        catch { status = "Could not update login setting: \(error.localizedDescription)" }
    }
    func refreshRAM() {
        let total = ProcessInfo.processInfo.physicalMemory
        // The app's resident memory. Bundled workers are reported separately by Activity Monitor.
        var usage = rusage(); getrusage(RUSAGE_SELF, &usage)
        ram = String(format: "System RAM: %.1f GB · app peak: %.0f MB", Double(total)/1_073_741_824, Double(usage.ru_maxrss)/1_048_576)
        ramShare = min(1, Double(usage.ru_maxrss)/Double(total))
    }
    func quit() {
        chats.stop()
        cancel()
        Task { await engine.stop(); await chats.engine.stop(); NSApplication.shared.terminate(nil) }
    }
}
