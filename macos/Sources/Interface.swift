import AppKit
import SwiftUI
import ServiceManagement

struct MainView: View {
    @ObservedObject var model: AppModel
    @State private var deletingDictation: UUID?
    var body: some View {
        NavigationSplitView {
            VStack(alignment: .leading) {
                Text("Dictations").font(.title2).padding(.horizontal)
                Text("\(model.history.count) / 100 saved").foregroundColor(.secondary).padding(.horizontal)
                List(model.history, selection: $model.selected) { entry in
                    VStack(alignment: .leading, spacing: 4) {
                        Text(entry.title).lineLimit(1)
                        Text(entry.created, style: .date).font(.caption).foregroundColor(.secondary)
                    }.padding(.vertical, 4).tag(entry.id)
                }
                Button("Main menu") { model.selected = nil }.padding()
            }.padding(.top).frame(minWidth: 190)
        } detail: {
            if let id = model.selected, let entry = model.history.first(where: { $0.id == id }) {
                VStack(alignment: .leading, spacing: 20) {
                    Button("Back to main") { model.selected = nil }
                    Text(entry.created, style: .date).foregroundColor(.secondary)
                    ScrollView { Text(entry.text).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }
                    HStack {
                        Button("Copy") { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(entry.text, forType: .string) }
                        Button("Delete") { deletingDictation = entry.id }
                    }
                }.padding(28)
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 22) {
                        HStack { Text("SpeechRestruct").font(.largeTitle); Spacer(); Button("Quit") { model.quit() } }
                        VStack(alignment: .leading, spacing: 5) {
                            Text("Hold Control + Option to dictate").font(.title3)
                            Text("Double-tap for hands-free · Esc to cancel").foregroundColor(.secondary)
                        }
                        if !model.configured {
                            GroupBox("Choose your local AI") {
                                VStack(alignment: .leading, spacing: 12) {
                                    Text("Qwen2.5 1.5B Instruct (recommended) is included in the full Mac download. You can switch models here at any time.")
                                    localAI
                                    Button("Use selected model") { model.finishSetup() }.buttonStyle(.borderedProminent)
                                }.padding(8)
                            }
                        } else {
                            Picker("Dictation mode", selection: $model.mode) {
                                Text("Clean up").tag(1); Text("Restruct-Sure (recommended)").tag(2)
                            }.pickerStyle(.segmented)
                            DisclosureGroup("Local AI") { localAI.padding(.top, 12) }
                        }
                        HStack {
                            Button("Enable microphone & Accessibility") { model.enablePermissions() }
                            Button("Privacy settings") { NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!) }
                        }
                        Text("macOS needs microphone permission to hear you and Accessibility permission for the global shortcut and typing into other apps. Enable SpeechRestruct in System Settings, then reopen the app if macOS asks.").font(.callout).foregroundColor(.secondary)
                        Toggle("Start at login", isOn: Binding(get: { SMAppService.mainApp.status == .enabled }, set: { model.setLogin($0) }))
                        Toggle("Remember indicator position", isOn: $model.rememberPosition)
                        Button("Reset indicator position") { model.resetIndicator?() }
                        VStack(alignment: .leading, spacing: 8) {
                            Text(model.ram).font(.callout).foregroundColor(.secondary)
                            ProgressView(value: model.ramShare).tint(model.ramShare > 0.5 ? .red : model.ramShare >= 0.25 ? .orange : .green)
                            Text("Model workers load on demand and exit after processing. Activity Monitor shows total app and worker memory.").font(.caption).foregroundColor(.secondary)
                        }
                        if model.busy { ProgressView().progressViewStyle(.linear) }
                        Text(model.status).textSelection(.enabled).foregroundColor(model.busy ? .blue : .secondary)
                        if model.canRetry && !model.busy { Button("Retry local AI") { model.retryFormatting() } }
                        HStack {
                            Button("Chat with AI") { model.openChat() }.buttonStyle(.borderedProminent)
                            Button("Check for Updates") { model.openWebsite() }
                        }
                        Label("Your voice stays on this computer.", systemImage: "checkmark.shield").foregroundColor(.mint)
                        Text("Click the floating control to open this window. Use the shortcut from a text field to dictate.").font(.caption).foregroundColor(.secondary)
                    }.padding(28).frame(maxWidth: 740, alignment: .leading)
                }
            }
        }.frame(minWidth: 760, minHeight: 580).preferredColorScheme(.dark)
        .confirmationDialog("Delete this dictation?", isPresented: Binding(get: { deletingDictation != nil }, set: { if !$0 { deletingDictation = nil } }), titleVisibility: .visible) {
            Button("Delete", role: .destructive) { if let id = deletingDictation { model.deleteDictation(id) }; deletingDictation = nil }
        }
        .sheet(isPresented: Binding(get: { model.answer != nil }, set: { if !$0 { model.answer = nil } })) {
            VStack(alignment: .leading, spacing: 20) {
                HStack { Text("Ask AI").font(.title2); Spacer(); Button("Close") { model.answer = nil } }
                ScrollView { Text(model.answer ?? "").textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }
            }.padding(28).frame(width: 560, height: 420).preferredColorScheme(.dark)
        }
    }
    private var localAI: some View {
        VStack(alignment: .leading, spacing: 12) {
            Picker("Provider", selection: $model.options.provider) {
                Text("Qwen2.5 1.5B Instruct (recommended)").tag("recommended")
                Text("My GGUF file").tag("gguf")
                Text("Ollama").tag("ollama")
                Text("OpenAI-compatible local server").tag("openai")
            }
            if model.options.provider == "gguf" {
                Button("Choose GGUF…") { model.chooseModel() }
                Text(model.options.modelPath.isEmpty ? "Choose an instruction-tuned GGUF. The file stays in its original folder; do not move it afterwards." : model.options.modelPath).font(.caption).textSelection(.enabled)
            } else if model.options.provider == "ollama" || model.options.provider == "openai" {
                TextField("Local server URL", text: $model.options.endpoint)
                TextField("Exact installed model ID", text: $model.options.modelID)
                Text("Start your local server, load an instruction-tuned model, and enter its exact ID. Ollama usually uses http://127.0.0.1:11434; LM Studio usually uses http://127.0.0.1:1234/v1. SpeechRestruct never downloads or copies a custom model. Remote endpoints are rejected.").font(.caption).foregroundColor(.secondary)
            }
            Button("Test model") { model.testModel() }
        }.disabled(model.recording || model.busy)
    }
}

