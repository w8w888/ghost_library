import AppKit
import GhostLibraryCore
import SwiftUI

struct LibraryView: View {
    @ObservedObject var model: LibraryModel

    var body: some View {
        HSplitView {
            grid.frame(minWidth: 380, maxWidth: .infinity, maxHeight: .infinity)
            detail.frame(minWidth: 340, idealWidth: 400, maxWidth: 520, maxHeight: .infinity)
        }
        .frame(minWidth: 760, minHeight: 520)
        .searchable(text: $model.search, prompt: "Search ghosts")
        .toolbar {
            Button("Add", systemImage: "plus") { model.addContent() }
                .help("Add ghosts, shells and balloons from files or folders")
            Button("Folders", systemImage: "folder.badge.gearshape") { model.showsFolders = true }
                .help("Choose where ghosts and balloons are stored")
            Button("Reload", systemImage: "arrow.clockwise") { Task { await model.reload() } }
                .help("Reload the library")
        }
        .task {
            await model.reload()
            // Keep "Running" accurate when ghosts are switched from Utatane itself.
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(3))
                if NSApp.isActive { await model.refreshActive() }
            }
        }
        .alert("Couldn’t complete that", isPresented: Binding(
            get: { model.errorMessage != nil }, set: { if !$0 { model.errorMessage = nil } }
        )) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(model.errorMessage ?? "")
        }
        .alert(restartTitle, isPresented: Binding(
            get: { model.restartRequest != nil }, set: { if !$0 { model.restartRequest = nil } }
        ), presenting: model.restartRequest) { request in
            Button("Restart Utatane") { Task { await model.restartUtatane(with: request.ghost) } }
            Button("Cancel", role: .cancel) {}
        } message: { request in
            Text(request.reason == .newContent
                ? "Utatane only looks for new content when it opens. It will start with “\(request.ghost.name)”, and any other running ghosts will close."
                : "This can happen after a NAR is opened from Finder. Restart Utatane with “\(request.ghost.name)”? Any other running ghosts will close.")
        }
        .sheet(isPresented: $model.showsFolders) { FoldersView(model: model) }
        .sheet(item: $model.importer) { ImportView(model: model, importer: $0) }
        .dropDestination(for: URL.self) { urls, _ in model.startImport(urls) }
    }

    private var restartTitle: String {
        model.restartRequest?.reason == .newContent ? "Restart Utatane to use this?" : "Utatane didn’t switch ghosts"
    }

    private var grid: some View {
        ScrollView {
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 170, maximum: 240), spacing: 14)], spacing: 14) {
                ForEach(model.visibleGhosts) { ghost in
                    GhostCard(
                        ghost: ghost,
                        store: model.previews,
                        isSelected: ghost.id == model.selectedID,
                        isRunning: model.running(ghost) != nil
                    ) { model.selectedID = ghost.id }
                }
            }
            .padding(16)
        }
        .overlay {
            if !model.isLoaded {
                ProgressView()
            } else if model.library.ghosts.isEmpty {
                ContentUnavailableView {
                    Label("No ghosts found", systemImage: "person.crop.rectangle.stack")
                } description: {
                    Text("Add ghosts from NAR, ZIP or other archives, or from a folder. You can also drop them here.")
                } actions: {
                    Button("Add…") { model.addContent() }
                }
            } else if model.visibleGhosts.isEmpty {
                ContentUnavailableView.search(text: model.search)
            }
        }
    }

    @ViewBuilder private var detail: some View {
        if let ghost = model.selectedGhost {
            GhostDetail(model: model, ghost: ghost).id(ghost.id)
        } else {
            ContentUnavailableView("Select a ghost", systemImage: "person.crop.rectangle")
        }
    }
}

private struct GhostCard: View {
    let ghost: LibraryGhost
    let store: PreviewStore
    let isSelected: Bool
    let isRunning: Bool
    let select: () -> Void

