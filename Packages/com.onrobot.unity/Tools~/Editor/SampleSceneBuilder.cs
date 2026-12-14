// Development tool used to author the Gripper Sample scene. Not shipped.
using System.IO;
using OnRobot.Grippers;
using OnRobot.Samples;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace OnRobot.DeveloperTools
{
    static class SampleSceneBuilder
    {
        const string k_Folder = "Assets/Samples/OnRobot Grippers/0.1.0/Gripper Sample";
        const string k_ScenePath = k_Folder + "/GripperSample.unity";
        const string k_Prefab = "Packages/com.onrobot.unity/Runtime/Models/RG6/OnRobot RG6.prefab";
        const float k_TableTop = 0.75f;
        const float k_PartWidth = 0.060f;

        [MenuItem("OnRobot/Developer/Rebuild Gripper Sample Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Light and camera.
            var sun = new GameObject("Directional Light", typeof(Light));
            var light = sun.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.GetComponent<Camera>();
            camera.nearClipPlane = 0.01f;
            camera.fieldOfView = 35f;
            camera.clearFlags = CameraClearFlags.Skybox;

            // Floor, table, flange.
            var floor = Primitive(PrimitiveType.Plane, "Floor", null, Vector3.zero, new Vector3(1, 1, 1), Material("Floor", new Color(0.55f, 0.56f, 0.58f), 0f, 0.2f));
            Primitive(PrimitiveType.Cube, "Table", null, new Vector3(0, k_TableTop / 2, 0), new Vector3(0.9f, k_TableTop, 0.6f),
                Material("Table", new Color(0.22f, 0.24f, 0.27f), 0.2f, 0.35f));

            // Gripper pointing down, fingers opening along world X.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_Prefab);
            var gripperGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            gripperGo.transform.rotation = Quaternion.Euler(180f, 90f, 0f);
            var visual = gripperGo.GetComponent<LinkageGripperVisual>();
            visual.SetWidth(k_PartWidth * 1000f);

            // Place it so the pad centres sit 40 mm above the table.
            var leftTip = Find(gripperGo.transform, "left_finger_tip_link");
            var rightTip = Find(gripperGo.transform, "right_finger_tip_link");
            var padCentre = (Bounds(leftTip).center + Bounds(rightTip).center) / 2;
            gripperGo.transform.position += new Vector3(-padCentre.x, k_TableTop + 0.040f - padCentre.y, -padCentre.z);
            padCentre = (Bounds(leftTip).center + Bounds(rightTip).center) / 2;
            visual.SetWidth(visual.MaxVisualWidthMm);

            var flangeY = gripperGo.transform.position.y;
            Primitive(PrimitiveType.Cylinder, "Robot Flange (placeholder)", null, new Vector3(0, flangeY + 0.15f, 0),
                new Vector3(0.063f, 0.15f, 0.063f), Material("Flange", new Color(0.35f, 0.37f, 0.40f), 0.6f, 0.5f));

            // Test part: 60 mm across the fingers, standing on the table.
            var partHeight = padCentre.y + 0.02f - k_TableTop;
            var part = Primitive(PrimitiveType.Cube, "Test Part (60 mm)", null,
                new Vector3(padCentre.x, k_TableTop + partHeight / 2, padCentre.z), new Vector3(k_PartWidth, partHeight, 0.035f),
                Material("TestPart", new Color(0.05f, 0.42f, 0.75f), 0f, 0.5f));
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.SetActive(false);

            // Sample controller.
            var controllerGo = new GameObject("Gripper Sample");
            var controller = controllerGo.AddComponent<GripperSampleController>();
            var so = new SerializedObject(controller);
            so.FindProperty("m_Gripper").objectReferenceValue = gripperGo.GetComponent<OnRobotGripper>();
            so.FindProperty("m_TestPart").objectReferenceValue = part;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Frame: gripper right of centre, panel on the left.
            var target = new Vector3(0, padCentre.y + 0.08f, 0);
            camera.transform.position = target + new Vector3(0.05f, 0.16f, -1.05f);
            camera.transform.LookAt(target + new Vector3(-0.17f, -0.02f, 0));

            Object.DestroyImmediate(floor.GetComponent<Collider>());
            RenderSettings.ambientMode = AmbientMode.Skybox;

            Directory.CreateDirectory(k_Folder);
            EditorSceneManager.SaveScene(scene, k_ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(k_ScenePath, true) };
            Debug.Log($"[Sample builder] saved {k_ScenePath}");
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name == name)
                    return t;
            throw new FileNotFoundException(name);
        }

        static Bounds Bounds(Transform t) => t.GetComponent<Renderer>().bounds;

        static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        static Material Material(string name, Color color, float metallic, float smoothness)
        {
            var folder = k_Folder + "/Materials";
            Directory.CreateDirectory(folder);
            var path = $"{folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
