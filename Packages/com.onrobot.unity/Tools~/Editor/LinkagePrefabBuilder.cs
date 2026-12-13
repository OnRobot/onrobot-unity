// Development tool, not part of the package's compiled code (it lives under Tools~).
// Copy into an Editor folder of a project that references com.onrobot.unity, then run
// OnRobot > Developer > Rebuild RG6 Prefab. See Tools~/README.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OnRobot.Grippers;
using UnityEditor;
using UnityEngine;

namespace OnRobot.DeveloperTools
{
    static class LinkagePrefabBuilder
    {
        const string k_Package = "Packages/com.onrobot.unity";
        const string k_ModelFolder = k_Package + "/Runtime/Models";
        const string k_Rg6Folder = k_ModelFolder + "/RG6";
        const int k_TableSamples = 64;

        [Serializable] class Rig { public string robot; public string root; public string driver; public float driverLower; public float driverUpper; public Link[] links; public JointDef[] joints; }
        [Serializable] class Link { public string name; public string mesh; public float[] color; }
        [Serializable] class JointDef { public string name; public string type; public string parent; public string child; public float[] localPosition; public float[] localRotation; public float[] axis; public float multiplier; }

        // URDF link -> material name. Colours are chosen for the RG6's look, not taken from the URDF.
        static readonly Dictionary<string, string> k_Materials = new Dictionary<string, string>
        {
            { "base_link", "RG6 Metal" },
            { "body_link", "RG6 Body" },
            { "outer_proximal_finger_link", "RG6 Body" },
            { "inner_proximal_finger_link", "RG6 Body" },
            { "finger_base_link", "RG6 Body" },
            { "finger_cover_link", "RG6 Cover" },
            { "fingertip_standard_link", "RG6 Pad" },
        };

        [MenuItem("OnRobot/Developer/Rebuild RG6 Prefab")]
        public static void RebuildRg6()
        {
            var rigPath = Path.GetFullPath(Path.Combine(k_Package, "Tools~/RG6/rig.json"));
            var rig = JsonUtility.FromJson<Rig>(File.ReadAllText(rigPath));

            ConfigureMeshImporters(k_Rg6Folder + "/Meshes");
            var materials = CreateMaterials(k_Rg6Folder + "/Materials");
            var rg6 = CreateDefinition("RG6", 160, 120, 160, true);
            CreateDefinition("RG2", 110, 40, 110, false);

            var root = new GameObject("OnRobot RG6");
            try
            {
                var links = new Dictionary<string, Transform>();
                var linkGo = BuildLink(rig.links.First(l => l.name == rig.root), materials);
                linkGo.transform.SetParent(root.transform, false);
                links[rig.root] = linkGo.transform;

                var joints = new List<LinkageGripperVisual.Joint>();
                var pending = rig.joints.ToList();
                while (pending.Count > 0)
                {
                    var next = pending.FirstOrDefault(j => links.ContainsKey(j.parent));
                    if (next == null)
                        throw new InvalidDataException("joint tree is not connected");
                    pending.Remove(next);

                    var child = BuildLink(rig.links.First(l => l.name == next.child), materials).transform;
                    child.SetParent(links[next.parent], false);
                    child.localPosition = V(next.localPosition);
                    child.localRotation = Q(next.localRotation);
                    links[next.child] = child;

                    if (Mathf.Abs(next.multiplier) > 0)
                    {
                        joints.Add(new LinkageGripperVisual.Joint
                        {
                            Transform = child,
                            RestRotation = child.localRotation,
                            Axis = V(next.axis),
                            Multiplier = next.multiplier,
                        });
                    }
                }

                var visual = root.AddComponent<LinkageGripperVisual>();
                visual.Configure(joints.ToArray(), rig.driverLower, rig.driverUpper, new float[0]);
                var table = MeasureWidthTable(root.transform, visual, links["left_finger_tip_link"], links["right_finger_tip_link"],
                    rig.driverLower, rig.driverUpper);
                visual.Configure(joints.ToArray(), rig.driverLower, rig.driverUpper, table);
                visual.SetDriverAngle(rig.driverUpper);

                var gripper = root.AddComponent<OnRobotGripper>();
                var so = new SerializedObject(gripper);
                so.FindProperty("m_Definition").objectReferenceValue = rg6;
                so.FindProperty("m_Visual").objectReferenceValue = visual;
                so.ApplyModifiedPropertiesWithoutUndo();

                var prefabPath = k_Rg6Folder + "/OnRobot RG6.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"[RG6 builder] saved {prefabPath}: {joints.Count} driven joints, " +
                          $"pad gap {table.Min():0.0}..{table.Max():0.0} mm over driver {rig.driverLower}..{rig.driverUpper} rad");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
        }

