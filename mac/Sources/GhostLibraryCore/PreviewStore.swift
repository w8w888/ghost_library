import CryptoKit
import Foundation

public enum PreviewRequest: Sendable, Hashable {
    case surface(shell: URL, scope: Int, id: Int)
    case balloon(URL)

    var directory: URL {
        switch self {
        case let .surface(shell, _, _): shell
        case let .balloon(directory): directory
        }
    }

    var arguments: [String] {
        switch self {
        case let .surface(shell, scope, id): ["surface", shell.path, String(scope), String(id)]
        case let .balloon(directory): ["balloon", directory.path]
        }
    }
}

/// Renders previews through the helper and keeps them until the source folder changes.
public actor PreviewStore {
    private let renderer: URL
    private let cacheDirectory: URL
    private let limit: Int
    private var running = 0
    private var waiting: [CheckedContinuation<Void, Never>] = []
    private var tasks: [PreviewRequest: Task<URL?, Never>] = [:]

    public init(renderer: URL, cacheDirectory: URL, limit: Int = 3) {
        self.renderer = renderer
        self.cacheDirectory = cacheDirectory
        self.limit = limit
    }

    /// nil when the content has no such image or its format cannot be drawn.
    public func image(for request: PreviewRequest) async -> URL? {
        if let task = tasks[request] { return await task.value }
        let task = Task { await render(request) }
        tasks[request] = task
        return await task.value
    }

    /// Re-check folders on the next request.
    public func invalidate() {
        tasks.removeAll()
    }

    private func render(_ request: PreviewRequest) async -> URL? {
        let output = cacheDirectory.appending(path: Self.cacheName(for: request))
        let blank = output.appendingPathExtension("none")
        if FileManager.default.fileExists(atPath: output.path) { return output }
        if FileManager.default.fileExists(atPath: blank.path) { return nil }
        try? FileManager.default.createDirectory(at: cacheDirectory, withIntermediateDirectories: true)
        await acquire()
        defer { release() }
        let status = await Self.run(renderer, request.arguments + [output.path])
        // Most single-character ghosts have no partner to draw; do not look again on every launch.
        if status == 3 { try? Data().write(to: blank) }
        return status == 0 && FileManager.default.fileExists(atPath: output.path) ? output : nil
    }

    private func acquire() async {
        if running < limit { running += 1; return }
        await withCheckedContinuation { waiting.append($0) }
    }

    private func release() {
        if waiting.isEmpty { running -= 1 } else { waiting.removeFirst().resume() }
    }

    private static func run(_ executable: URL, _ arguments: [String]) async -> Int32? {
        await withCheckedContinuation { continuation in
            let process = Process()
            process.executableURL = executable
            process.arguments = arguments
            process.standardOutput = FileHandle.nullDevice
            process.standardError = FileHandle.nullDevice
            process.terminationHandler = { continuation.resume(returning: $0.terminationReason == .exit ? $0.terminationStatus : nil) }
            do {
                try process.run()
                DispatchQueue.global().asyncAfter(deadline: .now() + 30) { if process.isRunning { process.terminate() } }
            } catch {
                process.terminationHandler = nil
                continuation.resume(returning: nil)
            }
        }
    }

    static func cacheName(for request: PreviewRequest) -> String {
        let files = (try? FileManager.default.contentsOfDirectory(
            at: request.directory, includingPropertiesForKeys: [.contentModificationDateKey, .fileSizeKey]
        )) ?? []
        let stamps = files.map { file in
            let values = try? file.resourceValues(forKeys: [.contentModificationDateKey, .fileSizeKey])
            return "\(file.lastPathComponent):\(values?.fileSize ?? 0):\(values?.contentModificationDate?.timeIntervalSince1970 ?? 0)"
        }.sorted()
        let key = (["v2"] + request.arguments + stamps).joined(separator: "\n")
        return SHA256.hash(data: Data(key.utf8)).map { String(format: "%02x", $0) }.joined() + ".png"
    }
}
