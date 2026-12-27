// swift-tools-version: 6.2

import PackageDescription

// Kept apart from the app so its tests do not compile Utatane's whole UI module.
let package = Package(
    name: "GhostPreviewRenderer",
    platforms: [.macOS(.v14)],
    dependencies: [.package(name: "UtataneKit", path: "../.vendor/utatane/packages")],
    targets: [
        .executableTarget(name: "GhostPreviewRenderer", dependencies: [
            .product(name: "UtatanePlatformMacOS", package: "UtataneKit"),
            .product(name: "UtataneShell", package: "UtataneKit"),
            .product(name: "UtataneBalloon", package: "UtataneKit")
        ])
    ]
)
