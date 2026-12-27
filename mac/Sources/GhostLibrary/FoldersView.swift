import AppKit
import GhostLibraryCore
import SwiftUI

struct FoldersView: View {
    @ObservedObject var model: LibraryModel

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text("Ghost and Balloon Folders").font(.headline)
                Text("Files stay where they are. Utatane uses these folders too, after it restarts.")
                    .font(.callout).foregroundStyle(.secondary)
            }
            List(model.folders) { folder in
                HStack(spacing: 10) {
                    Image(systemName: folder.kind == .ghost ? "person.crop.rectangle.stack" : "bubble.left")
                        .foregroundStyle(.secondary).frame(width: 22)
                    VStack(alignment: .leading, spacing: 1) {
                        Text((folder.directory.path as NSString).abbreviatingWithTildeInPath)
                            .lineLimit(1).truncationMode(.middle).help(folder.directory.path)
                        Text(model.summary(of: folder)).font(.caption).foregroundStyle(.secondary)
                    }
                    Spacer()
                    Button("Show in Finder", systemImage: "arrow.right.circle") {
                        NSWorkspace.shared.activateFileViewerSelecting([folder.directory])
                    }
                    if !folder.isBuiltIn {
                        Button("Remove from Library", systemImage: "minus.circle") { Task { await model.remove(folder) } }
                    }
                }
                .labelStyle(.iconOnly).buttonStyle(.borderless)
                .padding(.vertical, 3)
            }
            .frame(height: 220)
            HStack {
                Button("Add…") { model.showsFolders = false; model.addContent() }
                Spacer()
                Button("Done") { model.showsFolders = false }.keyboardShortcut(.defaultAction)
            }
        }
        .padding(18)
        .frame(width: 560)
    }
}
