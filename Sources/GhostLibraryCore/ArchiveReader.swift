import Foundation

/// Reads the archive formats ghosts are shared in, using the libarchive tool built into macOS:
/// ZIP and NAR, LZH, 7z, RAR, CAB, tar, and self-extracting EXE files made from them.
struct ArchiveReader: Sendable {
    static let extensions: Set<String> = [
        "nar", "zip", "lzh", "lha", "7z", "rar", "cab", "exe", "tar", "tgz", "tbz", "txz", "gz", "bz2", "xz"
    ]

    static func isArchive(_ name: String) -> Bool {
        extensions.contains((name as NSString).pathExtension.lowercased())
    }

    enum Failure: LocalizedError {
        case unreadable, tooLarge, cannotExtract

        var errorDescription: String? {
            switch self {
            case .unreadable: "Not a readable archive. It may be damaged or password-protected."
            case .tooLarge: "Too large to open."
            case .cannotExtract: "Couldn’t be unpacked. It may be damaged or password-protected."
            }
        }
    }

    struct Listing: Sendable {
        let names: [String]
        let isJapanese: Bool
    }

    private static let maximumEntries = 100_000
    private static let maximumBytes = 4 * 1024 * 1024 * 1024

    static func list(_ archive: URL) throws -> Listing {
        // Names in older archives are Shift_JIS with nothing saying so.
        for isJapanese in [false, true] {
            let result = try run(options(isJapanese) + ["-tvf", archive.path], timeout: 60)
            guard result.status == 0 else { continue }
            // One garbled name must not hide everything else in the archive.
            let text = String(decoding: result.output, as: UTF8.self)
            let isGarbled = text.contains("\u{FFFD}") || text.range(of: #"\\[2-3][0-7]{2}"#, options: .regularExpression) != nil
            guard isJapanese || !isGarbled else { continue }
            var names: [String] = []
            var bytes = 0
            for line in text.split(separator: "\n") {
                // mode links owner group size month day time name
                let fields = line.split(separator: " ", maxSplits: 8, omittingEmptySubsequences: true)
                guard fields.count == 9 else { continue }
                bytes += Int(fields[4]) ?? 0
                names.append(fields[8].replacingOccurrences(of: "\\", with: "/"))
            }
            guard names.count <= maximumEntries, bytes <= maximumBytes else { throw Failure.tooLarge }
            guard !names.isEmpty else { throw Failure.unreadable }
            return Listing(names: names, isJapanese: isJapanese)
        }
        throw Failure.unreadable
    }

    /// bsdtar refuses absolute paths, "..", and writing through symbolic links.
    static func extract(_ archive: URL, listing: Listing, to directory: URL) throws {
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let result = try run(options(listing.isJapanese) + [
            "-x", "--no-same-owner", "--no-same-permissions", "--no-xattrs", "--no-acls", "-f", archive.path, "-C", directory.path
        ], timeout: 300)
        // Even after a failure, so the partial copy can be deleted.
        makeWritable(directory)
        guard result.status == 0 else { throw Failure.cannotExtract }
        try tidy(directory)
    }

    /// Old archives often mark folders read-only, which would stop ghosts from saving and block deletion.
    static func makeWritable(_ root: URL) {
        let manager = FileManager.default
        func fix(_ url: URL, _ needed: Int) {
            guard let mode = (try? manager.attributesOfItem(atPath: url.path))?[.posixPermissions] as? Int, mode & needed != needed else { return }
            try? manager.setAttributes([.posixPermissions: mode | needed], ofItemAtPath: url.path)
        }
        func visit(_ directory: URL) {
            // Before listing: a folder may not even be readable yet.
            fix(directory, 0o700)
            let keys: Set<URLResourceKey> = [.isDirectoryKey, .isSymbolicLinkKey]
            for url in (try? manager.contentsOfDirectory(at: directory, includingPropertiesForKeys: Array(keys))) ?? [] {
                let values = try? url.resourceValues(forKeys: keys)
                if values?.isSymbolicLink == true { continue }
                if values?.isDirectory == true { visit(url) } else { fix(url, 0o600) }
            }
        }
        visit(root)
    }

    private static func options(_ isJapanese: Bool) -> [String] {
        isJapanese ? ["--options", "hdrcharset=CP932"] : []
    }

    /// Drops links and restores folders from names that kept Windows separators.
    private static func tidy(_ root: URL) throws {
        let manager = FileManager.default
        let keys: [URLResourceKey] = [.isSymbolicLinkKey, .isDirectoryKey]
        let urls = manager.enumerator(at: root, includingPropertiesForKeys: keys)?.compactMap { $0 as? URL } ?? []
        for url in urls {
            let values = try? url.resourceValues(forKeys: Set(keys))
            if values?.isSymbolicLink == true {
                try manager.removeItem(at: url)
            } else if values?.isDirectory != true, url.lastPathComponent.contains("\\") {
                let parts = url.lastPathComponent.split(separator: "\\").map(String.init)
                guard !parts.isEmpty, !parts.contains(".."), !parts.contains(".") else { try manager.removeItem(at: url); continue }
                let target = parts.reduce(url.deletingLastPathComponent()) { $0.appending(path: $1) }
                try manager.createDirectory(at: target.deletingLastPathComponent(), withIntermediateDirectories: true)
                if !manager.fileExists(atPath: target.path) { try manager.moveItem(at: url, to: target) }
            }
        }
    }

    private static func run(_ arguments: [String], timeout: TimeInterval) throws -> (status: Int32, output: Data) {
        let process = Process()
        let pipe = Pipe()
        process.executableURL = URL(filePath: "/usr/bin/bsdtar")
        process.arguments = arguments
        process.environment = ["LC_ALL": "en_US.UTF-8", "PATH": "/usr/bin:/bin"]
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        try process.run()
        let watchdog = DispatchWorkItem { process.terminate() }
        DispatchQueue.global().asyncAfter(deadline: .now() + timeout, execute: watchdog)
        let output = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        watchdog.cancel()
        return (process.terminationStatus, output)
    }
}
