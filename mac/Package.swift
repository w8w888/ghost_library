// swift-tools-version: 6.2

import PackageDescription

// build.sh checks out the pinned Utatane source into .vendor/utatane.
let kit = "UtataneKit"
let package = Package(
    name: "GhostLibrary",
    platforms: [.macOS(.v14)],
    dependencies: [.package(name: kit, path: ".vendor/utatane/packages")],
    targets: [
        .target(name: "GhostLibraryCore", dependencies: [
            .product(name: "UtataneCore", package: kit),
            .product(name: "UtataneBalloon", package: kit),
            .product(name: "UtataneContent", package: kit),
            .product(name: "UtataneGhostKit", package: kit)
        ]),
        .executableTarget(name: "GhostLibrary", dependencies: ["GhostLibraryCore"]),
        .testTarget(name: "GhostLibraryCoreTests", dependencies: ["GhostLibraryCore"])
    ]
)
