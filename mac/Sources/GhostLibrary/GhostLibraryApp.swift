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
            // Never disabled: the menu isn't updated until it's opened, so a shortcut that starts disabled would stay that way.
            CommandGroup(replacing: .newItem) {
                Button("Add…") { model.addContent() }.keyboardShortcut("o")
            }
            CommandGroup(after: .toolbar) {
                Button(model.isSelectionFavorite ? "Remove from Favorites" : "Add to Favorites") {
                    if let ghost = model.selectedGhost { model.toggleFavorite(ghost) }
                }
                .keyboardShortcut("d")
                Button("Reload Library") { Task { await model.reload() } }.keyboardShortcut("r")
            }
        }
    }
}
