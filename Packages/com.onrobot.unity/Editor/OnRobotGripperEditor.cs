using System;
using System.Threading;
using System.Threading.Tasks;
using OnRobot.Grippers;
using OnRobot.Modbus;
using UnityEditor;
using UnityEngine;

namespace OnRobot.Editor
{
    /// <summary>
    /// Inspector for <see cref="OnRobotGripper"/>: connection settings, a read-only connection
    /// test, and a live status readout with Open, Close and Stop buttons in Play mode.
    /// </summary>
    [CustomEditor(typeof(OnRobotGripper))]
    public class OnRobotGripperEditor : UnityEditor.Editor
    {
        SerializedProperty m_Definition;
        SerializedProperty m_Mode;
        SerializedProperty m_Connection;
        SerializedProperty m_DefaultForceN;
        SerializedProperty m_SimulatedStartWidthMm;
        SerializedProperty m_Visual;
        SerializedProperty m_LogEvents;

        Task<string> m_Test;
        string m_TestResult;
        MessageType m_TestResultType;
        double m_TargetWidthMm = 80.0;

        void OnEnable()
        {
            m_Definition = serializedObject.FindProperty("m_Definition");
            m_Mode = serializedObject.FindProperty("m_Mode");
            m_Connection = serializedObject.FindProperty("m_Connection");
            m_DefaultForceN = serializedObject.FindProperty("m_DefaultForceN");
            m_SimulatedStartWidthMm = serializedObject.FindProperty("m_SimulatedStartWidthMm");
            m_Visual = serializedObject.FindProperty("m_Visual");
            m_LogEvents = serializedObject.FindProperty("m_LogEvents");
        }

        /// <inheritdoc/>
        public override bool RequiresConstantRepaint() => Application.isPlaying || m_Test != null;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var gripper = (OnRobotGripper)target;
            serializedObject.Update();

            EditorGUILayout.PropertyField(m_Definition);
            if (Application.isPlaying)
            {
                // Through the property, so the running connection restarts in the new mode.
                var mode = (GripperMode)EditorGUILayout.EnumPopup(m_Mode.displayName, gripper.Mode);
                if (mode != gripper.Mode)
                {
                    gripper.Mode = mode;
                    serializedObject.Update();
                }
            }
            else
            {
                EditorGUILayout.PropertyField(m_Mode);
            }

            EditorGUILayout.PropertyField(m_DefaultForceN, new GUIContent("Default Force (N)"));
            EditorGUILayout.PropertyField(m_Visual);

            if ((GripperMode)m_Mode.enumValueIndex == GripperMode.Simulated)
            {
                EditorGUILayout.PropertyField(m_SimulatedStartWidthMm, new GUIContent("Start Width (mm)"));
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(m_Connection, new GUIContent("Compute Box (Live mode)"), true);
            DrawConnectionTest();

            EditorGUILayout.PropertyField(m_LogEvents);

            serializedObject.ApplyModifiedProperties();

            if (Application.isPlaying)
                DrawLiveStatus(gripper);
            else
                EditorGUILayout.HelpBox("Enter Play mode to see the live status and send commands.", MessageType.None);
        }

        void DrawConnectionTest()
        {
            using (new EditorGUI.DisabledScope(m_Test != null || Application.isPlaying))
            {
                if (GUILayout.Button(new GUIContent("Test Connection",
                        "Connects to the Compute Box and reads the gripper status once. Read-only: nothing is written. " +
                        "Unavailable in Play mode, because the Compute Box accepts one Modbus connection.")))
                {
                    var settings = ((OnRobotGripper)target).Connection.Clone();
                    m_TestResult = null;
                    m_Test = TestConnectionAsync(settings);
                }
            }

            if (m_Test != null && m_Test.IsCompleted)
            {
                if (m_Test.Status == TaskStatus.RanToCompletion)
                {
                    m_TestResult = m_Test.Result;
                    m_TestResultType = MessageType.Info;
                }
                else
                {
                    var e = m_Test.Exception?.GetBaseException();
                    m_TestResult = $"Failed: {e?.Message}";
                    m_TestResultType = MessageType.Error;
                }

                m_Test = null;
            }

            if (m_Test != null)
                EditorGUILayout.HelpBox("Connecting…", MessageType.None);
            else if (!string.IsNullOrEmpty(m_TestResult))
                EditorGUILayout.HelpBox(m_TestResult, m_TestResultType);
        }

        static async Task<string> TestConnectionAsync(ModbusConnectionSettings settings)
        {
            var problem = settings.Validate();
            if (problem != null)
                throw new ArgumentException(problem);

            using (var client = new ModbusTcpClient(settings.Host, settings.Port, Math.Max(settings.TimeoutMilliseconds, 1000)))
            {
                await client.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
                var registers = await client.ReadHoldingRegistersAsync((byte)settings.UnitId,
                    RgRegisters.StatusBlockStart, RgRegisters.StatusBlockCount).ConfigureAwait(false);
                var block = RgProtocol.DecodeStatusBlock(registers);
                return $"Connected to {settings.Host}:{settings.Port}, unit {settings.UnitId}.\n" +
                       $"Width {block.WidthMm:0.0} mm (fingertips {block.WidthWithOffsetMm:0.0} mm, offset {block.FingertipOffsetMm:0.0} mm), " +
                       $"busy {block.Busy}, grip {block.GripDetected}, safety {(block.SafetyActive ? "ACTIVE" : "ok")}.";
            }
        }

        void DrawLiveStatus(OnRobotGripper gripper)
        {
            var status = gripper.Status;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Live Status", EditorStyles.boldLabel);

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.LabelField("Connection", status.Connection.ToString());
                EditorGUILayout.LabelField("Width", status.HasWidth ? $"{status.WidthMm:0.0} mm" : "unknown");
                EditorGUILayout.LabelField("Range", $"0.0 - {gripper.MaxWidthMm:0.0} mm, force 0 - {gripper.MaxForceN:0} N");
                if (gripper.Mode == GripperMode.Live)
                    EditorGUILayout.LabelField("Fingertip offset", $"{status.FingertipOffsetMm:0.0} mm");
                EditorGUILayout.LabelField("Busy", status.IsBusy ? "yes" : "no");
                EditorGUILayout.LabelField("Grip detected", status.GripDetected ? "yes" : "no");
                EditorGUILayout.LabelField("Safety", status.SafetyLatched ? "LATCHED - power-cycle the tool" : status.SafetyFault ? "switch pushed" : "ok");
                EditorGUILayout.LabelField("Last motion", status.LastMotion.ToString());
                if (!string.IsNullOrEmpty(status.Message))
                    EditorGUILayout.LabelField("Message", status.Message, EditorStyles.wordWrappedLabel);
            }

            if (!string.IsNullOrEmpty(status.Error))
                EditorGUILayout.HelpBox(status.Error, MessageType.Warning);

            using (new EditorGUI.DisabledScope(!gripper.IsReady))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Open"))
                        gripper.Open();
                    if (GUILayout.Button("Close"))
                        gripper.Close();
                    if (GUILayout.Button("Stop"))
                        gripper.Stop();
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    m_TargetWidthMm = EditorGUILayout.Slider("Width (mm)", (float)m_TargetWidthMm, 0f, (float)gripper.MaxWidthMm);
                    if (GUILayout.Button("Move", GUILayout.Width(60)))
                        gripper.MoveTo(m_TargetWidthMm);
                }
            }
        }
    }
}
