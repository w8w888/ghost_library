import AppKit
import UtataneBalloon
import UtatanePlatformMacOS
import UtataneShell

// surface SHELL_DIRECTORY SCOPE SURFACE_ID OUTPUT.png
// balloon BALLOON_DIRECTORY OUTPUT.png

enum RenderError: Error { case usage, noImage }

func bitmap(at url: URL) throws -> CGImage {
    guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
          let image = CGImageSourceCreateImageAtIndex(source, 0, nil),
          image.width * image.height <= 8192 * 8192 else { throw RenderError.noImage }
    return image
}

/// Editable premultiplied RGBA pixels, top row first.
struct Pixels {
    let width: Int
    let height: Int
    var bytes: [UInt8]

    init(_ image: CGImage) throws {
        width = image.width
        height = image.height
        bytes = [UInt8](repeating: 0, count: width * height * 4)
        let size = CGRect(x: 0, y: 0, width: width, height: height)
        let drawn = bytes.withUnsafeMutableBytes { buffer -> Bool in
            guard let context = Self.context(buffer.baseAddress, size) else { return false }
            context.draw(image, in: size)
            return true
        }
        guard drawn else { throw RenderError.noImage }
    }

    private static func context(_ data: UnsafeMutableRawPointer?, _ size: CGRect) -> CGContext? {
        CGContext(data: data, width: Int(size.width), height: Int(size.height), bitsPerComponent: 8,
                  bytesPerRow: Int(size.width) * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)
    }

    /// Classic shells and balloons mark transparency with the top-left colour.
    mutating func keyOutTopLeft() {
        let key = Array(bytes[0 ..< 4])
        for offset in stride(from: 0, to: bytes.count, by: 4) where Array(bytes[offset ..< offset + 4]) == key {
            for channel in 0 ..< 4 { bytes[offset + channel] = 0 }
        }
    }

    /// .pna masks: brightness is opacity.
    mutating func apply(mask: Pixels) {
        guard mask.width == width, mask.height == height else { return }
        for offset in stride(from: 0, to: bytes.count, by: 4) {
            for channel in 0 ..< 4 {
                bytes[offset + channel] = UInt8(Int(bytes[offset + channel]) * Int(mask.bytes[offset]) / 255)
            }
        }
    }

    func trimmed() throws -> CGImage {
        var (left, top, right, bottom) = (width, height, -1, -1)
        for y in 0 ..< height {
            for x in 0 ..< width where bytes[(y * width + x) * 4 + 3] > 8 {
                left = min(left, x); right = max(right, x); top = min(top, y); bottom = max(bottom, y)
            }
        }
        // A fully blank surface is a hidden character, not a preview.
        guard right >= left else { throw RenderError.noImage }
        return try image(cropping: CGRect(x: left, y: top, width: right - left + 1, height: bottom - top + 1))
    }

    /// Clearly visible pixels, so faint overlays do not count as a character.
    var visibleArea: Int { stride(from: 3, to: bytes.count, by: 4).reduce(0) { $0 + (bytes[$1] > 128 ? 1 : 0) } }

    func image(cropping rect: CGRect? = nil) throws -> CGImage {
        var copy = bytes
        let image = copy.withUnsafeMutableBytes {
            Self.context($0.baseAddress, CGRect(x: 0, y: 0, width: width, height: height))?.makeImage()
        }
        guard let image = rect.map({ image?.cropping(to: $0) }) ?? image else { throw RenderError.noImage }
        return image
    }
}

func write(_ image: CGImage, to path: String) throws {
    guard let data = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:]) else {
        throw RenderError.noImage
    }
    try data.write(to: URL(filePath: path), options: .atomic)
}

@MainActor func renderSurface(_ arguments: [String]) throws {
    guard arguments.count == 4, let scope = Int(arguments[1]), let id = Int(arguments[2]) else { throw RenderError.usage }
    let shell = try ShellLoader().load(from: URL(filePath: arguments[0], directoryHint: .isDirectory))
    let work = FileManager.default.temporaryDirectory.appending(path: "ghost-library-\(UUID().uuidString)")
    try FileManager.default.createDirectory(at: work, withIntermediateDirectories: true)
    defer { try? FileManager.default.removeItem(at: work) }
    func draw(_ id: Int) throws -> CGImage {
        guard try SurfaceWindowController.dumpOffline(shell: shell, scope: scope, surfaces: String(id), to: work) > 0 else {
            throw RenderError.noImage
        }
        return try Pixels(bitmap(at: work.appending(path: "surface\(id).png"))).trimmed()
    }
    if let image = try? draw(id) { return try write(image, to: arguments[3]) }
    // Some ghosts start blank and appear once their script runs; show their first real pose.
    // A blank partner is left out, because that usually means there is none.
    guard scope == 0 else { throw RenderError.noImage }
    let poses = shell.surfaces.keys.sorted().filter { $0 != id && !(10 ..< 20).contains($0) }.prefix(60).compactMap { other in
        (try? draw(other)).flatMap { image in (try? Pixels(image)).map { (image, $0.visibleArea) } }
    }
    // Shells also list loose parts such as eyes and accessories, so take the first pose of a similar size to the largest.
    let largest = poses.map(\.1).max() ?? 0
    if largest >= 400, let pose = poses.first(where: { $0.1 * 2 >= largest }) { return try write(pose.0, to: arguments[3]) }
    throw RenderError.noImage
}

func renderBalloon(_ arguments: [String]) throws {
    guard arguments.count == 2 else { throw RenderError.usage }
    let loader = BalloonLoader()
    let balloon = try loader.load(from: URL(filePath: arguments[0], directoryHint: .isDirectory))
    let url = try loader.imageURL(speaker: .sakura, in: balloon)
    let source = try bitmap(at: url)
    var pixels = try Pixels(source)
    let mask = url.deletingPathExtension().appendingPathExtension("pna")
    let hasAlpha = ![.none, .noneSkipFirst, .noneSkipLast].contains(source.alphaInfo)
    if FileManager.default.fileExists(atPath: mask.path) {
        try pixels.apply(mask: Pixels(bitmap(at: mask)))
    } else if !(balloon.usesSelfAlpha && (hasAlpha || balloon.usesFullSelfAlpha)) {
        pixels.keyOutTopLeft()
    }
    // Keep the full canvas: descript.txt positions text relative to it.
    try write(pixels.image(), to: arguments[1])
}

do {
    let arguments = Array(CommandLine.arguments.dropFirst())
    switch arguments.first {
    case "surface": try renderSurface(Array(arguments.dropFirst()))
    case "balloon": try renderBalloon(Array(arguments.dropFirst()))
    default: throw RenderError.usage
    }
} catch RenderError.noImage {
    // Tells the library there is nothing to draw, as opposed to a failure worth retrying.
    exit(3)
} catch {
    FileHandle.standardError.write(Data("\(error)\n".utf8))
    exit(1)
}
