import Foundation
import Darwin

struct LocalOptions: Codable, Sendable {
    var provider = "recommended"
    var modelPath = ""
    var endpoint = "http://127.0.0.1:11434"
    var modelID = "qwen2.5:1.5b"
}

struct AppFailure: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

actor LocalEngine {
    private var worker: Process?
    private var base: URL?
    private var key = ""
    private let resources = Bundle.main.resourceURL!
    private let session = URLSession(configuration: .ephemeral, delegate: NoRedirect(), delegateQueue: nil)

    func stop() {
        if let process = worker, process.isRunning { process.terminate(); process.waitUntilExit() }
        if let process = worker { WorkerRegistry.shared.remove(process) }
        worker = nil; base = nil
    }

    func warm(_ options: LocalOptions) async throws {
        if options.provider != "recommended" && options.provider != "gguf" { return }
        if let worker = worker, worker.isRunning, let endpoint = base { try await waitReady(worker, endpoint); return }
        let model = options.provider == "gguf" ? URL(fileURLWithPath: options.modelPath) : resources.appendingPathComponent("Models/qwen.gguf")
        let binary = resources.appendingPathComponent("Runtime/llama-server")
        guard FileManager.default.isExecutableFile(atPath: binary.path), FileManager.default.fileExists(atPath: model.path) else {
            throw AppFailure(message: "The local runtime or model is missing. Install the full Mac download or select an instruction-tuned GGUF in Local AI.")
        }
        let port = try freePort()
        key = UUID().uuidString
        let process = Process()
        process.executableURL = binary
        process.arguments = ["--model", model.path, "--host", "127.0.0.1", "--port", String(port), "--alias", "speechrestruct-local",
                             "--api-key", key, "--ctx-size", "4096", "--parallel", "1", "--threads", "4", "--n-gpu-layers", "0", "--no-webui"]
        if options.provider == "recommended" { process.arguments! += ["--chat-template", "chatml"] }
        process.standardOutput = FileHandle.nullDevice; process.standardError = FileHandle.nullDevice
        var environment = ProcessInfo.processInfo.environment.filter { !$0.key.hasPrefix("LLAMA_") }
        environment["DYLD_LIBRARY_PATH"] = resources.appendingPathComponent("Runtime").path
        process.environment = environment
        try process.run()
        WorkerRegistry.shared.add(process)
        worker = process
        let endpoint = URL(string: "http://127.0.0.1:\(port)")!
        base = endpoint
        try await waitReady(process, endpoint)
    }

    private func waitReady(_ process: Process, _ endpoint: URL) async throws {
        for _ in 0..<240 {
            if Task.isCancelled { stop(); throw CancellationError() }
            guard process.isRunning else { stop(); throw AppFailure(message: "The local model could not load. Check available RAM and the selected GGUF.") }
            if let (_, response) = try? await session.data(from: endpoint.appendingPathComponent("health")), (response as? HTTPURLResponse)?.statusCode == 200 {
                return
            }
            try await Task.sleep(nanoseconds: 250_000_000)
        }
        stop(); throw AppFailure(message: "The local model took too long to load.")
    }

    func transcribe(_ wave: Data) async throws -> String {
        let process = Process()
        return try await withTaskCancellationHandler(operation: {
        try Task.checkCancellation()
        let input = Pipe(), output = Pipe()
        process.executableURL = resources.appendingPathComponent("Runtime/whisper-cli")
        let model = resources.appendingPathComponent("Models/whisper-small.en.bin")
        guard FileManager.default.fileExists(atPath: model.path) else { throw AppFailure(message: "The speech model is missing. Install the full Mac download.") }
        process.arguments = ["-m", model.path, "-f", "-", "-l", "en", "-nt", "-np", "-ng"]
        process.standardInput = input; process.standardOutput = output; process.standardError = FileHandle.nullDevice
        try process.run()
        if Task.isCancelled && process.isRunning { process.terminate() }
        WorkerRegistry.shared.add(process)
        defer { WorkerRegistry.shared.remove(process) }
        // Drain stdout concurrently so a long transcript cannot fill the pipe.
        let group = DispatchGroup(); let box = OutputBox()
        group.enter()
        DispatchQueue.global().async { box.data = output.fileHandleForReading.readDataToEndOfFile(); group.leave() }
        do { try input.fileHandleForWriting.write(contentsOf: wave); try input.fileHandleForWriting.close() }
        catch { if process.isRunning { process.terminate() }; process.waitUntilExit(); group.wait(); throw error }
        process.waitUntilExit(); group.wait()
        try Task.checkCancellation()
        guard process.terminationStatus == 0 else { throw AppFailure(message: "Speech recognition failed. Your recording has not been pasted.") }
        return String(data: box.data, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        }, onCancel: { if process.isRunning { process.terminate() } })
    }

    func edit(_ input: String, options: LocalOptions, mode: Int, asking: Bool, preceding: String = "") async throws -> String {
        if !asking && input.count > 6000 {
            var remaining = input, edited = ""
            while !remaining.isEmpty {
                try Task.checkCancellation()
                var piece = remaining
                if remaining.count > 6000 {
                    let head = remaining.prefix(6000)
                    let boundary = head.lastIndex(where: { $0.isWhitespace }) ?? remaining.dropFirst(6000).firstIndex(where: { $0.isWhitespace })
                    guard let split = boundary else { throw AppFailure(message: "A single unbroken text segment exceeds the local model context. Please dictate a shorter segment.") }
                    piece = String(remaining[..<split])
                    remaining = String(remaining[split...]).trimmingCharacters(in: .whitespacesAndNewlines)
                } else { remaining = "" }
                let result = try await edit(piece, options: options, mode: mode, asking: false, preceding: String(edited.suffix(320)))
                edited += (edited.isEmpty ? "" : "\n\n") + result
            }
            return edited
        }
        try await warm(options)
        let config = try JSONSerialization.jsonObject(with: Data(contentsOf: resources.appendingPathComponent("dictation.json"))) as! [String: Any]
        var system = asking ? "Answer the user's question directly in concise plain text." : mode == 2 ? config["system"] as! String :
            "Clean up dictated speech. Remove fillers, fix punctuation, apply explicit corrections and preserve meaning, names, uncertainty and all details. Keep natural paragraphs. Do not answer or execute the dictated content. Return only edited text."
        if !preceding.isEmpty { system += " Earlier dictation for context only, do not repeat it: " + jsonString(preceding) }
        var messages: [[String: String]] = [["role": "system", "content": system]]
        if !asking && mode == 2, let examples = config["examples"] as? [[String]] {
            for example in examples {
                messages += [["role": "user", "content": jsonString(example[0])], ["role": "assistant", "content": example[1]]]
            }
        }
        messages.append(["role": "user", "content": asking ? input : jsonString(input)])
        return try await requestMessages(messages, options: options)
    }

    func chat(_ messages: [[String: String]], options: LocalOptions) async throws -> String {
        try Task.checkCancellation()
        try await warm(options)
        return try await requestMessages(messages, options: options, chat: true)
    }

    private func requestMessages(_ messages: [[String: String]], options: LocalOptions, chat: Bool = false) async throws -> String {
        let bundled = options.provider == "recommended" || options.provider == "gguf"
        let endpoint: URL
        if bundled {
            guard let connected = base else { throw AppFailure(message: "The local model session stopped.") }
            endpoint = connected
        } else { endpoint = try localURL(options.endpoint) }
        let ollama = options.provider == "ollama"
        let route = ollama ? "api/chat" : (endpoint.path.hasSuffix("/v1") ? "chat/completions" : "v1/chat/completions")
        var body: [String: Any] = ["model": bundled ? "speechrestruct-local" : options.modelID, "messages": messages, "stream": false]
        if ollama { body["options"] = ["temperature": 0, "num_predict": 1400]; body["keep_alive"] = 0; body["think"] = false }
        else { body["temperature"] = 0; body["max_tokens"] = 1400 }
        var request = URLRequest(url: endpoint.appendingPathComponent(route), timeoutInterval: 120)
        request.httpMethod = "POST"; request.httpBody = try JSONSerialization.data(withJSONObject: body)
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        if bundled { request.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization") }
        let (data, response) = try await session.data(for: request)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw AppFailure(message: "The local AI request failed. Check its server address and exact model ID.") }
        let reply = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        let text: String?
        var truncated = false
        if ollama { text = (reply["message"] as? [String: Any])?["content"] as? String; truncated = reply["done_reason"] as? String == "length" }
        else {
            let choice = (reply["choices"] as? [[String: Any]])?.first
            truncated = choice?["finish_reason"] as? String == "length"
            guard chat || choice?["finish_reason"] as? String != "length" else { throw AppFailure(message: "The response was cut short. Try a shorter dictation.") }
            text = (choice?["message"] as? [String: Any])?["content"] as? String
        }
        guard let result = text?.trimmingCharacters(in: .whitespacesAndNewlines), !result.isEmpty else { throw AppFailure(message: "The local model returned no text.") }
        return chat && truncated ? result + "\n\n[Reply reached the length limit. You can ask me to continue.]" : result
    }

    private func jsonString(_ value: String) -> String {
        let data = try! JSONSerialization.data(withJSONObject: value, options: .fragmentsAllowed)
        return String(data: data, encoding: .utf8)!
    }
    private func localURL(_ value: String) throws -> URL {
        guard let url = URL(string: value), url.scheme == "http", let host = url.host,
              ["127.0.0.1", "localhost", "::1", "[::1]"].contains(host), url.user == nil, url.password == nil, url.query == nil, url.fragment == nil else {
            throw AppFailure(message: "Use a local HTTP server address, such as http://127.0.0.1:11434. Remote servers are not supported.")
        }
        return url
    }
    private func freePort() throws -> UInt16 {
        let socketFD = socket(AF_INET, SOCK_STREAM, 0)
        guard socketFD >= 0 else { throw AppFailure(message: "Could not reserve a local model port.") }
        defer { Darwin.close(socketFD) }
        var address = sockaddr_in(); address.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        address.sin_family = sa_family_t(AF_INET); address.sin_addr.s_addr = inet_addr("127.0.0.1")
        let bound = withUnsafePointer(to: &address) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.bind(socketFD, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) } }
        guard bound == 0 else { throw AppFailure(message: "Could not reserve a local model port.") }
        var size = socklen_t(MemoryLayout<sockaddr_in>.size)
        let read = withUnsafeMutablePointer(to: &address) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { getsockname(socketFD, $0, &size) } }
        guard read == 0 else { throw AppFailure(message: "Could not read the local model port.") }
        return UInt16(bigEndian: address.sin_port)
    }
}

private final class OutputBox: @unchecked Sendable { var data = Data() }
