using System;
using UnityEngine;

namespace OnRobot.Grippers
{
    /// <summary>
    /// An OnRobot gripper in the scene: one API for a simulated gripper and a real one behind a
    /// Compute Box. Widths are in millimetres and forces in newtons, as in OnRobot's documentation.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In <see cref="GripperMode.Simulated"/> mode commands move a simulation, so a digital twin
    /// can be built and tested with no hardware. In <see cref="GripperMode.Live"/> mode they go to
    /// the gripper over Modbus TCP, and the 3D model shows the measured width.
    /// </para>
    /// <para>
    /// Connecting never moves the real gripper: nothing is written until you send a command.
    /// In Live mode, commands are refused (return false) while the gripper is not connected, so
    /// the model never shows a motion the hardware did not make.
    /// </para>
    /// <para>
    /// All members must be used from the main thread. Events are raised from <c>Update</c>.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("OnRobot/OnRobot Gripper")]
    public class OnRobotGripper : MonoBehaviour
    {
        [Tooltip("Gripper model: limits and simulated speed. RG6 and RG2 ship with the package.")]
        [SerializeField] GripperDefinition m_Definition;

        [Tooltip("Simulated: no hardware. Live: a real gripper through the Compute Box over Modbus TCP.")]
        [SerializeField] GripperMode m_Mode = GripperMode.Simulated;

        [Tooltip("Compute Box address and Modbus settings, used in Live mode.")]
        [SerializeField] ModbusConnectionSettings m_Connection = new ModbusConnectionSettings();

        [Tooltip("Force used by Open, Close and MoveTo when none is given, in N.")]
        [SerializeField] double m_DefaultForceN = 40.0;

        [Tooltip("Width the simulation starts at, in mm. Negative: fully open.")]
        [SerializeField] double m_SimulatedStartWidthMm = -1.0;

        [Tooltip("3D model posed from the gripper's width. Optional.")]
        [SerializeField] GripperVisual m_Visual;

        [Tooltip("Log connection changes, motion results, clamps and refused commands to the Console.")]
        [SerializeField] bool m_LogEvents = true;

        IGripperBackend m_Backend;
        GripperDefinition m_RuntimeDefinition;
        GripperStatus m_Status = GripperStatus.Unknown(GripperConnectionState.Disconnected);
        double m_SimulatedObjectWidthMm = double.NaN;

        /// <summary>Raised on the main thread whenever <see cref="Status"/> changes.</summary>
        public event Action<OnRobotGripper> StatusChanged;

        /// <summary>Raised on the main thread when <see cref="ConnectionState"/> changes.</summary>
        public event Action<OnRobotGripper, GripperConnectionState> ConnectionStateChanged;

        /// <summary>Raised on the main thread when a motion finishes (reached, gripped, stopped short, stopped, rejected or failed).</summary>
        public event Action<OnRobotGripper, GripperMotionResult> MotionFinished;

        /// <summary>Gripper model. Falls back to an RG6 definition when none is assigned.</summary>
        public GripperDefinition Definition
        {
            get
            {
                if (m_Definition != null)
                    return m_Definition;
                if (m_RuntimeDefinition == null)
                    m_RuntimeDefinition = GripperDefinition.CreateRG6();
                return m_RuntimeDefinition;
            }
            set
            {
                m_Definition = value;
                Restart();
            }
        }

        /// <summary>
        /// Creates the backend for Live mode instead of the built-in RG Modbus backend. Use it to
        /// drive a gripper with a different protocol, or to relay commands through a robot
        /// controller. Set it before the component is enabled, or call <see cref="Reconnect"/>.
        /// </summary>
        public Func<OnRobotGripper, IGripperBackend> LiveBackendFactory { get; set; }

        /// <summary>Simulated or Live. Changing it while enabled restarts the connection.</summary>
        public GripperMode Mode
        {
            get => m_Mode;
            set
            {
                if (m_Mode == value)
                    return;
                m_Mode = value;
                Restart();
            }
        }

        /// <summary>
        /// Connection settings for Live mode. Edits take effect on the next start; call
        /// <see cref="Reconnect"/> to apply them now.
        /// </summary>
        public ModbusConnectionSettings Connection => m_Connection;

        /// <summary>Visual the gripper poses, or null.</summary>
        public GripperVisual Visual
        {
            get => m_Visual;
            set => m_Visual = value;
        }

        /// <summary>Latest status snapshot.</summary>
        public GripperStatus Status => m_Status;

        /// <summary>State of the link to the gripper.</summary>
        public GripperConnectionState ConnectionState => m_Status.Connection;

