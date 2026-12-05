import AppKit
import AVFoundation
import ApplicationServices

final class MicrophoneCapture {
    private var engine: AVAudioEngine?
    private let lock = NSLock()
    private var pcm = Data()
    private var peak: Float = 0
    var level: ((Float) -> Void)?
    var reachedLimit: (() -> Void)?

    func start() throws {
        let engine = AVAudioEngine(), node = engine.inputNode
        let input = node.outputFormat(forBus: 0)
        guard input.sampleRate > 0, input.channelCount > 0,
              let target = AVAudioFormat(commonFormat: .pcmFormatInt16, sampleRate: 16000, channels: 1, interleaved: true),
              let converter = AVAudioConverter(from: input, to: target) else { throw AppFailure(message: "No microphone input is available.") }
        pcm.removeAll(); peak = 0
        node.installTap(onBus: 0, bufferSize: 2048, format: input) { [weak self] buffer, _ in
            guard let self = self else { return }
            let capacity = AVAudioFrameCount(Double(buffer.frameLength) * 16000 / input.sampleRate + 32)
            guard let converted = AVAudioPCMBuffer(pcmFormat: target, frameCapacity: capacity) else { return }
            var supplied = false, failure: NSError?
            converter.convert(to: converted, error: &failure) { _, status in
                if supplied { status.pointee = .noDataNow; return nil }
                supplied = true; status.pointee = .haveData; return buffer
            }
            guard failure == nil, let samples = converted.int16ChannelData?[0] else { return }
            let count = Int(converted.frameLength)
            var energy: Float = 0
            for index in 0..<count { let value = Float(samples[index]) / 32768; energy += value * value }
            let rms = sqrt(energy / Float(max(1, count)))
            self.lock.lock()
            self.peak = max(self.peak, rms)
            let remaining = max(0, 16000 * 2 * 300 - self.pcm.count)
            self.pcm.append(UnsafeRawPointer(samples).assumingMemoryBound(to: UInt8.self), count: min(remaining, count * 2))
            let full = self.pcm.count >= 16000 * 2 * 300
            self.lock.unlock()
            DispatchQueue.main.async { self.level?(min(1, rms * 14)); if full { self.reachedLimit?() } }
        }
        do { try engine.start(); self.engine = engine }
        catch { node.removeTap(onBus: 0); throw error }
    }

    func stop() -> Data? {
        engine?.stop(); engine?.inputNode.removeTap(onBus: 0); engine = nil
        lock.lock(); defer { lock.unlock() }
        let bytes = pcm; pcm.removeAll()
        guard bytes.count >= 4800, peak > 0.002 else { return nil }
        var wave = Data()
        func word<T: FixedWidthInteger>(_ number: T) { var value = number.littleEndian; withUnsafeBytes(of: &value) { wave.append(contentsOf: $0) } }
        wave.append(Data("RIFF".utf8)); word(UInt32(36 + bytes.count)); wave.append(Data("WAVEfmt ".utf8))
        word(UInt32(16)); word(UInt16(1)); word(UInt16(1)); word(UInt32(16000)); word(UInt32(32000)); word(UInt16(2)); word(UInt16(16))
        wave.append(Data("data".utf8)); word(UInt32(bytes.count)); wave.append(bytes)
        return wave
    }
}

struct TextDestination {
    let pid: pid_t
    let element: AXUIElement

    static func capture() -> TextDestination? {
        guard AXIsProcessTrusted(), let app = NSWorkspace.shared.frontmostApplication,
              app.processIdentifier != ProcessInfo.processInfo.processIdentifier else { return nil }
        let owner = AXUIElementCreateApplication(app.processIdentifier)
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(owner, kAXFocusedUIElementAttribute as CFString, &value) == .success,
              let focused = value, CFGetTypeID(focused) == AXUIElementGetTypeID() else { return nil }
        let element = unsafeBitCast(focused, to: AXUIElement.self)
        guard !secure(element) else { return nil }
        return TextDestination(pid: app.processIdentifier, element: element)
    }

    func paste(_ text: String) -> Bool {
        guard let current = TextDestination.capture(), current.pid == pid, CFEqual(current.element, element), !Self.secure(element) else { return false }
        let board = NSPasteboard.general
        let saved = (board.pasteboardItems ?? []).map { item in item.types.compactMap { type -> (NSPasteboard.PasteboardType, Data)? in
            guard let data = item.data(forType: type) else { return nil }; return (type, data)
        } }
        board.clearContents(); board.setString(text, forType: .string)
        let change = board.changeCount
        let source = CGEventSource(stateID: .combinedSessionState)
        guard let down = CGEvent(keyboardEventSource: source, virtualKey: 9, keyDown: true),
              let up = CGEvent(keyboardEventSource: source, virtualKey: 9, keyDown: false) else { return false }
        down.flags = .maskCommand; up.flags = .maskCommand
        down.post(tap: .cghidEventTap); up.post(tap: .cghidEventTap)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) {
            guard board.changeCount == change else { return }
            board.clearContents()
            let items = saved.map { content -> NSPasteboardItem in
                let item = NSPasteboardItem(); for (type, data) in content { item.setData(data, forType: type) }; return item
            }
            board.writeObjects(items)
        }
        return true
    }
    private static func secure(_ element: AXUIElement) -> Bool {
        var role: CFTypeRef?
        AXUIElementCopyAttributeValue(element, kAXSubroleAttribute as CFString, &role)
        return (role as? String) == "AXSecureTextField"
    }
}
