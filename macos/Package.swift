// swift-tools-version: 6.0
// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PackageDescription

let package = Package(
   name: "PerfectCupMac",
   platforms: [.macOS(.v14)],
   products: [
      .executable(name: "PerfectCupMac", targets: ["PerfectCupMac"]),
      .executable(name: "perfectcup", targets: ["PerfectCupCli"])
   ],
   dependencies: [
      .package(path: "../apple")
   ],
   targets: [
      .executableTarget(
         name: "PerfectCupMac",
         dependencies: [
            .product(name: "PerfectCupCore", package: "apple"),
            .product(name: "PerfectCupUI", package: "apple")
         ],
         path: "Sources/PerfectCupMac"
      ),
      .target(
         name: "PerfectCupCliCore",
         dependencies: [
            .product(name: "PerfectCupCore", package: "apple")
         ],
         path: "Sources/PerfectCupCliCore"
      ),
      .executableTarget(
         name: "PerfectCupCli",
         dependencies: [
            "PerfectCupCliCore",
            .product(name: "PerfectCupCore", package: "apple")
         ],
         path: "Sources/PerfectCupCli"
      ),
      .testTarget(
         name: "PerfectCupMacTests",
         dependencies: [
            "PerfectCupMac",
            .product(name: "PerfectCupCore", package: "apple")
         ],
         path: "Tests/PerfectCupMacTests"
      ),
      .testTarget(
         name: "PerfectCupCliTests",
         dependencies: [
            "PerfectCupCliCore",
            .product(name: "PerfectCupCore", package: "apple")
         ],
         path: "Tests/PerfectCupCliTests"
      )
   ]
)
