# Gripper Sample

An OnRobot RG6 hanging from a placeholder robot flange above a table, with an on-screen panel.

1. Open `GripperSample.unity` and press **Play**. The gripper starts in **Simulated** mode; no hardware is needed.
2. Press **Close**, **Open**, or set a width and press **Move**. The force slider sets the force used by every command.
3. Press **Place test part (60 mm)**, then **Close**: the fingers stop on the part and *Grip detected* turns to *yes*,
   as on the real gripper.
4. To drive a real RG6: type the Compute Box IP address, press **Connect**. The panel shows the measured width as soon
   as the link is up. Nothing is written to the gripper until you press a command.

## Files

| File | What it is |
|---|---|
| `GripperSample.unity` | The scene. The gripper is the `OnRobot RG6` prefab from the package, with an `OnRobotGripper` component. |
| `Scripts/GripperSampleController.cs` | All calls to the gripper API: start here. |
| `Scripts/SampleUi.cs` | Builds the panel's uGUI widgets in code. Not gripper-specific. |
| `Materials/` | URP Lit materials for the floor, table, flange and test part. |

The scene uses Universal Render Pipeline materials. In a Built-in or HDRP project the materials show pink until
converted.
