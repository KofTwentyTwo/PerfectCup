// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import Observation

/// Coordinates optimistic target temperature adjustments for a single connected mug session.
/// Rapid `-`/`+` clicks coalesce via debounce into one latest-wins BLE write while Heater Off
/// and preset selections preempt any pending debounce immediately.
@MainActor
@Observable
public final class TargetAdjustmentCoordinator {
   public static let defaultDebounceDuration: Duration = .milliseconds(350)

   public typealias CommitHandler = @MainActor (Double) async -> MugCommandResult
   public typealias SleepHandler = @Sendable (Duration) async throws -> Void

   public private(set) var sessionDeviceId: String = ""
   public private(set) var sessionGeneration: UInt64 = 0
   public private(set) var confirmedTargetCelsius: Double?
   public private(set) var requestedTargetCelsius: Double?
   public private(set) var isCommitting = false
   public private(set) var lastError: String?

   private let commitTarget: CommitHandler
   private let debounceDuration: Duration
   private let sleepHandler: SleepHandler

   private var hasUnsentDebounce = false
   private var debounceTask: Task<Void, Never>?
   private var activeCommitTask: Task<MugCommandResult, Never>?
   private var isInvalidated = false

   public init(
      commitTarget: @escaping CommitHandler,
      debounceDuration: Duration = TargetAdjustmentCoordinator.defaultDebounceDuration,
      sleepHandler: @escaping SleepHandler = { try await Task.sleep(for: $0) }
   ) {
      self.commitTarget = commitTarget
      self.debounceDuration = debounceDuration
      self.sleepHandler = sleepHandler
   }

   /// The target temperature the UI should render right now (pending optimistic target if present, otherwise confirmed).
   public var effectiveTargetCelsius: Double? {
      requestedTargetCelsius ?? confirmedTargetCelsius
   }

   /// True when an optimistic request is awaiting debounce or being written to the mug.
   public var hasPendingChange: Bool {
      requestedTargetCelsius != nil || hasUnsentDebounce || isCommitting
   }

   /// Binds the coordinator to a specific `(deviceId, generation)` session and cancels any work from prior sessions.
   public func resetForSession(deviceId: String, generation: UInt64, confirmedTargetCelsius: Double?) {
      cancelDebounce()
      sessionDeviceId = deviceId
      sessionGeneration = generation
      self.confirmedTargetCelsius = confirmedTargetCelsius
      requestedTargetCelsius = nil
      hasUnsentDebounce = false
      isCommitting = false
      lastError = nil
      activeCommitTask = nil
   }

   /// Clears all session state when disconnected or shutting down.
   public func resetDisconnected() {
      resetForSession(deviceId: "", generation: 0, confirmedTargetCelsius: nil)
   }

   /// Invalidates the coordinator when its owning view tears down.
   public func invalidate() {
      isInvalidated = true
      cancelDebounce()
   }

   /// Updates the confirmed target from mug telemetry without clobbering an active optimistic request.
   public func updateConfirmedTarget(_ confirmed: Double?, deviceId: String, generation: UInt64) {
      guard deviceId == sessionDeviceId && generation == sessionGeneration else { return }
      confirmedTargetCelsius = confirmed
      if let requested = requestedTargetCelsius,
         let confirmed,
         !hasUnsentDebounce,
         !isCommitting,
         abs(requested - confirmed) < 0.001
      {
         requestedTargetCelsius = nil
      }
   }

   /// Queues a debounced relative temperature step (`-1` or `+1`) using the current optimistic target.
   @discardableResult
   public func stepTarget(steps: Int, unit: EmberTemperatureUnit) -> Double? {
      guard !isInvalidated, !sessionDeviceId.isEmpty else { return nil }
      guard let baseline = effectiveTargetCelsius, baseline > 0 else { return nil }
      let next = MugDashboardState.stepTargetCelsius(from: baseline, steps: steps, unit: unit)
      guard abs(next - baseline) >= 0.001 else { return nil }

      lastError = nil
      requestedTargetCelsius = next
      hasUnsentDebounce = true
      scheduleDebounce(deviceId: sessionDeviceId, generation: sessionGeneration)
      return next
   }

