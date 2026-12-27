import AppKit
import SwiftUI

final class AppDelegate: NSObject, NSApplicationDelegate {
    func applicationShouldTerminateAfterLastWindowClosed(_: NSApplication) -> Bool { true }
}

@main
struct GhostLibraryApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @StateObject private var model = LibraryModel()

    var body: some Scene {
        Window("Ghost Library", id: "library") {
            LibraryView(model: model)
        }
        .defaultSize(width: 980, height: 680)
        .commands {
            CommandGroup(replacing: .newItem) {
                Button("Add…") { model.addContent() }.keyboardShortcut("o").disabled(!model.isLoaded || model.importer != nil)
            }
            CommandGroup(after: .toolbar) {
                Button(model.isSelectionFavorite ? "Remove from Favorites" : "Add to Favorites") {
                    if let ghost = model.selectedGhost { model.toggleFavorite(ghost) }
                }
                .keyboardShortcut("d").disabled(model.selectedGhost == nil)
                Button("Reload Library") { Task { await model.reload() } }.keyboardShortcut("r")
            }
        }
    }
}
