# Development tools

Not part of the package's compiled code: the `~` suffix makes Unity ignore this folder.

| File | Purpose |
|---|---|
| `urdf_to_unity.py` | Converts a gripper URDF and its binary STL meshes into OBJ files (Unity coordinates) and `rig.json` (link tree, joint axes, mimic multipliers). Python 3, standard library only. |
| `RG6/rig.json` | Output of the script for the RG6; input of the prefab builder. |
| `Editor/LinkagePrefabBuilder.cs` | Builds `Runtime/Models/RG6/OnRobot RG6.prefab` from the OBJs and `rig.json`, measures the width table off the fingertip meshes, creates the materials and the RG2/RG6 `GripperDefinition` assets. |
| `Editor/SampleSceneBuilder.cs` | Builds the Gripper Sample scene. |

## Regenerating the RG6 model

1. Get the RG6 URDF and STL meshes from OnRobot.
2. Convert:

   ```
   python urdf_to_unity.py onrobot_rg6.urdf <mesh folder> ../Runtime/Models/RG6/Meshes
   mv ../Runtime/Models/RG6/Meshes/rig.json RG6/rig.json
   ```

3. In a URP project that references this package from a local folder (`file:` path, so the package is
   writable), copy `Editor/LinkagePrefabBuilder.cs` into an `Assets/.../Editor` folder and run
   **OnRobot > Developer > Rebuild RG6 Prefab**. The Console reports each mesh's bounds and the measured width
   range.
4. Delete the copied script.

## Adding another linkage gripper

The script handles any URDF whose moving joints all mimic one driver joint with no offset, which is how OnRobot
describes the RG2 and RG6. Copy `LinkagePrefabBuilder.cs`, change the paths, material map and fingertip link
names, and give the new prefab a `GripperDefinition` with that gripper's limits.

Conversion details: ROS (x, y, z) becomes Unity (-y, z, x); a rotation of +θ about a ROS axis becomes -θ about the
converted axis. Unity's OBJ importer mirrors X without changing the face order, so the script writes vertices as
(y, z, x) and reverses the winding.
