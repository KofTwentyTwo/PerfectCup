// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import PerfectCupCliCore

@main
struct PerfectCupCliMain {
   @MainActor
   static func main() async {
      let app = PerfectCupCliApp()
      let args = Array(CommandLine.arguments.dropFirst())
      let output = await app.run(arguments: args)
      if !output.stdout.isEmpty {
         FileHandle.standardOutput.write(Data(output.stdout.utf8))
      }
      if !output.stderr.isEmpty {
         FileHandle.standardError.write(Data(output.stderr.utf8))
      }
      exit(output.exitCode)
   }
}
