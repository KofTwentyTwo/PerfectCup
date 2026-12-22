// swift-tools-version: 6.0
// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PackageDescription

let package = Package(
   name: "PerfectCupApple",
   platforms: [.macOS(.v14), .iOS(.v17)],
   products: [
      .library(name: "PerfectCupCore", targets: ["PerfectCupCore"]),
      .library(name: "PerfectCupUI", targets: ["PerfectCupUI"])
   ],
   targets: [
      .target(
         name: "PerfectCupCore",
         path: "Sources/PerfectCupCore"
      ),
      .target(
         name: "PerfectCupUI",
         dependencies: ["PerfectCupCore"],
         path: "Sources/PerfectCupUI"
      ),
      .testTarget(
         name: "PerfectCupCoreTests",
         dependencies: ["PerfectCupCore"],
         path: "Tests/PerfectCupCoreTests"
      )
   ]
)