struct PillView: View {
    @ObservedObject var model: AppModel
    @State private var hover = false
    var body: some View {
        HStack(spacing: 9) {
            Button(action: { model.showSettings?() }) {
                HStack(spacing: 3) {
                    if model.busy { ProgressView().controlSize(.small) }
                    else { ForEach(0..<5) { index in
                        Capsule().fill(model.recording ? Color.mint : Color.white.opacity(0.75))
                            .frame(width: 3, height: model.recording ? 4 + CGFloat(model.level) * CGFloat([14,24,30,20,12][index]) : CGFloat([7,12,17,12,7][index]))
                    } }
                }.frame(width: 60, height: 32).contentShape(Capsule())
            }.buttonStyle(.plain)
            if hover {
                Menu {
                    Button(model.recording ? "Stop and finish" : "Dictate") { if model.recording { model.stop() } else { model.begin() } }
                    Button("Ask AI (\(model.options.provider == "recommended" ? "Qwen2.5 1.5B Instruct" : model.options.modelID))") { model.begin(ask: true) }
                    Button("Open SpeechRestruct") { model.showSettings?() }
                    Button("Quit") { model.quit() }
                } label: { Image(systemName: "chevron.up").frame(width: 26, height: 26) }.menuStyle(.borderlessButton).fixedSize()
            }
        }.padding(.horizontal, 8).frame(width: 124, height: 42)
            .background(.ultraThinMaterial, in: Capsule()).preferredColorScheme(.dark)
            .onHover { hover = $0 }.animation(.easeOut(duration: 0.12), value: model.level)
    }
}

