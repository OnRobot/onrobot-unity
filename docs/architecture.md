# Architecture

```
            main thread                                      background task (Live)
 ┌────────────────────────────┐   Submit(cmd)    ┌───────────────────────────────────────┐
 │ OnRobotGripper (component) │ ───────────────▶ │ ModbusGripperBackend                  │
 │  Open / Close / MoveTo     │                  │  loop: connect ▸ execute pending cmd  │
 │  clamps, refuses if !ready │ ◀─────────────── │        ▸ read 258..275 ▸ publish      │
 │  events from Update()      │ TryGetStatus()   │  ModbusTcpClient (async, timeouts)    │
 └──────────┬─────────────────┘                  └───────────────────────────────────────┘
            │ SetWidth(mm)                          or SimulatedGripperBackend (ticked on main thread)
            ▼
 GripperVisual (LinkageGripperVisual for the RG6 model)
```

- **One backend at a time.** `Mode` selects `SimulatedGripperBackend` or `ModbusGripperBackend`;
  `LiveBackendFactory` can supply any other `IGripperBackend`.
- **The main thread never waits on the network.** Commands are queued (latest wins); status is a snapshot
  copied under a lock and applied in `Update`, which raises the events.
- **Backends are plain C#** (no Unity API), so they can be unit tested and used outside a scene.
- **The visual follows the status width**, simulated or measured, so in Live mode the model always shows what the
  hardware reports.