   /// Preempts any pending debounce and commits an explicit target (`0` for Heater Off or a preset) immediately.
   @discardableResult
   public func commitImmediateTarget(_ targetCelsius: Double) async -> MugCommandResult {
      guard !isInvalidated, !sessionDeviceId.isEmpty else {
         return .failure("Not connected to an Ember mug.")
      }
      cancelDebounce()
      lastError = nil
      requestedTargetCelsius = targetCelsius
      hasUnsentDebounce = false
      return await ensureCommitLoop(deviceId: sessionDeviceId, generation: sessionGeneration)
   }

   /// Flushes a pending debounced target immediately without duplicating an already in-flight write.
   @discardableResult
   public func flush() async -> MugCommandResult {
      guard !isInvalidated, !sessionDeviceId.isEmpty else {
         return .success(confirmedTargetCelsius: confirmedTargetCelsius)
      }
      if hasUnsentDebounce {
         cancelDebounce()
         hasUnsentDebounce = false
         return await ensureCommitLoop(deviceId: sessionDeviceId, generation: sessionGeneration)
      }
      if let activeCommitTask {
         return await activeCommitTask.value
      }
      return .success(confirmedTargetCelsius: confirmedTargetCelsius)
   }

   private func scheduleDebounce(deviceId: String, generation: UInt64) {
      cancelDebounce()
      let delay = debounceDuration
      let sleep = sleepHandler
      debounceTask = Task { [weak self] in
         do {
            try await sleep(delay)
         } catch {
            return
         }
         guard let self, !Task.isCancelled else { return }
         await self.handleDebounceElapsed(deviceId: deviceId, generation: generation)
      }
   }

   private func handleDebounceElapsed(deviceId: String, generation: UInt64) async {
      guard !isInvalidated,
            hasUnsentDebounce,
            deviceId == sessionDeviceId,
            generation == sessionGeneration
      else {
         return
      }
      debounceTask = nil
      hasUnsentDebounce = false
      _ = await ensureCommitLoop(deviceId: deviceId, generation: generation)
   }

   private func ensureCommitLoop(deviceId: String, generation: UInt64) async -> MugCommandResult {
      if let existing = activeCommitTask {
         return await existing.value
      }
      let task = Task<MugCommandResult, Never> { [weak self] in
         guard let self else { return .failure("Coordinator deallocated.") }
         return await self.runCommitLoop(deviceId: deviceId, generation: generation)
      }
      activeCommitTask = task
      let result = await task.value
      if activeCommitTask == task {
         activeCommitTask = nil
      }
      return result
   }

   private func runCommitLoop(deviceId: String, generation: UInt64) async -> MugCommandResult {
      var lastResult = MugCommandResult.success(confirmedTargetCelsius: confirmedTargetCelsius)
      isCommitting = true
      defer {
         if deviceId == sessionDeviceId && generation == sessionGeneration {
            isCommitting = false
         }
      }

      while !isInvalidated,
            let desired = requestedTargetCelsius,
            !hasUnsentDebounce,
            deviceId == sessionDeviceId,
            generation == sessionGeneration
      {
         lastResult = await commitTarget(desired)
         guard !isInvalidated,
               deviceId == sessionDeviceId,
               generation == sessionGeneration
         else {
            return lastResult
         }

         if !lastResult.SucceededOrConfirmed {
            lastError = lastResult.errorMessage ?? "The mug didn’t accept that change. Try again."
            if let latest = requestedTargetCelsius, abs(latest - desired) < 0.001, !hasUnsentDebounce {
               requestedTargetCelsius = nil
            }
            break
         }

         lastError = nil
         confirmedTargetCelsius = lastResult.confirmedTargetCelsius ?? desired
         if let latest = requestedTargetCelsius, abs(latest - desired) < 0.001, !hasUnsentDebounce {
            requestedTargetCelsius = nil
            break
         }
      }

      return lastResult
   }

   private func cancelDebounce() {
      debounceTask?.cancel()
      debounceTask = nil
   }
}

private extension MugCommandResult {
   var SucceededOrConfirmed: Bool { succeeded }
}
