#!/usr/bin/env python3
"""Convert a gripper URDF and its binary STL meshes into Unity-ready assets.

Writes one Wavefront OBJ per mesh plus ``rig.json``, which describes the link tree,
joint axes and mimic multipliers in Unity coordinates. ``LinkagePrefabBuilder.cs``
(next to this script) reads both inside the Unity Editor to build a prefab
driven by ``OnRobot.Grippers.LinkageGripperVisual``.

Coordinate conversion (ROS FLU, right-handed, Z up -> Unity, left-handed, Y up):
    position  (x, y, z)          -> (-y, z, x)
    rotation  quaternion (x,y,z,w) -> (-y, z, x, -w)
    a rotation of +theta about ROS axis a is a rotation of -theta about the
    converted axis in Unity.

Unity's OBJ importer mirrors X on import, so vertices are written as (y, z, x);
after import they land at (-y, z, x). The importer also reverses the face order
when it mirrors, so faces are written in the STL's own (outward) winding.

Usage:
    python urdf_to_unity.py <robot.urdf> <mesh_dir> <out_dir> [--driver finger_joint]

Standard library only.
"""
import argparse
import json
import math
import os
import struct
import xml.etree.ElementTree as ET


def ros_to_unity_vec(v):
    x, y, z = v
    return [-y, z, x]


def rpy_to_quat(r, p, y):
    # URDF rpy: fixed-axis roll about X, then pitch about Y, then yaw about Z: R = Rz * Ry * Rx.
    cr, sr = math.cos(r / 2), math.sin(r / 2)
    cp, sp = math.cos(p / 2), math.sin(p / 2)
    cy, sy = math.cos(y / 2), math.sin(y / 2)
    return [
        sr * cp * cy - cr * sp * sy,
        cr * sp * cy + sr * cp * sy,
        cr * cp * sy - sr * sp * cy,
        cr * cp * cy + sr * sp * sy,
    ]


def ros_to_unity_quat(q):
    x, y, z, w = q
    return [-y, z, x, -w]


def floats(text, default):
    return [float(t) for t in text.split()] if text else list(default)


def read_stl(path):
    data = open(path, "rb").read()
    count = struct.unpack_from("<I", data, 80)[0]
    if 84 + 50 * count != len(data):
        raise ValueError(f"{path}: only binary STL is supported")
    tris = []
    for i in range(count):
        o = 84 + 50 * i + 12
        tris.append([struct.unpack_from("<3f", data, o + 12 * k) for k in range(3)])
    return tris


def write_obj(tris, path, name):
    index = {}
    verts = []
    faces = []
    for tri in tris:
        face = []
        for v in tri:
            key = (round(v[0], 6), round(v[1], 6), round(v[2], 6))
            if key not in index:
                index[key] = len(verts) + 1
                verts.append(key)
            face.append(index[key])
        if len(set(face)) == 3:
            faces.append(face)
    with open(path, "w", newline="\n") as f:
        f.write(f"# {name}: converted from URDF STL by urdf_to_unity.py\n")
        f.write(f"o {name}\n")
        for x, y, z in verts:
            # ROS (x, y, z) written as (y, z, x); Unity's importer mirrors X -> (-y, z, x).
            f.write(f"v {y:.6f} {z:.6f} {x:.6f}\n")
        for a, b, c in faces:
            # (y, z, x) is a rotation of (x, y, z), so the STL winding still points outward here.
            # Unity's importer reverses the face order when it mirrors X, so keep it as it is.
            f.write(f"f {a} {b} {c}\n")
    return len(verts), len(faces)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("urdf")
    ap.add_argument("mesh_dir")
    ap.add_argument("out_dir")
    ap.add_argument("--driver", default="finger_joint", help="joint every mimic joint follows")
    args = ap.parse_args()

    root = ET.parse(args.urdf).getroot()
    os.makedirs(args.out_dir, exist_ok=True)

    links = {}
    meshes_written = {}
    for link in root.findall("link"):
        name = link.get("name")
        entry = {"name": name, "mesh": None, "color": [0.75, 0.75, 0.75, 1.0]}
        visual = link.find("visual")
        if visual is not None:
            origin = visual.find("origin")
            if origin is not None and any(floats(origin.get("xyz"), [0, 0, 0]) + floats(origin.get("rpy"), [0, 0, 0])):
                raise ValueError(f"{name}: non-zero visual origins are not supported")
            mesh = visual.find("geometry/mesh")
            if mesh is not None:
                stem = os.path.splitext(os.path.basename(mesh.get("filename")))[0]
                if stem not in meshes_written:
                    src = next(
                        os.path.join(args.mesh_dir, f) for f in os.listdir(args.mesh_dir)
                        if os.path.splitext(f)[0] == stem and f.lower().endswith(".stl"))
                    v, t = write_obj(read_stl(src), os.path.join(args.out_dir, stem + ".obj"), stem)
                    meshes_written[stem] = (v, t)
                    print(f"  {stem}.obj: {v} vertices, {t} triangles")
                entry["mesh"] = stem
            color = visual.find("material/color")
            if color is not None:
                entry["color"] = floats(color.get("rgba"), [1, 1, 1, 1])
        links[name] = entry

    joints = []
    children = set()
    for joint in root.findall("joint"):
        origin = joint.find("origin")
        xyz = floats(origin.get("xyz") if origin is not None else None, [0, 0, 0])
        rpy = floats(origin.get("rpy") if origin is not None else None, [0, 0, 0])
        axis_el = joint.find("axis")
        axis = floats(axis_el.get("xyz") if axis_el is not None else None, [1, 0, 0])
        mimic = joint.find("mimic")
        limit = joint.find("limit")
        name = joint.get("name")
        jtype = joint.get("type")
        child = joint.find("child").get("link")
        children.add(child)
        multiplier = 0.0
        if name == args.driver:
            multiplier = 1.0
        elif mimic is not None:
            if mimic.get("joint") != args.driver:
                raise ValueError(f"{name}: mimics {mimic.get('joint')}, only {args.driver} is supported")
            if float(mimic.get("offset", "0")) != 0.0:
                raise ValueError(f"{name}: mimic offsets are not supported")
            multiplier = float(mimic.get("multiplier", "1"))
        joints.append({
            "name": name,
            "type": jtype,
            "parent": joint.find("parent").get("link"),
            "child": child,
            "localPosition": ros_to_unity_vec(xyz),
            "localRotation": ros_to_unity_quat(rpy_to_quat(*rpy)),
            "axis": ros_to_unity_vec(axis),
            "multiplier": multiplier if jtype in ("revolute", "continuous") else 0.0,
            "lower": float(limit.get("lower", "0")) if limit is not None else 0.0,
            "upper": float(limit.get("upper", "0")) if limit is not None else 0.0,
        })

    roots = [n for n in links if n not in children]
    if len(roots) != 1:
        raise ValueError(f"expected one root link, found {roots}")
    driver = next((j for j in joints if j["name"] == args.driver), None)
    if driver is None:
        raise ValueError(f"driver joint {args.driver} not found")

    rig = {
        "robot": root.get("name"),
        "root": roots[0],
        "driver": args.driver,
        "driverLower": driver["lower"],
        "driverUpper": driver["upper"],
        "links": list(links.values()),
        "joints": joints,
    }
    with open(os.path.join(args.out_dir, "rig.json"), "w", newline="\n") as f:
        json.dump(rig, f, indent=2)
    print(f"rig.json: {len(links)} links, {len(joints)} joints, driver {args.driver} "
          f"[{driver['lower']}, {driver['upper']}] rad")


if __name__ == "__main__":
    main()
