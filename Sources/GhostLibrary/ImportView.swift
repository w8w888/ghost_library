import GhostLibraryCore
import SwiftUI

struct ImportView: View {
    @ObservedObject var model: LibraryModel
    @ObservedObject var importer: ImportModel

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            switch importer.phase {
            case .scanning: working("Looking inside…")
            case .review: review
            case .installing: working("Adding…")
            case .finished: finished
            }
        }
        .padding(18)
        .frame(width: 640, height: 540)
        .interactiveDismissDisabled(importer.phase == .installing)
    }

    @ViewBuilder private func working(_ title: String) -> some View {
        Spacer()
        VStack(spacing: 10) {
            ProgressView()
            Text(title).font(.headline)
            Text(importer.progress).font(.callout).foregroundStyle(.secondary).multilineTextAlignment(.center)
                .lineLimit(3).truncationMode(.middle)
        }
        .frame(maxWidth: .infinity)
        Spacer()
        if importer.phase == .scanning {
            HStack { Spacer(); Button("Cancel") { model.importer = nil }.keyboardShortcut(.cancelAction) }
        }
    }

    // MARK: Review

    @ViewBuilder private var review: some View {
        if importer.items.isEmpty {
            ContentUnavailableView {
                Label("Nothing to add", systemImage: "questionmark.folder")
            } description: {
                Text(importer.problems.isEmpty ? "No ghosts, shells, balloons or other content were found."
                    : importer.problems.map { "\($0.name): \($0.reason)" }.joined(separator: "\n"))
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            HStack { Spacer(); Button("Done") { model.importer = nil }.keyboardShortcut(.defaultAction) }
        } else {
            HStack {
                Text("Choose What to Add").font(.headline)
                Spacer()
                Button("Select All") { importer.select(importer.items, true) }
                Button("Select None") { importer.select(importer.items, false) }
            }
            .controlSize(.small)
            List {
                ForEach(types, id: \.self) { type in
                    Section {
                        ForEach(importer.items.filter { $0.type == type }) { ImportRow(importer: importer, item: $0) }
                    } header: {
                        Text(type.pluralLabel)
                    } footer: {
                        if type.runsCode { Text("These run their own code on your Mac. Add only ones you trust.") }
                    }
                }
                if !importer.problems.isEmpty { problems(title: "Couldn’t Be Opened") }
            }
            if importer.canLink {
                VStack(alignment: .leading, spacing: 3) {
                    Picker("Unpacked folders", selection: $importer.links) {
                        Text("Use where they are").tag(true)
                        Text("Copy into Utatane").tag(false)
                    }
                    .pickerStyle(.segmented).fixedSize()
                    Text(importer.links
                        ? "Keep these folders in place. Other ghosts or balloons stored beside them will appear too."
                        : "The originals are left alone and can be deleted afterwards.")
                        .font(.caption).foregroundStyle(.secondary)
                }
            }
            HStack {
                Button("Cancel") { model.importer = nil }.keyboardShortcut(.cancelAction)
                Spacer()
                let count = importer.chosen.count
                Button(count == 1 ? "Add 1 Item" : "Add \(count) Items") { Task { await model.finishImport(importer) } }
                    .keyboardShortcut(.defaultAction).disabled(count == 0)
            }
        }
    }

    private var types: [ContentType] {
        importer.items.map(\.type).reduce(into: []) { if !$0.contains($1) { $0.append($1) } }
    }

    private func problems(title: String) -> some View {
        Section(title) {
            ForEach(importer.problems) { problem in
                VStack(alignment: .leading, spacing: 1) {
                    Text(problem.name).lineLimit(1).truncationMode(.middle).help(problem.name)
                    Text(problem.reason).font(.caption).foregroundStyle(.secondary)
                }
            }
        }
    }

    // MARK: Finished

    @ViewBuilder private var finished: some View {
        let count = importer.added.count
        Label(count == 1 ? "Added 1 item" : "Added \(count) items",
              systemImage: importer.problems.isEmpty ? "checkmark.circle" : "exclamationmark.triangle").font(.headline)
        if count > 0 {
            Text("Utatane finds new content when it opens. If you start a new ghost before then, Ghost Library offers to restart it for you.")
                .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        }
        List {
            if !importer.problems.isEmpty { problems(title: "Couldn’t Be Added") }
            if count > 0 {
                Section("Added") {
                    ForEach(importer.added) { item in
                        HStack { Text(item.name).lineLimit(1); Spacer(); Text(item.type.label).foregroundStyle(.secondary) }
                    }
                }
            }
        }
        HStack { Spacer(); Button("Done") { model.importer = nil }.keyboardShortcut(.defaultAction) }
    }
}

