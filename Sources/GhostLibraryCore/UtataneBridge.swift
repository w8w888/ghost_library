import Foundation

public struct ActiveGhost: Decodable, Sendable, Equatable {
    /// Folder name.
    public let id: String
    /// Display name of the balloon in use.
    public let balloon: String

    public init(id: String, balloon: String) {
        self.id = id
        self.balloon = balloon
    }
}

public protocol UtataneBridging: Sendable {
    func activeGhosts() async throws -> [ActiveGhost]
    func play(script: String, ghostID: String?) async throws
}

public enum BridgeError: LocalizedError, Equatable {
    case notRunning
    case notResponding
    /// Utatane accepted the request but kept its current ghost.
    case switchIgnored
    case rejected(String)
    case invalidName(String)
    case didNotStart(String)

    public var errorDescription: String? {
        switch self {
        case .notRunning: "Utatane isn’t running. Open it and try again."
        case .notResponding: "Utatane isn’t responding. It may be waiting for you to answer a dialog."
        case .switchIgnored: "Utatane didn’t switch ghosts."
        case let .rejected(status): "Utatane refused the request (\(status))."
        case let .invalidName(name): "“\(name)” has a folder name that can’t be sent to Utatane."
        case let .didNotStart(name): "“\(name)” didn’t start. Utatane may be missing a module it needs."
        }
    }
}

/// Talks to the running app over its local SSTP endpoint, as the bundled utatane-mcp helper does.
public struct UtataneBridge: UtataneBridging {
    private static let endpoint = URL(string: "http://127.0.0.1:9801/api/sstp/v1")!

    public init() {}

    public func activeGhosts() async throws -> [ActiveGhost] {
        let json = try await send(Self.message(command: "GetActiveGhostList"))
        return try JSONDecoder().decode([ActiveGhost].self, from: Data(json.utf8))
    }

    public func play(script: String, ghostID: String?) async throws {
        _ = try await send(Self.message(command: "SakuraScript", ghostID: ghostID, script: script))
    }

    static func message(command: String, ghostID: String? = nil, script: String? = nil) throws -> String {
        var lines = ["SEND SSTP/1.4", "Charset: UTF-8", "Sender: Ghost Library", "Command: \(command)"]
        if let ghostID { lines.append("Ghost-ID: \(ghostID)") }
        if let script { lines.append("Script: \(script)") }
        if let bad = lines.first(where: { $0.contains(where: \.isNewline) }) { throw BridgeError.invalidName(bad) }
        return lines.joined(separator: "\r\n") + "\r\n\r\n"
    }

    static func script(in response: String) throws -> String {
        let lines = response.split(whereSeparator: \.isNewline)
        let status = lines.first.map(String.init) ?? "no response"
        guard status.contains(" 200") || status.contains(" 204") else { throw BridgeError.rejected(status) }
        return lines.first { $0.hasPrefix("Script:") }
            .map { $0.dropFirst("Script:".count).trimmingCharacters(in: .whitespaces) } ?? ""
    }

    private func send(_ message: String) async throws -> String {
        var request = URLRequest(url: Self.endpoint, timeoutInterval: 5)
        request.httpMethod = "POST"
        request.setValue("text/plain; charset=UTF-8", forHTTPHeaderField: "Content-Type")
        request.httpBody = Data(message.utf8)
        let data: Data
        do { (data, _) = try await URLSession.shared.data(for: request) }
        catch let error as CancellationError { throw error }
        catch let error as URLError where error.code == .timedOut { throw BridgeError.notResponding }
        catch { throw BridgeError.notRunning }
        return try Self.script(in: String(decoding: data, as: UTF8.self))
    }
}
