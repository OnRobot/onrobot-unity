# Third Party Notices

This package contains no third-party code or libraries. The Modbus TCP client is implemented in the package
on top of the .NET base class library.

## Assets

| Asset | Source | License |
|---|---|---|
| RG6 meshes (`Runtime/Models/RG6/Meshes/*.obj`) and the joint layout of `OnRobot RG6.prefab` | Converted from OnRobot's RG6 URDF description and STL meshes with `Tools~/urdf_to_unity.py` | OnRobot (see `LICENSE.md`) |

## Development tools (not compiled into projects)

`Tools~/` contains a Python script (standard library only) and Unity Editor scripts used to regenerate the RG6
model and the sample scene. They are covered by the package license.