        /// <summary>True when commands are accepted: Simulated, or Live and connected.</summary>
        public bool IsReady => isActiveAndEnabled &&
                               (m_Status.Connection == GripperConnectionState.Simulated ||
                                m_Status.Connection == GripperConnectionState.Connected);

        /// <summary>Current width in mm (simulated or measured), NaN when unknown.</summary>
        public double WidthMm => m_Status.HasWidth ? m_Status.WidthMm : double.NaN;

        /// <summary>A motion is in progress.</summary>
        public bool IsBusy => m_Status.IsBusy;

        /// <summary>An object is gripped.</summary>
        public bool GripDetected => m_Status.GripDetected;

        /// <summary>Smallest commandable width, in mm.</summary>
        public double MinWidthMm => 0.0;

        /// <summary>Largest commandable width right now, in mm (less any fingertip offset in Live mode).</summary>
        public double MaxWidthMm => double.IsNaN(m_Status.MaxWidthMm) ? Definition.MaxWidthMm : m_Status.MaxWidthMm;

        /// <summary>Largest force, in N.</summary>
        public double MaxForceN => Definition.MaxForceN;

        /// <summary>Force used by Open, Close and MoveTo when none is given, in N. Clamped to 0..<see cref="MaxForceN"/>.</summary>
        public double DefaultForceN
        {
            get => m_DefaultForceN;
            set => m_DefaultForceN = ClampForce(value, nameof(DefaultForceN));
        }

        /// <summary>
        /// Simulated mode only: width of an object between the fingers, in mm, or NaN for none.
        /// Closing onto it stops the fingers with a grip, like a real part would.
        /// </summary>
        public double SimulatedObjectWidthMm
        {
            get => m_SimulatedObjectWidthMm;
            set
            {
                m_SimulatedObjectWidthMm = value;
                if (m_Backend is SimulatedGripperBackend simulated)
                    simulated.ObjectWidthMm = value;
            }
        }

        /// <summary>Opens fully.</summary>
        /// <param name="forceN">Force limit in N; <see cref="DefaultForceN"/> when omitted.</param>
        /// <returns>False when the command was refused (see the Console).</returns>
        public bool Open(double? forceN = null) => MoveTo(MaxWidthMm, forceN, nameof(Open));

        /// <summary>Closes fully. The fingers stop with a grip on an object in their way.</summary>
        /// <param name="forceN">Force limit in N; <see cref="DefaultForceN"/> when omitted.</param>
        /// <returns>False when the command was refused (see the Console).</returns>
        public bool Close(double? forceN = null) => MoveTo(0.0, forceN, nameof(Close));

        /// <summary>
        /// Moves to <paramref name="widthMm"/>. Width and force are clamped to the gripper's limits
        /// and every clamp is logged.
        /// </summary>
        /// <param name="widthMm">Target width in mm, 0..<see cref="MaxWidthMm"/>.</param>
        /// <param name="forceN">Force limit in N; <see cref="DefaultForceN"/> when omitted.</param>
        /// <returns>False when the command was refused (see the Console).</returns>
        public bool MoveTo(double widthMm, double? forceN = null) => MoveTo(widthMm, forceN, nameof(MoveTo));

        /// <summary>Sets <see cref="DefaultForceN"/>, used by later Open, Close and MoveTo calls.</summary>
        public void SetForce(double forceN) => DefaultForceN = forceN;

        /// <summary>Stops the current motion. Sent even when not ready, as long as a backend runs.</summary>
        public void Stop()
        {
            if (m_Backend == null)
                return;
            m_Backend.Submit(GripperCommand.Stop());
            Log("Stop");
        }

        /// <summary>Restarts the connection (or the simulation) with the current settings.</summary>
        public void Reconnect() => Restart();

        bool MoveTo(double widthMm, double? forceN, string command)
        {
            if (double.IsNaN(widthMm) || (forceN.HasValue && double.IsNaN(forceN.Value)))
            {
                Warn($"{command} refused: width or force is NaN.");
                return false;
            }

            if (!IsReady || m_Backend == null)
            {
                Warn($"{command} refused: gripper is {m_Status.Connection}" +
                     (m_Mode == GripperMode.Live ? ". Wait for the Compute Box connection, or switch to Simulated." : "."));
                return false;
            }

            var width = Math.Min(Math.Max(widthMm, MinWidthMm), MaxWidthMm);
            if (Math.Abs(width - widthMm) > 1e-6)
                Warn($"{command}: width {widthMm:0.0} mm clamped to {width:0.0} mm.");

            var force = ClampForce(forceN ?? m_DefaultForceN, command);
            m_Backend.Submit(GripperCommand.Move(width, force));
            Log($"{command} {width:0.0} mm @ {force:0.0} N");
            return true;
        }

