import AppKit
import GhostLibraryCore
import SwiftUI

/// Loads rendered previews once per request and measures them in pixels, ignoring PNG resolution tags.
@MainActor
final class PreviewLoader: ObservableObject {
    @Published private(set) var images: [PreviewRequest: NSImage] = [:]
    @Published private(set) var isLoading = true

    func load(_ requests: [PreviewRequest], from store: PreviewStore) async {
        isLoading = true
        var loaded: [PreviewRequest: NSImage] = [:]
        for request in requests {
            guard let url = await store.image(for: request), let image = NSImage(contentsOf: url) else { continue }
            if let pixels = image.representations.first {
                image.size = NSSize(width: pixels.pixelsWide, height: pixels.pixelsHigh)
            }
            loaded[request] = image
        }
        guard !Task.isCancelled else { return }
        images = loaded
        isLoading = false
    }
}

extension LibraryGhost {
    /// Partner on the left, main character on the right, as ghosts stand on the desktop.
    var previewRequests: [PreviewRequest] {
        characters.filter { $0.scope < 2 }.sorted { $0.scope > $1.scope }
            .map { .surface(shell: shellDirectory, scope: $0.scope, id: $0.surfaceID) }
    }
}

struct ImagesPreview: View {
    let requests: [PreviewRequest]
    let store: PreviewStore
    var isCompact = false
    @StateObject private var loader = PreviewLoader()

    var body: some View {
        GeometryReader { proxy in
            let images = requests.compactMap { loader.images[$0] }
            if images.isEmpty {
                placeholder.frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                let spacing: CGFloat = isCompact ? 2 : 8
                let width = images.map(\.size.width).reduce(0, +)
                let height = images.map(\.size.height).max() ?? 1
                let available = proxy.size.width - spacing * CGFloat(images.count - 1)
                let scale = min(1.5, available / width, proxy.size.height / height)
                HStack(alignment: .bottom, spacing: spacing) {
                    ForEach(Array(images.enumerated()), id: \.offset) { _, image in
                        Image(nsImage: image).resizable().interpolation(.high)
                            .frame(width: image.size.width * scale, height: image.size.height * scale)
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .bottom)
            }
        }
        .task(id: requests) { await loader.load(requests, from: store) }
        .accessibilityHidden(true)
    }

    @ViewBuilder private var placeholder: some View {
        if loader.isLoading {
            ProgressView().controlSize(.small)
        } else {
            VStack(spacing: 6) {
                Image(systemName: "photo").font(isCompact ? .title2 : .largeTitle)
                if !isCompact { Text("No preview").font(.caption) }
            }
            .foregroundStyle(.secondary)
        }
    }
}

struct BalloonPreview: View {
    let balloon: LibraryBalloon
    let text: String
    let store: PreviewStore
    @StateObject private var loader = PreviewLoader()

    var body: some View {
        GeometryReader { proxy in
            if let image = loader.images[.balloon(balloon.directory)] {
                let size = image.size
                let scale = min(1, proxy.size.width / size.width, proxy.size.height / size.height)
                ZStack(alignment: .topLeading) {
                    Image(nsImage: image)
                    sample(in: size)
                }
                .frame(width: size.width, height: size.height, alignment: .topLeading)
                .scaleEffect(scale)
                .frame(width: size.width * scale, height: size.height * scale)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if !loader.isLoading {
                Text("No balloon preview").font(.caption).foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .task(id: balloon) { await loader.load([.balloon(balloon.directory)], from: store) }
        .accessibilityHidden(true)
    }

    private func sample(in size: NSSize) -> some View {
        let style = balloon.style
        let right = style.right > 0 ? CGFloat(style.right) : size.width + CGFloat(style.right)
        let bottom = style.bottom > 0 ? CGFloat(style.bottom) : size.height + CGFloat(style.bottom)
        let name = style.fontName?.split(separator: ",").first.map { $0.trimmingCharacters(in: .whitespaces) }
        let height = CGFloat(style.fontHeight)
        return Text(text)
            .font(name.map { .custom($0, fixedSize: height) } ?? .system(size: height))
            .foregroundStyle(Color(red: Double(style.red) / 255, green: Double(style.green) / 255, blue: Double(style.blue) / 255))
            .frame(width: max(1, right - CGFloat(style.left)), height: max(1, bottom - CGFloat(style.top)), alignment: .topLeading)
            .offset(x: CGFloat(style.left), y: CGFloat(style.top))
    }
}
