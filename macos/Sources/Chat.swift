import AppKit
import SwiftUI
import AVFoundation
import CryptoKit

struct ChatMessage: Codable, Identifiable, Sendable {
    var id = UUID()
    var role: String
    var content: String
}
struct AIConversation: Codable, Identifiable, Sendable {
    var id = UUID()
    var title: String
    var pinned = false
    var updated = Date()
    var messages: [ChatMessage] = []
}
enum ChatStore {
    static let url = HistoryStore.directory.appendingPathComponent("chats.enc")
    static func load() throws -> [AIConversation] {
        guard FileManager.default.fileExists(atPath: url.path) else { return [] }
        let clear = try AES.GCM.open(AES.GCM.SealedBox(combined: Data(contentsOf: url)), using: HistoryStore.key())
        let entries = try JSONDecoder().decode([AIConversation].self, from: clear)
        guard entries.count <= 100, Set(entries.map(\.id)).count == entries.count,
              entries.allSatisfy({ $0.messages.allSatisfy { ["user", "assistant"].contains($0.role) } }) else {
            throw AppFailure(message: "Chat history is invalid. The saved file has been left unchanged.")
        }
        return entries
    }
    static func save(_ entries: [AIConversation]) throws {
        try FileManager.default.createDirectory(at: HistoryStore.directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let data = try JSONEncoder().encode(entries)
        guard let encrypted = try AES.GCM.seal(data, using: HistoryStore.key()).combined else { throw AppFailure(message: "Could not encrypt chat history.") }
        try encrypted.write(to: url, options: .atomic)
    }
}

@MainActor final class ChatModel: NSObject, ObservableObject, NSWindowDelegate {
    @Published var entries: [AIConversation] = []
    @Published var selected: UUID?
    @Published var draft = ""
    @Published var busy = false
    @Published var listening = false
    @Published var status = "Chats stay on this computer. Enter a message or use Talk."
    @Published var unsavedAnswer = ""
    private var loadFailed = false
    private weak var app: AppModel?
    let engine = LocalEngine()
    private let mic = MicrophoneCapture()
    private var operation: Task<Void, Never>?
    var active: Bool { busy || listening }
    var current: AIConversation? { entries.first { $0.id == selected } }
    var sorted: [AIConversation] { entries.sorted { $0.pinned != $1.pinned ? $0.pinned : $0.updated > $1.updated } }
    var modelName: String {
        guard let options = app?.options else { return "Local AI" }
        return options.provider == "recommended" ? "Qwen2.5 1.5B Instruct" : options.provider == "gguf" ? URL(fileURLWithPath: options.modelPath).lastPathComponent : options.modelID
    }
    init(app: AppModel) {
        self.app = app
        super.init()
        do { entries = try ChatStore.load() } catch { loadFailed = true; status = error.localizedDescription }
        mic.reachedLimit = { [weak self] in self?.voice() }
    }
    func windowWillClose(_ notification: Notification) { stop() }
    func change(_ action: () throws -> Void) {
        guard !active && !loadFailed else { return }
        let backup = entries, oldSelection = selected
        do { try action(); try ChatStore.save(entries) }
        catch { entries = backup; selected = oldSelection; status = error.localizedDescription }
    }
    func newChat() { guard !active else { return }; selected = nil; draft = ""; unsavedAnswer = "" }
    func pin() { change { if let index = entries.firstIndex(where: { $0.id == selected }) { entries[index].pinned.toggle() } } }
    func rename(_ title: String) {
        let title = title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !title.isEmpty && title.count <= 80 else { status = "Use a title between 1 and 80 characters."; return }
        change { if let index = entries.firstIndex(where: { $0.id == selected }) { entries[index].title = title } }
    }
    func delete() { change { entries.removeAll { $0.id == selected }; selected = nil } }
    private func context(_ messages: [ChatMessage]) -> [[String: String]] {
        var recent: [ChatMessage] = [], remaining = 6000
        for message in messages.reversed() {
            guard message.content.count + 24 <= remaining else { break }
            recent.insert(message, at: 0); remaining -= message.content.count + 24
        }
        while recent.first?.role == "assistant" { recent.removeFirst() }
        let trimmed = recent.count != messages.count
        if trimmed { status = "Older messages are saved; only recent turns fit the model context." }
        return [["role": "system", "content": "You are a helpful conversational assistant. Answer the user directly using the available conversation. " + (trimmed ? "Older messages are unavailable; ask for missing details." : "")]] + recent.map { ["role": $0.role, "content": $0.content] }
    }
    func send(retry: Bool = false) {
        guard !active && !loadFailed, let app = app else { return }
        guard !app.busy && !app.recording else { status = "Finish dictation or Ask AI first."; return }
        let text = draft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard retry || !text.isEmpty else { return }
        guard retry || text.count <= 3000 else { status = "Shorten the message to 3,000 characters. Your draft is kept."; return }
        let backup = entries, oldSelection = selected
        do {
            if !retry {
                if selected == nil {
                    if entries.count == 100 {
                        guard let oldest = entries.filter({ !$0.pinned }).min(by: { $0.updated < $1.updated }) else { throw AppFailure(message: "All 100 chats are pinned. Unpin or delete one first.") }
                        entries.removeAll { $0.id == oldest.id }
                    }
                    let chat = AIConversation(title: String(text.replacingOccurrences(of: "\n", with: " ").prefix(60)))
                    entries.append(chat); selected = chat.id
                }
                guard let index = entries.firstIndex(where: { $0.id == selected }) else { return }
                entries[index].messages.append(ChatMessage(role: "user", content: text)); entries[index].updated = Date()
                try ChatStore.save(entries); draft = ""
            }
        } catch { entries = backup; selected = oldSelection; status = error.localizedDescription; return }
        guard let chat = current, chat.messages.last?.role == "user" else { return }
        let messages = context(chat.messages), options = app.options, id = chat.id
        busy = true; unsavedAnswer = ""; status = "Generating locally…"
        operation = Task { [weak self] in
            guard let self = self else { return }
            do {
                let answer = try await self.engine.chat(messages, options: options)
                try Task.checkCancellation()
                if let index = self.entries.firstIndex(where: { $0.id == id }) {
                    let backup = self.entries
                    self.entries[index].messages.append(ChatMessage(role: "assistant", content: answer)); self.entries[index].updated = Date()
                    do { try ChatStore.save(self.entries); self.status = chat.messages.reduce(0, { $0 + $1.content.count + 24 }) > 6000 ? "Older messages are saved; recent turns used for context." : "Ready" }
                    catch { self.entries = backup; self.unsavedAnswer = answer; self.status = "Answer generated but not saved: " + error.localizedDescription }
                }
            } catch { self.status = Task.isCancelled ? "Stopped. Your message is saved; use Retry." : "Chat failed: " + error.localizedDescription + " Use Retry." }
            await self.engine.stop(); self.busy = false; self.operation = nil
        }
    }
    func voice() {
        guard !busy && !loadFailed, let app = app else { return }
        if !listening {
            guard !app.busy && !app.recording else { status = "Finish dictation first."; return }
            guard AVCaptureDevice.authorizationStatus(for: .audio) == .authorized else { status = "Enable microphone permission in the main window."; return }
            do { try mic.start(); listening = true; status = "Listening…" } catch { status = error.localizedDescription }
        } else {
            listening = false
            guard let audio = mic.stop() else { status = "No speech detected."; return }
            busy = true; status = "Transcribing locally…"
            operation = Task { [weak self] in
                guard let self = self else { return }
                do {
                    let raw = try await self.engine.transcribe(audio); try Task.checkCancellation()
                    self.draft += (self.draft.isEmpty ? "" : " ") + raw
                    self.busy = false; self.operation = nil; self.send()
                } catch { self.status = Task.isCancelled ? "Voice message cancelled." : error.localizedDescription; self.busy = false; self.operation = nil }
            }
        }
    }
    func stop() { if listening { _ = mic.stop(); listening = false }; operation?.cancel(); Task { await engine.stop() } }
}

struct ChatView: View {
    @ObservedObject var model: ChatModel
    @State private var rename = false
    @State private var title = ""
    @State private var deleting = false
    var body: some View {
        NavigationSplitView {
            VStack(alignment: .leading) {
                HStack { Text("AI chats").font(.title2); Spacer(); Button("New") { model.newChat() } }.padding()
                Text("\(model.entries.count) / 100 · pinned chats are kept").font(.caption).foregroundColor(.secondary).padding(.horizontal)
                List(model.sorted, selection: $model.selected) { chat in
                    VStack(alignment: .leading) { Text((chat.pinned ? "★ " : "") + chat.title).lineLimit(2); Text(chat.updated, style: .date).font(.caption).foregroundColor(.secondary) }.tag(chat.id)
                }
                HStack { Button(model.current?.pinned == true ? "Unpin" : "Pin") { model.pin() }; Button("Rename") { title = model.current?.title ?? ""; rename = true }; Button("Delete") { deleting = true } }.padding().disabled(model.selected == nil)
            }.disabled(model.active)
        } detail: {
            VStack(alignment: .leading, spacing: 14) {
                Text(model.modelName).font(.title2)
                ScrollViewReader { proxy in
                    ScrollView {
                        LazyVStack(alignment: .leading, spacing: 18) {
                            if model.current == nil { Text("Talk or type to your local model. At 100 chats, starting another removes the oldest unpinned chat.").foregroundColor(.secondary) }
                            ForEach(model.current?.messages ?? []) { message in
                                VStack(alignment: .leading, spacing: 5) { Text(message.role == "user" ? "You" : "AI").font(.caption).foregroundColor(.secondary); Text(message.content).textSelection(.enabled) }.frame(maxWidth: .infinity, alignment: .leading).id(message.id)
                            }
                            if !model.unsavedAnswer.isEmpty { Text("AI (not saved)\n" + model.unsavedAnswer).textSelection(.enabled) }
                        }
                    }.onChange(of: model.current?.messages.count) { _ in if let id = model.current?.messages.last?.id { proxy.scrollTo(id, anchor: .bottom) } }
                }
                Text(model.status).font(.callout).foregroundColor(.secondary)
                TextEditor(text: $model.draft).frame(height: 90).disabled(model.active).accessibilityLabel("Message to local AI")
                HStack {
                    Button("Send") { model.send() }.disabled(model.active)
                    Button(model.listening ? "Stop & send" : "Talk") { model.voice() }.disabled(model.busy)
                    Button("Stop") { model.stop() }.disabled(!model.active)
                    Button("Retry") { model.send(retry: true) }.disabled(model.active || model.current?.messages.last?.role != "user")
                    if model.busy { ProgressView().controlSize(.small) }
                }
            }.padding(24)
        }.frame(minWidth: 760, minHeight: 520).preferredColorScheme(.dark)
        .onChange(of: model.selected) { _ in model.draft = ""; model.unsavedAnswer = "" }
        .alert("Rename conversation", isPresented: $rename) { TextField("Title", text: $title); Button("Save") { model.rename(title) }; Button("Cancel", role: .cancel) {} }
        .confirmationDialog("Delete this conversation?", isPresented: $deleting, titleVisibility: .visible) { Button("Delete", role: .destructive) { model.delete() } }
    }
}
