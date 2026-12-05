import Foundation
import CryptoKit
import Security

struct HistoryEntry: Identifiable, Codable {
    var id = UUID()
    var created = Date()
    var text: String
    var title: String { String(text.split(whereSeparator: { $0.isNewline }).first ?? "Dictation").prefix(70).description }
}

enum HistoryStore {
    static let directory = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("SpeechRestruct", isDirectory: true)
    static func key() throws -> SymmetricKey {
        let query: [String: Any] = [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: "SpeechRestruct.history", kSecAttrAccount as String: "encryption-key"]
        var lookup = query; lookup[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(lookup as CFDictionary, &result)
        if status == errSecSuccess, let data = result as? Data { return SymmetricKey(data: data) }
        guard status == errSecItemNotFound else { throw AppFailure(message: "History encryption key is unavailable in Keychain.") }
        let key = SymmetricKey(size: .bits256)
        var save = query; save[kSecValueData as String] = key.withUnsafeBytes { Data($0) }
        save[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        guard SecItemAdd(save as CFDictionary, nil) == errSecSuccess else { throw AppFailure(message: "Could not save the history encryption key.") }
        return key
    }
    static func load() throws -> [HistoryEntry] {
        let url = directory.appendingPathComponent("history.enc")
        guard FileManager.default.fileExists(atPath: url.path) else { return [] }
        let box = try AES.GCM.SealedBox(combined: Data(contentsOf: url))
        return Array(try JSONDecoder().decode([HistoryEntry].self, from: AES.GCM.open(box, using: key())).prefix(100))
    }
    static func save(_ entries: [HistoryEntry]) throws {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let data = try JSONEncoder().encode(Array(entries.prefix(100)))
        guard let encrypted = try AES.GCM.seal(data, using: key()).combined else { throw AppFailure(message: "Could not encrypt history.") }
        try encrypted.write(to: directory.appendingPathComponent("history.enc"), options: .atomic)
    }
}
