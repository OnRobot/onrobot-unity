using OnRobot.Grippers;
using UnityEngine;
using UnityEngine.UI;

namespace OnRobot.Samples
{
    /// <summary>
    /// The sample's on-screen panel. Everything that talks to the gripper is in this class, so
    /// it doubles as a short example of the <see cref="OnRobotGripper"/> API; the widgets
    /// themselves are built by <see cref="SampleUi"/>.
    /// </summary>
    public class GripperSampleController : MonoBehaviour
    {
        [Tooltip("The gripper to control.")]
        [SerializeField] OnRobotGripper m_Gripper;

        [Tooltip("Part placed between the fingers by the 'Test part' button (Simulated mode).")]
        [SerializeField] GameObject m_TestPart;

        [Tooltip("Width of the test part across the fingers, in mm.")]
        [SerializeField] float m_TestPartWidthMm = 60f;

        Text m_Status;
        Button m_SimulatedButton;
        Button m_LiveButton;
        InputField m_HostField;
        Slider m_WidthSlider;
        Text m_WidthLabel;
        Slider m_ForceSlider;
        Text m_ForceLabel;
        Button m_TestPartButton;
        Button m_OpenButton;
        Button m_CloseButton;
        Button m_MoveButton;
        Text m_Log;

        void Start()
        {
            if (m_Gripper == null)
                m_Gripper = FindAnyObjectByType<OnRobotGripper>();

            BuildUi();

            // React to the gripper instead of polling for results.
            m_Gripper.MotionFinished += (gripper, result) => ShowLog($"Motion finished: {result} ({gripper.Status.Message})");
            m_Gripper.ConnectionStateChanged += (gripper, state) => ShowLog($"Connection: {state}");

            SetTestPart(false);
        }

        void BuildUi()
        {
            var panel = SampleUi.CreatePanel(transform, "OnRobot RG6 - Gripper Sample");

            var modeRow = SampleUi.Row(panel);
            m_SimulatedButton = SampleUi.Button(modeRow, "Simulated", () => SetMode(GripperMode.Simulated));
            m_LiveButton = SampleUi.Button(modeRow, "Live", () => SetMode(GripperMode.Live));

            var hostRow = SampleUi.Row(panel);
            SampleUi.Label(hostRow, "Compute Box IP", 140);
            m_HostField = SampleUi.InputField(hostRow, m_Gripper.Connection.Host);
            SampleUi.Button(hostRow, "Connect", Connect, 90);

            m_Status = SampleUi.Label(panel, string.Empty, 0, 160);
            m_Status.alignment = TextAnchor.UpperLeft;

            var commandRow = SampleUi.Row(panel);
            m_OpenButton = SampleUi.Button(commandRow, "Open", () => m_Gripper.Open());
            m_CloseButton = SampleUi.Button(commandRow, "Close", () => m_Gripper.Close());
            SampleUi.Button(commandRow, "Stop", m_Gripper.Stop);

            var widthRow = SampleUi.Row(panel);
            m_WidthLabel = SampleUi.Label(widthRow, string.Empty, 120);
            m_WidthSlider = SampleUi.Slider(widthRow, 0f, (float)m_Gripper.MaxWidthMm, 80f);
            m_MoveButton = SampleUi.Button(widthRow, "Move", () => m_Gripper.MoveTo(m_WidthSlider.value), 90);

            var forceRow = SampleUi.Row(panel);
            m_ForceLabel = SampleUi.Label(forceRow, string.Empty, 120);
            m_ForceSlider = SampleUi.Slider(forceRow, 0f, (float)m_Gripper.MaxForceN, (float)m_Gripper.DefaultForceN);
            m_ForceSlider.onValueChanged.AddListener(v => m_Gripper.SetForce(Mathf.Round(v)));

            m_TestPartButton = SampleUi.Button(SampleUi.Row(panel), string.Empty, () => SetTestPart(!m_TestPart.activeSelf));

            m_Log = SampleUi.Label(panel, "Simulated mode: no hardware needed. Press Close.", 0, 48);
            m_Log.alignment = TextAnchor.UpperLeft;
        }

        void Update()
        {
            var s = m_Gripper.Status;
            var width = s.HasWidth ? $"{s.WidthMm:0.0} mm" : "unknown";
            var error = string.IsNullOrEmpty(s.Error) ? string.Empty : $"\n<color=#ffb347>{s.Error}</color>";

            m_Status.text =
                $"<b>{m_Gripper.Definition.DisplayName}</b>  mode <b>{m_Gripper.Mode}</b>  link <b>{s.Connection}</b>\n" +
                $"Width {width}   (range 0 - {m_Gripper.MaxWidthMm:0.0} mm)\n" +
                $"Busy {YesNo(s.IsBusy)}   Grip detected {YesNo(s.GripDetected)}\n" +
                $"Safety {(s.SafetyLatched ? "<color=#ff6060>LATCHED - power-cycle the tool</color>" : s.SafetyFault ? "switch pushed" : "ok")}\n" +
                $"Last motion {s.LastMotion}" + error;

            m_WidthLabel.text = $"Width {m_WidthSlider.value:0} mm";
            m_ForceLabel.text = $"Force {m_ForceSlider.value:0} N";
            m_WidthSlider.maxValue = (float)m_Gripper.MaxWidthMm;

            // Commands are refused until the gripper is ready (Simulated, or Live and connected).
            m_OpenButton.interactable = m_CloseButton.interactable = m_MoveButton.interactable = m_Gripper.IsReady;

            SampleUi.SetSelected(m_SimulatedButton, m_Gripper.Mode == GripperMode.Simulated);
            SampleUi.SetSelected(m_LiveButton, m_Gripper.Mode == GripperMode.Live);
            m_TestPartButton.interactable = m_TestPart != null && m_Gripper.Mode == GripperMode.Simulated;
            SampleUi.SetText(m_TestPartButton, m_TestPart != null && m_TestPart.activeSelf
                ? "Remove test part"
                : $"Place test part ({m_TestPartWidthMm:0} mm)");
        }

        void SetMode(GripperMode mode)
        {
            if (mode == GripperMode.Live)
            {
                SetTestPart(false);   // the real gripper does not know about the virtual part
                m_Gripper.Connection.Host = m_HostField.text;
            }

            m_Gripper.Mode = mode;
            ShowLog(mode == GripperMode.Live
                ? $"Live mode: connecting to {m_Gripper.Connection.Host}. Nothing is written until you press a command."
                : "Simulated mode: no hardware needed.");
        }

        void Connect()
        {
            m_Gripper.Connection.Host = m_HostField.text;
            if (m_Gripper.Mode == GripperMode.Live)
                m_Gripper.Reconnect();
            else
                SetMode(GripperMode.Live);
        }

        void SetTestPart(bool present)
        {
            if (m_TestPart == null)
                return;

            // Make room before the part appears between the fingers.
            if (present && m_Gripper.WidthMm < m_TestPartWidthMm)
                m_Gripper.Open();

            m_TestPart.SetActive(present);
            // Tell the simulation about the part, so closing on it stops with a grip.
            m_Gripper.SimulatedObjectWidthMm = present ? m_TestPartWidthMm : double.NaN;
        }

        void ShowLog(string text) => m_Log.text = text;

        static string YesNo(bool value) => value ? "<b>yes</b>" : "no";
    }
}