private struct ImportRow: View {
    @ObservedObject var importer: ImportModel
    let item: FoundContent

    var body: some View {
        let isReady = importer.isReady(item)
        HStack(spacing: 10) {
            Toggle("Add \(item.name)", isOn: Binding(
                get: { importer.isSelected(item) }, set: { importer.select([item], $0) }
            ))
            .labelsHidden().disabled(!isReady)
            Group {
                if requests.isEmpty {
                    Image(systemName: item.type.symbol).font(.title2).foregroundStyle(.secondary)
                } else {
                    ImagesPreview(requests: requests, store: importer.previews, isCompact: true)
                }
            }
            .frame(width: 72, height: 54)
            VStack(alignment: .leading, spacing: 1) {
                Text(item.name).lineLimit(1)
                Text(item.source).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle).help(item.source)
                if let note { Text(note).font(.caption).foregroundStyle(.secondary).lineLimit(2) }
            }
            .opacity(isReady || importer.states[item.id] == .needsGhost ? 1 : 0.6)
            Spacer(minLength: 0)
            if item.type.needsGhost, item.problem == nil {
                Button { importer.choosing = item.id } label: {
                    HStack {
                        Text(importer.target(for: item)?.name ?? "Choose a ghost…").lineLimit(1)
                        Spacer(minLength: 4)
                        Image(systemName: "chevron.up.chevron.down").imageScale(.small)
                    }
                    .frame(width: 160)
                }
                .popover(isPresented: Binding(
                    get: { importer.choosing == item.id }, set: { if !$0, importer.choosing == item.id { importer.choosing = nil } }
                ), arrowEdge: .trailing) { GhostChooser(importer: importer, item: item) }
            }
        }
        .padding(.vertical, 2)
    }

    private var requests: [PreviewRequest] {
        switch item.type {
        case .ghost: importer.ghosts[item.id]?.previewRequests ?? []
        case .shell: [.surface(shell: item.directory, scope: 0, id: 0)]
        case .balloon: item.problem == nil ? [.balloon(item.directory)] : []
        default: []
        }
    }

    private var note: String? {
        switch importer.states[item.id] {
        case let .unusable(reason): reason
        case .alreadyInstalled: "Already installed"
        case let .duplicate(other): "Same as the one in \(other)"
        case let .folderTaken(other): "Uses the same folder name as “\(other)”, so only one can be installed"
        case .needsGhost:
            if let name = item.intendedGhost {
                if let count = importer.candidates[item.id]?.count { "Made for “\(name)”, and \(count) of your ghosts fit. Choose one." }
                else { "Made for “\(name)”, which isn’t in your library" }
            } else { "Doesn’t say which ghost it’s for" }
        case .ready where importer.replacedFileCount(item) > 0:
            "Replaces \(importer.replacedFileCount(item)) of this ghost’s own files. Check that it’s for your version."
        case .ready, nil:
            item.bundledBalloons.isEmpty ? nil : "Includes balloon: \(item.bundledBalloons.joined(separator: ", "))"
        }
    }
}

private struct GhostChooser: View {
    @ObservedObject var importer: ImportModel
    let item: FoundContent

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Add “\(item.name)” to").font(.headline).lineLimit(1)
            TextField("Search ghosts", text: $importer.ghostSearch).textFieldStyle(.roundedBorder)
            List(importer.choices(for: item)) { target in
                Button { importer.choose(target: target.id, for: item) } label: {
                    VStack(alignment: .leading, spacing: 0) {
                        Text(target.name).lineLimit(1)
                        Text([target.mainCharacter ?? "", target.directory.lastPathComponent].filter { !$0.isEmpty }.joined(separator: " · "))
                            .font(.caption).foregroundStyle(.secondary).lineLimit(1)
                    }
                    .frame(maxWidth: .infinity, alignment: .leading).contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            }
        }
        .padding(12)
        .frame(width: 300, height: 380)
    }
}

private extension ContentType {
    var pluralLabel: String { self == .package ? label : label + "s" }
    var runsCode: Bool { self == .plugin || self == .calendarPlugin || self == .headline }

    var symbol: String {
        switch self {
        case .ghost: "person.crop.rectangle"
        case .shell: "tshirt"
        case .balloon: "bubble.left"
        case .supplement: "plus.square.on.square"
        case .headline: "newspaper"
        case .calendarSkin, .calendarPlugin: "calendar"
        case .plugin, .package: "puzzlepiece.extension"
        }
    }
}