final class IndicatorPanel: NSPanel {
    var moved: ((NSPoint) -> Void)?
    override var canBecomeKey: Bool { false }
    override func mouseDragged(with event: NSEvent) {
        performDrag(with: event); moved?(frame.origin)
    }
}

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let model = AppModel()
    private var window: NSWindow!
    private var indicator: IndicatorPanel!
    private var statusItem: NSStatusItem!
    private var timer: Timer?

    func applicationDidFinishLaunching(_ notification: Notification) {
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 900, height: 640), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = "SpeechRestruct"; window.center(); window.delegate = self
        window.contentView = NSHostingView(rootView: MainView(model: model))
        model.showSettings = { [weak self] in self?.showWindow() }
        indicator = IndicatorPanel(contentRect: NSRect(x: 0, y: 0, width: 124, height: 42), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        indicator.isOpaque = false; indicator.backgroundColor = .clear; indicator.hasShadow = false
        indicator.level = .floating; indicator.hidesOnDeactivate = false
        indicator.collectionBehavior = [.canJoinAllSpaces, .ignoresCycle]
        indicator.isMovableByWindowBackground = true
        indicator.contentView = NSHostingView(rootView: PillView(model: model))
        indicator.moved = { [weak self] point in
            guard self?.model.rememberPosition == true else { return }
            UserDefaults.standard.set(point.x, forKey: "pillX"); UserDefaults.standard.set(point.y, forKey: "pillY")
        }
        model.resetIndicator = { [weak self] in self?.placeIndicator(saved: false) }
        placeIndicator(saved: model.rememberPosition); indicator.orderFrontRegardless()
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        statusItem.button?.image = NSImage(systemSymbolName: "waveform", accessibilityDescription: "SpeechRestruct")
        let menu = NSMenu()
        menu.addItem(withTitle: "Open SpeechRestruct", action: #selector(openFromMenu), keyEquivalent: "")
        menu.addItem(withTitle: "Quit SpeechRestruct", action: #selector(quitFromMenu), keyEquivalent: "q")
        for item in menu.items { item.target = self }; statusItem.menu = menu
        model.installShortcut()
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.updateVisibility(); self?.model.refreshRAM() }
        }
        if !UserDefaults.standard.bool(forKey: "configured") || !ProcessInfo.processInfo.arguments.contains("--background") { showWindow() }
    }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { showWindow(); return true }
    func windowShouldClose(_ sender: NSWindow) -> Bool { sender.orderOut(nil); return false }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
    func applicationWillTerminate(_ notification: Notification) { model.cancel(); WorkerRegistry.shared.stopAll() }
    @objc private func openFromMenu() { showWindow() }
    @objc private func quitFromMenu() { model.quit() }
    private func showWindow() { window.makeKeyAndOrderFront(nil); NSApplication.shared.activate(ignoringOtherApps: true) }
    private func placeIndicator(saved: Bool) {
        let display = NSScreen.main ?? NSScreen.screens[0], area = display.visibleFrame
        var point = NSPoint(x: area.midX - 62, y: area.minY + 12)
        if saved, UserDefaults.standard.object(forKey: "pillX") != nil {
            let candidate = NSPoint(x: UserDefaults.standard.double(forKey: "pillX"), y: UserDefaults.standard.double(forKey: "pillY"))
            if NSScreen.screens.contains(where: { $0.visibleFrame.contains(candidate) }) { point = candidate }
        }
        indicator.setFrameOrigin(point)
    }
    private func updateVisibility() {
        guard let front = NSWorkspace.shared.frontmostApplication else { return }
        // Full-screen windows occupy the entire display, including the normally reserved menu/Dock area.
        let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        let full = windows.contains { info in
            guard info[kCGWindowOwnerPID as String] as? pid_t == front.processIdentifier,
                  info[kCGWindowLayer as String] as? Int == 0,
                  let bounds = info[kCGWindowBounds as String] as? [String: Any],
                  let rect = CGRect(dictionaryRepresentation: bounds as CFDictionary) else { return false }
            return NSScreen.screens.contains { screen in
                let displayID = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? CGMainDisplayID()
                let frame = CGDisplayBounds(displayID)
                return abs(rect.minX-frame.minX)<2 && abs(rect.minY-frame.minY)<2 && rect.width>=frame.width-2 && rect.height>=frame.height-2
            }
        }
        if full { indicator.orderOut(nil) } else { indicator.orderFrontRegardless() }
    }
}
