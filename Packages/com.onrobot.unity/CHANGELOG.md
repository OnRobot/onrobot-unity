# Changelog

All notable changes to this package are documented in this file.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the package uses
[Semantic Versioning](https://semver.org/).

## [0.1.0] - 2026-12-13

### Added

- `OnRobotGripper` component: one API (`Open`, `Close`, `MoveTo`, `SetForce`, `Stop`, status and events) for a
  simulated gripper and a real one, switchable at runtime between Simulated and Live mode.
- Live mode: asynchronous Modbus TCP client (`ModbusTcpClient`, function codes 3, 6 and 16) and an RG2/RG6
  backend for the OnRobot Compute Box. Polls status on a background task, reconnects on its own, never writes
  on connect, sends stop before a new target while busy, and refuses moves while a safety circuit is latched.
- Simulated mode: speed-limited finger motion with grip detection on a virtual part, so a digital twin can be
  built before the hardware arrives.
- RG6 model (`OnRobot RG6.prefab`) generated from OnRobot's URDF, posed kinematically from the gripper width by
  `LinkageGripperVisual`. `ParallelGripperVisual` for simple two-finger models.
- `GripperDefinition` assets for the RG6 (verified on hardware) and the RG2 (same protocol, not yet verified).
- Inspector with connection settings, a read-only Test Connection button and a live status readout with
  Open/Close/Stop in Play mode.
- EditMode tests for Modbus framing and RG register encoding/decoding; PlayMode tests against an in-process mock
  Compute Box.
- Gripper Sample: RG6 scene with an on-screen panel to open, close, set width and force, place a test part, and
  switch between Simulated and Live.