        static GameObject BuildLink(Link link, Dictionary<string, Material> materials)
        {
            var go = new GameObject(link.name);
            if (string.IsNullOrEmpty(link.mesh))
                return go;

            var meshPath = $"{k_Rg6Folder}/Meshes/{link.mesh}.obj";
            var mesh = AssetDatabase.LoadAllAssetsAtPath(meshPath).OfType<Mesh>().FirstOrDefault();
            if (mesh == null)
                throw new FileNotFoundException("mesh not imported", meshPath);

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials[k_Materials.TryGetValue(link.mesh, out var m) ? m : "RG6 Body"];
            return go;
        }

        static float[] MeasureWidthTable(Transform root, LinkageGripperVisual visual, Transform leftTip, Transform rightTip,
                                         float lower, float upper)
        {
            Vector3[] Points(Transform t)
            {
                var mesh = t.GetComponent<MeshFilter>().sharedMesh;
                return mesh.vertices.Select(v => root.InverseTransformPoint(t.TransformPoint(v))).ToArray();
            }

            visual.SetDriverAngle((lower + upper) / 2);
            var axis = (Centroid(Points(rightTip)) - Centroid(Points(leftTip))).normalized;

            var table = new float[k_TableSamples];
            for (var i = 0; i < k_TableSamples; ++i)
            {
                visual.SetDriverAngle(Mathf.Lerp(lower, upper, i / (float)(k_TableSamples - 1)));
                var left = Points(leftTip).Max(p => Vector3.Dot(p, axis));
                var right = Points(rightTip).Min(p => Vector3.Dot(p, axis));
                table[i] = (right - left) * 1000f;
            }

            return table;
        }

        static Vector3 Centroid(Vector3[] points) => points.Aggregate(Vector3.zero, (a, p) => a + p) / points.Length;

        static void ConfigureMeshImporters(string folder)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.importNormals = ModelImporterNormals.Calculate;
                importer.normalCalculationMode = ModelImporterNormalCalculationMode.AreaAndAngleWeighted;
                importer.normalSmoothingAngle = 40f;
                importer.importTangents = ModelImporterTangents.None;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.isReadable = false;
                importer.SaveAndReimport();

                var mesh = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().First();
                Debug.Log($"[RG6 builder] {Path.GetFileName(path)}: {mesh.vertexCount} vertices, bounds min {mesh.bounds.min:F4} max {mesh.bounds.max:F4}");
            }
        }

        static Dictionary<string, Material> CreateMaterials(string folder)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader not found; run this in a URP project");

            var specs = new (string name, Color color, float metallic, float smoothness)[]
            {
                ("RG6 Metal", new Color(0.72f, 0.73f, 0.75f), 0.85f, 0.55f),
                ("RG6 Body", new Color(0.88f, 0.89f, 0.90f), 0.0f, 0.45f),
                ("RG6 Cover", new Color(0.33f, 0.35f, 0.38f), 0.0f, 0.35f),
                ("RG6 Pad", new Color(0.09f, 0.09f, 0.10f), 0.0f, 0.15f),
            };

            Directory.CreateDirectory(folder);
            var result = new Dictionary<string, Material>();
            foreach (var spec in specs)
            {
                var path = $"{folder}/{spec.name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, path);
                }

                material.shader = shader;
                material.SetColor("_BaseColor", spec.color);
                material.SetFloat("_Metallic", spec.metallic);
                material.SetFloat("_Smoothness", spec.smoothness);
                EditorUtility.SetDirty(material);
                result[spec.name] = material;
            }

            return result;
        }

        static GripperDefinition CreateDefinition(string name, double width, double force, double speed, bool verified)
        {
            var path = $"{k_ModelFolder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<GripperDefinition>(path);
            if (existing != null)
                return existing;

            var definition = GripperDefinition.Create(name, width, force, speed, verified);
            AssetDatabase.CreateAsset(definition, path);
            return definition;
        }

        static Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);
        static Quaternion Q(float[] q) => new Quaternion(q[0], q[1], q[2], q[3]);
    }
}
