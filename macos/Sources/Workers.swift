import Foundation

/// Owns only workers started by SpeechRestruct, never an external Ollama server.
final class WorkerRegistry: @unchecked Sendable {
    static let shared = WorkerRegistry()
    private let lock = NSLock()
    private var workers: [Process] = []
    func add(_ process: Process) { lock.lock(); workers.append(process); lock.unlock() }
    func remove(_ process: Process) { lock.lock(); workers.removeAll { $0 === process }; lock.unlock() }
    func stopAll() {
        lock.lock(); let snapshot = workers; lock.unlock()
        for worker in snapshot where worker.isRunning { worker.terminate() }
    }
}