        double ClampForce(double forceN, string command)
        {
            if (double.IsNaN(forceN))
                return m_DefaultForceN;
            var force = Math.Min(Math.Max(forceN, 0.0), MaxForceN);
            if (Math.Abs(force - forceN) > 1e-6)
                Warn($"{command}: force {forceN:0.#} N clamped to {force:0.#} N.");
            return force;
        }

        void OnEnable() => StartBackend();

        void OnDisable() => StopBackend();

        void OnValidate()
        {
            if (m_Connection == null)
                m_Connection = new ModbusConnectionSettings();
        }

        void Update()
        {
            if (m_Backend == null)
                return;

            m_Backend.Tick(Time.deltaTime);
            if (m_Backend.TryGetStatus(out var status))
                Apply(status);

            if (m_Visual != null && m_Status.HasWidth)
                m_Visual.SetWidth(m_Status.WidthMm);
        }

        void Apply(GripperStatus status)
        {
            var previous = m_Status;
            m_Status = status;

            if (previous.Connection != status.Connection)
            {
                if (status.Connection == GripperConnectionState.Connected)
                    Log($"connected to the Compute Box at {m_Connection.Host}:{m_Connection.Port}; nothing written");
                else if (status.Connection == GripperConnectionState.Reconnecting)
                    Warn($"connection lost: {status.Error}");
                ConnectionStateChanged?.Invoke(this, status.Connection);
            }

            if (!string.IsNullOrEmpty(status.Error) && status.Error != previous.Error &&
                status.Connection != GripperConnectionState.Reconnecting)
                Warn(status.Error);

            if (status.FinishedMotions != previous.FinishedMotions && IsFinished(status.LastMotion))
            {
                Log(status.Message);
                MotionFinished?.Invoke(this, status.LastMotion);
            }

            StatusChanged?.Invoke(this);
        }

        static bool IsFinished(GripperMotionResult result) =>
            result != GripperMotionResult.None && result != GripperMotionResult.InProgress;

        void StartBackend()
        {
            StopBackend();
            var definition = Definition;

            if (m_Mode == GripperMode.Simulated)
            {
                var start = m_SimulatedStartWidthMm < 0 ? definition.MaxWidthMm : m_SimulatedStartWidthMm;
                m_Backend = new SimulatedGripperBackend(definition.MaxWidthMm, definition.SimulatedSpeedMmPerSecond, start)
                {
                    ObjectWidthMm = m_SimulatedObjectWidthMm,
                };
            }
            else if (LiveBackendFactory != null)
            {
                m_Backend = LiveBackendFactory(this) ?? throw new InvalidOperationException("LiveBackendFactory returned null");
                Log("Live mode: custom backend");
            }
            else
            {
                var problem = m_Connection.Validate();
                if (problem != null)
                {
                    Warn($"Live mode not started: {problem}.");
                    m_Status = GripperStatus.Unknown(GripperConnectionState.Disconnected);
                    m_Status.Error = problem;
                    StatusChanged?.Invoke(this);
                    return;
                }

                if (!definition.VerifiedOnHardware)
                    Warn($"{definition.DisplayName} Live mode has not been verified on hardware with this package yet.");

                m_Backend = new ModbusGripperBackend(m_Connection, definition.MaxWidthMm, definition.MaxForceN);
                Log($"Live mode: connecting to {m_Connection.Host}:{m_Connection.Port} (unit {m_Connection.UnitId})");
            }

            m_Backend.Start();
            if (m_Backend.TryGetStatus(out var status))
                Apply(status);
        }

        void StopBackend()
        {
            if (m_Backend == null)
                return;

            m_Backend.Dispose();
            m_Backend = null;
            var previous = m_Status.Connection;
            m_Status.Connection = GripperConnectionState.Disconnected;
            m_Status.IsBusy = false;
            if (previous != GripperConnectionState.Disconnected)
                ConnectionStateChanged?.Invoke(this, GripperConnectionState.Disconnected);
        }

        void Restart()
        {
            if (isActiveAndEnabled)
                StartBackend();
        }

        void OnDestroy()
        {
            if (m_RuntimeDefinition == null)
                return;
            if (Application.isPlaying)
                Destroy(m_RuntimeDefinition);
            else
                DestroyImmediate(m_RuntimeDefinition);
        }

        void Log(string message)
        {
            if (m_LogEvents)
                Debug.Log($"[OnRobot {Definition.DisplayName}] {message}", this);
        }

        void Warn(string message) => Debug.LogWarning($"[OnRobot {Definition.DisplayName}] {message}", this);
    }
}
