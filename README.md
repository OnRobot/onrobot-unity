# OnRobot Grippers for Unity

Drive OnRobot grippers from [Unity](https://unity.com), or simulate them with the same API, for digital twins,
virtual commissioning, operator training and robotics simulation.

This repository is provided for evaluation purposes.

![The Gripper Sample: an RG6 above a table with the control panel](docs/images/gripper-sample.png)

> **Safety.** Simulation is not a substitute for a validated safety assessment of the real equipment. This
> package moves real hardware in Live mode. Keep people clear of the gripper, follow the OnRobot user manual
> and your site's risk assessment, and keep an emergency stop within reach whenever Live mode is on. The
> simulation does not model force, slip, payload or the real gripper's speed profile.

## Contents

- [What this is, and what it isn't](#what-this-is-and-what-it-isnt)
- [Install](#install)
- [Quick start: the sample in Simulated mode](#quick-start-the-sample-in-simulated-mode)
- [Connecting real hardware](#connecting-real-hardware)
- [API reference](#api-reference)
- [Extending it](#extending-it)
- [Troubleshooting](#troubleshooting)
- [Repository layout](#repository-layout)

## What this is, and what it isn't

**It is** a Unity package, `com.onrobot.unity`, that gives you an `OnRobotGripper` component with two modes:

| Mode | What happens | Needs |
|---|---|---|
| **Simulated** | Commands move a simulated gripper: the fingers travel at a fixed speed and stop with *grip detected* on a virtual part. | Nothing but Unity |
| **Live** | Commands go to a real gripper through the OnRobot Compute Box over Modbus TCP. The 3D model shows the width the gripper measures. | Compute Box on the network, port 502 |

Your code is the same in both modes, so you can build the digital twin and its control logic before the
gripper arrives, then switch to Live.

It also contains a 3D model of the RG6 generated from OnRobot's URDF, a Unity inspector with live status, a
mock Compute Box for automated tests, and a sample scene.

**It is not:**

- a robot arm driver or motion planner. It controls the gripper only; see [Extending it](#extending-it).
- a physics simulation of grasping. Simulated mode models the gripper's commands and states, not contact forces.
- a safety function. See the safety note above.

### Supported grippers

| Gripper | Simulated | Live |
|---|---|---|
| RG6 | Yes, with 3D model | **Verified** on hardware |
| RG2 | Yes (limits only, use your own model) | Same register map as the RG6; **not yet verified on hardware** |
| 2FG7, 3FG15, VG10, VGC10, other OnRobot tools | No | No: they use different Modbus registers. See [Extending it](#extending-it). |

### Supported Unity versions

Unity **6.6** (`6000.6.5f1` or later), Universal Render Pipeline (URP). The package code itself does not depend
on URP; the RG6 materials and the sample scene do. Windows is the tested platform. The code uses only .NET
sockets and should also run on macOS and Linux, but that is untested.

## Install

### 1. Install Unity

1. Install [Unity Hub](https://unity.com/download).
2. In Unity Hub, open **Installs > Install Editor** and install **Unity 6.6** (6000.6.5f1 or a later 6000.6
   patch).
3. Create a project: **Projects > New project > Universal 3D**.

### 2. Add the package from Git

In Unity: **Window > Package Manager > + > Install package from git URL…** and enter:

```
https://github.com/OnRobot/onrobot-unity.git?path=/Packages/com.onrobot.unity#v0.1.0
```

Or add it to your project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.onrobot.unity": "https://github.com/OnRobot/onrobot-unity.git?path=/Packages/com.onrobot.unity#v0.1.0"
  }
}
```

The `#v0.1.0` suffix pins a release tag. Leave it out to follow the default branch. Installing from Git
requires [Git](https://git-scm.com/downloads) on your `PATH`.

To work on the package itself, clone this repository and reference the folder instead:
`"com.onrobot.unity": "file:<path to clone>/Packages/com.onrobot.unity"`.

## Quick start: the sample in Simulated mode

About five minutes, no hardware.

**Option A: open the ready-made sample project.** Clone this repository, then in Unity Hub choose **Add > Add
project from disk** and select `Samples/OnRobotUnitySample`. It opens with the sample scene loaded; press
**Play**.

**Option B: import the sample into your own project.**

1. Install the package (above).
2. **Window > Package Manager**, select **OnRobot Grippers**, open the **Samples** tab, and click **Import** next to
   **Gripper Sample**.
3. In the **Project** window, open `Assets/Samples/OnRobot Grippers/0.1.0/Gripper Sample/GripperSample.unity`.
4. Press **Play** (the ▶ button at the top of the Editor).

Then, in the panel on the left:

1. Press **Close**. The RG6 closes, and *Last motion* shows `Reached`.
2. Press **Place test part (60 mm)**, then **Close**. The fingers stop on the part: *Grip detected* is `yes`,
   *Last motion* is `Gripped`.
3. Move the **Width** slider and press **Move**; set the **Force** slider. Forces are clamped to the gripper's limit
   (120 N for the RG6).

Select the **OnRobot RG6** object in the **Hierarchy** to see the same status in the **Inspector**, with its own
Open, Close, Stop and Move controls.

## Connecting real hardware

### Network

1. Connect the PC running Unity to the Compute Box Ethernet port, directly or through a switch.
2. Find the Compute Box IP address. The Compute Box's IP mode (fixed address or DHCP) is set on the box; see
   the "Compute Box" and "Modbus TCP" sections of your OnRobot user manual. Many installations use the
   address `192.168.1.1`, which is this package's default.
3. Give the PC a fixed address on the same subnet, for example `192.168.1.10`, netmask `255.255.255.0`.
4. Check the connection: `ping 192.168.1.1`. Opening the Compute Box web client in a browser at that address is
   a good second check.

### Firewall and port

Unity opens an **outgoing** TCP connection to port **502** (Modbus TCP) on the Compute Box. Desktop firewalls
normally allow outgoing connections. On managed networks, ask IT to allow TCP 502 from the PC to the Compute Box.
No incoming port needs to be opened.

### The one-connection rule

**The Compute Box accepts one Modbus TCP connection at a time.** While Unity is connected, another Modbus client
(a PLC, a ROS driver, a second Unity instance, the inspector's Test Connection) cannot connect, and the other
way round. When the Compute Box accepts the TCP connection but drops it within a second, the error message
points to this as the likely cause.

### Settings

On the `OnRobotGripper` component, under **Compute Box (Live mode)**:

| Setting | Default | Meaning |
|---|---|---|
| Host | `192.168.1.1` | Compute Box IP address |
| Port | `502` | Modbus TCP port |
| Unit Id | `65` | Modbus device address of an RG mounted on the Quick Changer. See the manual for other mountings. |
| Timeout Milliseconds | `500` | Upper bound on connecting and on each request |
| Poll Rate Hz | `50` | How often the gripper status is read |
| Reconnect Seconds | `1` | Wait between reconnection attempts |
| Use Fingertip Offset | on | Widths between the fingertips, using the fingertip offset configured on the Compute Box. Off: between the aluminium fingers. |
| Width Tolerance Mm | `2` | A motion that ends within this distance of its target is `Reached` |

Before entering Play mode, press **Test Connection** in the inspector. It connects, reads the status once and
shows the width, fingertip offset and safety state. **It writes nothing.**

### What Live mode does on the wire

- **On connect: nothing is written.** The gripper does not move when Unity connects or reconnects. The model
  jumps to the measured width.
- **A move** writes target force and width (registers 0 and 1) in one request, then the grip command (register 2:
  `16` with fingertip offset, `1` without).
- **A new target while the gripper is moving** is sent as stop (`8`), wait until not busy, then the new target,
  because the gripper ignores a grip command while busy.
- **While a safety circuit is latched** moves are refused (`Rejected`) and the status says so. Power-cycle the
  tool to clear it.
- **Commands while not connected** are refused (the methods return `false`), so the model never shows a motion
  the real gripper did not make.
- The fingertip offset register (1031) is **never written**. Configure the offset on the Compute Box.

The full register map is in [docs/register-map.md](docs/register-map.md).

### In the sample

Type the IP address in the panel, press **Connect**. *link* goes from `Connecting` to `Connected` and the width
shows the real gripper. Then use Open, Close and Move as in Simulated mode.

## API reference

Namespace `OnRobot.Grippers`, assembly `OnRobot.Unity`. Widths are in **millimetres**, forces in **newtons**,
as in OnRobot's documentation. Every member is documented with XML comments, so your IDE shows the details.

### `OnRobotGripper` (component)

Add it to a GameObject, or use the `OnRobot RG6` prefab
(`Packages/OnRobot Grippers/Runtime/Models/RG6/OnRobot RG6.prefab`), which comes with it already set up. Use it
from the main thread only.

**Commands.** Each returns `false` when refused (not ready, NaN input). The reason is logged.

| Member | Description |
|---|---|
| `bool Open(double? forceN = null)` | Open to the maximum width. |
| `bool Close(double? forceN = null)` | Close to 0 mm. The fingers stop with a grip on an object in their way. |
| `bool MoveTo(double widthMm, double? forceN = null)` | Move to a width. Width and force are clamped to the limits, and each clamp is logged. |
| `void SetForce(double forceN)` | Set `DefaultForceN`, used when a command gives no force. |
| `void Stop()` | Stop the current motion. |
| `void Reconnect()` | Restart the connection, or the simulation, with the current settings. |

**State**

| Member | Description |
|---|---|
| `GripperMode Mode { get; set; }` | `Simulated` or `Live`. Setting it restarts the connection. |
| `GripperDefinition Definition { get; set; }` | Model limits. RG6 when none is assigned. |
| `ModbusConnectionSettings Connection` | Live mode settings (see the table above). Call `Reconnect()` after changing them. |
| `GripperStatus Status` | Latest snapshot (below). |
| `GripperConnectionState ConnectionState` | `Disconnected`, `Simulated`, `Connecting`, `Connected`, `Reconnecting`. |
| `bool IsReady` | Commands are accepted: Simulated, or Live and connected. |
| `double WidthMm` | Current width, NaN when unknown. |
| `bool IsBusy`, `bool GripDetected` | As reported by the gripper or the simulation. |
| `double MinWidthMm`, `MaxWidthMm`, `MaxForceN` | Command limits. `MaxWidthMm` shrinks by the fingertip offset in Live mode. |
| `double DefaultForceN { get; set; }` | Force used when none is given. |
| `double SimulatedObjectWidthMm { get; set; }` | Simulated mode: width of a virtual part between the fingers, or NaN. |
| `GripperVisual Visual { get; set; }` | Model posed from the width. |
| `Func<OnRobotGripper, IGripperBackend> LiveBackendFactory { get; set; }` | Replace the built-in Modbus backend in Live mode. |

**Events** (raised on the main thread, from `Update`)

| Event | When |
|---|---|
| `StatusChanged(OnRobotGripper)` | Any status change |
| `ConnectionStateChanged(OnRobotGripper, GripperConnectionState)` | Connected, lost, reconnecting… |
| `MotionFinished(OnRobotGripper, GripperMotionResult)` | A motion ended: `Reached`, `Gripped`, `StoppedShort`, `Stopped`, `Rejected` or `Failed` |

**Example:** pick when a part arrives.

```csharp
using OnRobot.Grippers;
using UnityEngine;

public class PickOnArrival : MonoBehaviour
{
    [SerializeField] OnRobotGripper m_Gripper;

    void OnEnable() => m_Gripper.MotionFinished += OnMotionFinished;
    void OnDisable() => m_Gripper.MotionFinished -= OnMotionFinished;

    public void PartArrived() => m_Gripper.Close(forceN: 40);

    void OnMotionFinished(OnRobotGripper gripper, GripperMotionResult result)
    {
        if (result == GripperMotionResult.Gripped)
            Debug.Log($"Holding a part {gripper.WidthMm:0.0} mm wide");
        else if (result == GripperMotionResult.Reached && gripper.Status.TargetWidthMm == 0)
            Debug.LogWarning("Closed without a part");
    }
}
```

### `GripperStatus` (struct)

`Connection`, `HasWidth`, `WidthMm`, `MaxWidthMm`, `FingertipOffsetMm`, `IsBusy`, `GripDetected`, `SafetyFault`
(a safety switch is pushed or a circuit tripped), `SafetyLatched` (motion blocked until the tool is power-cycled),
`TargetWidthMm`, `TargetForceN`, `LastMotion`, `FinishedMotions` (a counter), `Message`, `Error`.

### Lower-level building blocks

| Type | Use it to |
|---|---|
| `GripperDefinition` (ScriptableObject) | Describe a gripper's limits: max width, max force, simulated speed. **Assets > Create > OnRobot > Gripper Definition**. |
| `OnRobot.Modbus.ModbusTcpClient` | Talk Modbus TCP yourself: `ConnectAsync`, `ReadHoldingRegistersAsync`, `WriteSingleRegisterAsync`, `WriteMultipleRegistersAsync`. Async, with a timeout on every call, no Unity dependencies. |
| `RgRegisters`, `RgProtocol`, `RgStatusBlock` | RG register addresses, encoding (`EncodeTarget`) and decoding (`DecodeStatusBlock`). |
| `IGripperBackend` | Implement another transport or protocol (`Start`, `Submit`, `Tick`, `TryGetStatus`). |
| `SimulatedGripperBackend`, `ModbusGripperBackend` | The two built-in backends, usable without the component (for example in a console tool or a test). |
| `GripperVisual`, `LinkageGripperVisual`, `ParallelGripperVisual` | Pose a 3D model from a width. |

## Extending it

### Another gripper with the RG register map

Create a `GripperDefinition` with its limits, assign it to the `OnRobotGripper`, and give it a model:

- a simple model: two finger transforms and a `ParallelGripperVisual`, which slides them apart by the width;
- a linkage model from a URDF: see `Packages/com.onrobot.unity/Tools~/README.md`, the pipeline used for the RG6.

### A gripper with a different protocol (2FG7, 3FG15, VG10…)

Implement `IGripperBackend` with `ModbusTcpClient` and that gripper's register map from its OnRobot manual. Use
`ModbusGripperBackend` as a template: it shows the background polling loop, reconnection and status publishing.
Then plug it in:

```csharp
gripper.LiveBackendFactory = g => new My2FG7Backend(g.Connection);
gripper.Mode = GripperMode.Live;
```

Add tests against a copy of `Tests/Runtime/MockModbusServer.cs` adapted to the new register map. That way you
can develop without the hardware on your desk.

### Mounting it on a robot arm

Make the gripper a child of the robot's tool flange transform (often a link called `tool0` or `flange`). Move it
so the gripper's base sits on the flange face. In the RG6 prefab, the gripper's mounting face is at the prefab
origin and the fingers point along +Y.

To make a gripped part follow the gripper in a simulation, parent the part to the gripper (or attach it with a
joint) when `MotionFinished` reports `Gripped`, and release it when the gripper opens.

### Where this fits in a digital twin

Pointers, not tutorials:

- **Robot models:** import the arm's URDF with the
  [URDF Importer](https://github.com/Unity-Technologies/URDF-Importer) from Unity Robotics. Robot makers and
  OnRobot publish URDFs and CAD files for their products.
- **ROS / ROS 2:** [ROS-TCP-Connector](https://github.com/Unity-Technologies/ROS-TCP-Connector) and the
  [Unity Robotics Hub](https://github.com/Unity-Technologies/Unity-Robotics-Hub) connect Unity to ROS. Note the
  one-connection rule if a ROS gripper driver also talks to the Compute Box.
- **Factory and cell CAD:** [Unity Industry](https://unity.com/products/unity-industry) and its Asset Transformer
  (formerly Pixyz) import STEP, JT, CATIA, SolidWorks and other CAD formats with tessellation and optimisation.
- **Virtual commissioning:** run your PLC or robot program against the twin in Simulated mode first, then
  switch to Live mode on the same scene.

## Troubleshooting

Enable **Log Events** on the `OnRobotGripper` (on by default) and watch the **Console** window
(**Window > General > Console**).

### "cannot connect … refused" or "no answer within 500 ms"

- `ping` the Compute Box. If that fails: cable, IP address, subnet mask. The PC and the box must be on the same
  subnet.
- Check Host and Port on the component. Use **Test Connection** in the inspector (outside Play mode).
- Another Modbus client may hold the one allowed connection: a PLC, a ROS driver, another Unity Editor or built
  application, or a Test Connection still open in another project. Stop it and press **Connect** again.
- On Windows, a refused connection can show as a timeout, because Windows retries it for about two seconds.

### Connected, then "connection lost" / `Reconnecting`

- A loose cable or a switch that powers down ports. The package retries every `Reconnect Seconds` and does not
  move the gripper on reconnect.
- Timeouts on a busy or wireless network: raise **Timeout Milliseconds** to 1000 to 2000.
- Errors like `function 3: device answered illegal data address` or `… gateway target failed to respond` are
  Modbus exception responses from the Compute Box. They usually mean a wrong **Unit Id**, or no gripper at that
  address. An RG on the Quick Changer is unit 65.

### Width or force values look wrong

- **Off by about twice the fingertip size**: **Use Fingertip Offset** does not match how you measure. On: between
  the fingertips, using the offset configured on the Compute Box. Off: between the aluminium fingers.
- **The model stops at 143.7 mm while the gripper reports more.** That is the widest pose of the RG6 model's
  standard fingertips. The status shows the real value; only the visual is clamped.
- **Values about 10× off**: registers are in 1/10 mm and 1/10 N. Use `RgProtocol` to convert if you read registers
  yourself.
- **Force has no visible effect in Simulated mode.** That is expected: the simulation records the force but does
  not model it.

### Commands return `false` / "refused"

- Live mode and not connected: wait for `Connected` (`IsReady` is true).
- `Rejected: safety circuit active`: a safety switch tripped. Power-cycle the tool.

### Sample shows pink materials

The project does not use URP. Use a **Universal 3D** project, or convert the materials to your render pipeline.

## Repository layout

```
/
├── README.md                          this file
├── LICENSE
├── Packages/com.onrobot.unity/        the Unity package
│   ├── Runtime/                       OnRobot.Unity assembly: Modbus client, gripper API, visuals, RG6 model
│   ├── Editor/                        OnRobot.Unity.Editor assembly: inspector
│   ├── Tests/Editor/                  EditMode tests: Modbus framing, RG encoding, simulation
│   ├── Tests/Runtime/                 PlayMode tests against MockModbusServer
│   ├── Samples~/GripperSample/        sample scene (imported through the Package Manager)
│   └── Tools~/                        RG6 model and sample scene generators (development only)
├── Samples/OnRobotUnitySample/        URP project using the package from ../../Packages, sample pre-imported
└── docs/                              register map, architecture, images
```

### Running the tests

Open `Samples/OnRobotUnitySample`, then **Window > General > Test Runner**. Run **EditMode** and **PlayMode**.
The sample project lists the package as `testables`, so its tests appear there. No hardware is needed: the
PlayMode tests start a mock Compute Box on `127.0.0.1`.

From the command line, with the project closed, using the [Unity CLI](https://docs.unity.com/en-us/unity-cli/use-unity-cli):

```
unity test Samples/OnRobotUnitySample --mode EditMode
unity test Samples/OnRobotUnitySample --mode PlayMode
```

## License

BSD 3-Clause. See [LICENSE](LICENSE). The package carries the same text in
[`Packages/com.onrobot.unity/LICENSE.md`](Packages/com.onrobot.unity/LICENSE.md).