    var body: some View {
        Button(action: select) {
            VStack(spacing: 8) {
                ImagesPreview(requests: ghost.previewRequests, store: store).frame(height: 170)
                HStack(spacing: 5) {
                    if isRunning { Circle().fill(.green).frame(width: 7, height: 7) }
                    Text(ghost.name).font(.headline).lineLimit(1)
                }
            }
            .padding(10)
            .frame(maxWidth: .infinity)
            .background(isSelected ? AnyShapeStyle(Color.accentColor.opacity(0.18)) : AnyShapeStyle(.quaternary.opacity(0.4)),
                        in: RoundedRectangle(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(isSelected ? Color.accentColor : .clear, lineWidth: 2))
            .contentShape(RoundedRectangle(cornerRadius: 10))
        }
        .buttonStyle(.plain)
        .accessibilityLabel(isRunning ? "\(ghost.name), running" : ghost.name)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}

private struct GhostDetail: View {
    @ObservedObject var model: LibraryModel
    let ghost: LibraryGhost

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 2) {
                Text(ghost.name).font(.title2.bold()).lineLimit(2)
                Text(subtitle).font(.callout).foregroundStyle(.secondary).lineLimit(2)
            }
            VStack(spacing: 8) {
                if let balloon = model.balloon(for: ghost) {
                    BalloonPreview(balloon: balloon, text: greeting, store: model.previews).frame(height: 150)
                }
                ImagesPreview(requests: ghost.previewRequests, store: model.previews).frame(maxHeight: .infinity)
            }
            .padding(12)
            .background(.quaternary.opacity(0.4), in: RoundedRectangle(cornerRadius: 10))
            balloonPicker
            actions
        }
        .padding(16)
    }

    private var subtitle: String {
        let names = ghost.characters.compactMap(\.name).joined(separator: " & ")
        return [names == ghost.name ? "" : names, ghost.author ?? ""]
            .filter { !$0.isEmpty }.joined(separator: " · ")
    }

    private var greeting: String {
        "Hello, I’m \(ghost.characters.first { $0.scope == 0 }?.name ?? ghost.name).\nこんにちは。"
    }

    @ViewBuilder private var balloonPicker: some View {
        if let standard = model.library.defaultBalloon(for: ghost) {
            VStack(alignment: .leading, spacing: 4) {
                Picker("Balloon", selection: Binding(
                    get: { model.balloon(for: ghost)?.id ?? standard.balloon.id },
                    set: { model.choose(balloonID: $0, for: ghost) }
                )) {
                    ForEach(model.library.balloons) { balloon in
                        Text(balloon.id == standard.balloon.id ? "\(balloon.name) (default)" : balloon.name).tag(balloon.id)
                    }
                }
                if let note = note(for: standard) {
                    Text(note).font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                }
            }
        } else {
            Text("No balloons are installed.").foregroundStyle(.secondary)
        }
    }

    private func note(for standard: DefaultBalloon) -> String? {
        switch standard.reason {
        case .ghost: nil
        case .unspecified: "This ghost doesn’t name a balloon, so Utatane’s fallback is the default."
        case let .missing(name): "This ghost asks for “\(name)”, which isn’t installed, so Utatane’s fallback is the default."
        }
    }

    @ViewBuilder private var actions: some View {
        let running = model.running(ghost)
        let chosen = model.balloon(for: ghost)
        HStack {
            if !model.isUtataneRunning {
                Button("Open Utatane") { model.openUtatane() }.buttonStyle(.borderedProminent)
                Text("Utatane isn’t running.").font(.callout).foregroundStyle(.secondary)
            } else if let running {
                Button("Apply Balloon") { Task { await model.launch(ghost, mode: .switchTo) } }
                    .buttonStyle(.borderedProminent)
                    .disabled(model.launchingID != nil || chosen?.name == running.balloon)
                Text("Running with \(running.balloon)").font(.callout).foregroundStyle(.secondary).lineLimit(1)
            } else {
                Button("Switch to Ghost") { Task { await model.launch(ghost, mode: .switchTo) } }
                    .buttonStyle(.borderedProminent).keyboardShortcut(.defaultAction)
                    .help("Replace the current ghost")
                Button("Call Alongside") { Task { await model.launch(ghost, mode: .call) } }
                    .help("Keep the current ghost and add this one")
            }
            if model.launchingID == ghost.id { ProgressView().controlSize(.small) }
            Spacer(minLength: 0)
        }
        .disabled(model.launchingID != nil || chosen == nil)
    }
}
