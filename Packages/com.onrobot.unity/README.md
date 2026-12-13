# OnRobot Grippers for Unity (`com.onrobot.unity`)

Connect Unity to OnRobot grippers over Modbus TCP through the OnRobot Compute Box, or simulate them with the
same API.

- **Simulated** mode: build and test a digital twin with no hardware.
- **Live** mode: drive a real RG6 (RG2 untested) and mirror its measured width on the 3D model.

Full documentation (install, quick start, hardware setup, API reference, troubleshooting) is in the
[repository README](../../README.md).

```csharp
using OnRobot.Grippers;

var gripper = GetComponent<OnRobotGripper>();
gripper.MoveTo(widthMm: 60, forceN: 40);
gripper.MotionFinished += (g, result) => Debug.Log($"{result} at {g.WidthMm:0.0} mm");
```

Samples: **Window > Package Manager > OnRobot Grippers > Samples > Gripper Sample > Import**.
