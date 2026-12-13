using System;

namespace OnRobot.Grippers
{
    /// <summary>Where gripper commands go.</summary>
    public enum GripperMode
    {
        /// <summary>No hardware. The gripper is simulated in Unity with the same API and limits.</summary>
        Simulated,

        /// <summary>A real gripper behind an OnRobot Compute Box, over Modbus TCP.</summary>
        Live,
    }

    /// <summary>State of the link to the gripper.</summary>
    public enum GripperConnectionState
    {
        /// <summary>Not started, or stopped.</summary>
        Disconnected,

        /// <summary>Simulated mode: always ready.</summary>
        Simulated,

        /// <summary>Live mode, first connection attempt in progress or failing.</summary>
        Connecting,

        /// <summary>Live mode, connected and receiving status.</summary>
        Connected,

        /// <summary>Live mode, the connection was lost and is being retried.</summary>
        Reconnecting,
    }

    /// <summary>Outcome of the most recent motion command.</summary>
    public enum GripperMotionResult
    {
        /// <summary>No motion commanded yet.</summary>
        None,

        /// <summary>The motion is in progress.</summary>
        InProgress,

        /// <summary>The fingers reached the target width.</summary>
        Reached,

        /// <summary>The fingers stopped on an object before the target (grip detected).</summary>
        Gripped,

        /// <summary>The fingers stopped short of the target without a grip.</summary>
        StoppedShort,

        /// <summary>Stopped by a stop command.</summary>
        Stopped,

        /// <summary>Refused by the gripper, for example while a safety circuit is active.</summary>
        Rejected,

        /// <summary>Failed, for example because the connection dropped during the motion.</summary>
        Failed,
    }

    /// <summary>Kind of <see cref="GripperCommand"/>.</summary>
    public enum GripperCommandKind
    {
        /// <summary>Move to a width with a force limit.</summary>
        Move,

        /// <summary>Stop the current motion.</summary>
        Stop,
    }

    /// <summary>One command for a <see cref="IGripperBackend"/>. Values are already clamped to the gripper's limits.</summary>
    public readonly struct GripperCommand
    {
        /// <summary>Creates a command.</summary>
        public GripperCommand(GripperCommandKind kind, double widthMm, double forceN)
        {
            Kind = kind;
            WidthMm = widthMm;
            ForceN = forceN;
        }

        /// <summary>Move or stop.</summary>
        public GripperCommandKind Kind { get; }

        /// <summary>Target width in mm. Ignored by stop.</summary>
        public double WidthMm { get; }

        /// <summary>Force limit in N. Ignored by stop.</summary>
        public double ForceN { get; }

        /// <summary>A move to <paramref name="widthMm"/> with force limit <paramref name="forceN"/>.</summary>
        public static GripperCommand Move(double widthMm, double forceN) =>
            new GripperCommand(GripperCommandKind.Move, widthMm, forceN);

        /// <summary>A stop.</summary>
        public static GripperCommand Stop() => new GripperCommand(GripperCommandKind.Stop, double.NaN, double.NaN);

        /// <inheritdoc/>
        public override string ToString() =>
            Kind == GripperCommandKind.Stop ? "Stop" : $"Move {WidthMm:0.0} mm @ {ForceN:0.0} N";
    }

    /// <summary>
    /// Snapshot of the gripper's state, produced by a backend and read on the main thread
    /// through <see cref="OnRobotGripper.Status"/>.
    /// </summary>
    [Serializable]
    public struct GripperStatus
    {
        /// <summary>State of the link to the gripper.</summary>
        public GripperConnectionState Connection { get; set; }

        /// <summary>True when <see cref="WidthMm"/> holds a measured (or simulated) width.</summary>
        public bool HasWidth { get; set; }

        /// <summary>Current width in mm, in the same convention as commands (with or without fingertip offset).</summary>
        public double WidthMm { get; set; }

        /// <summary>Largest width the gripper accepts right now, in mm (the model maximum less any fingertip offset).</summary>
        public double MaxWidthMm { get; set; }

        /// <summary>Fingertip offset reported by the Compute Box, in mm. 0 in Simulated mode.</summary>
        public double FingertipOffsetMm { get; set; }

        /// <summary>A motion is in progress.</summary>
        public bool IsBusy { get; set; }

        /// <summary>An object is gripped.</summary>
        public bool GripDetected { get; set; }

        /// <summary>A safety switch is pushed or a safety circuit has tripped.</summary>
        public bool SafetyFault { get; set; }

        /// <summary>A latched safety condition blocks motion until the tool is power-cycled.</summary>
        public bool SafetyLatched { get; set; }

        /// <summary>Width of the last move sent, in mm. NaN before the first.</summary>
        public double TargetWidthMm { get; set; }

        /// <summary>Force of the last move sent, in N. NaN before the first.</summary>
        public double TargetForceN { get; set; }

        /// <summary>Outcome of the most recent motion.</summary>
        public GripperMotionResult LastMotion { get; set; }

        /// <summary>Increments each time a motion finishes, so a repeated identical result can be told apart.</summary>
        public int FinishedMotions { get; set; }

        /// <summary>Human-readable note on the last command or event.</summary>
        public string Message { get; set; }

        /// <summary>Current connection or device problem, empty when there is none.</summary>
        public string Error { get; set; }

        /// <summary>A status with nothing known yet.</summary>
        public static GripperStatus Unknown(GripperConnectionState connection) => new GripperStatus
        {
            Connection = connection,
            WidthMm = double.NaN,
            MaxWidthMm = double.NaN,
            TargetWidthMm = double.NaN,
            TargetForceN = double.NaN,
            Message = string.Empty,
            Error = string.Empty,
        };
    }

    /// <summary>
    /// Something that carries gripper commands out and brings status back: the simulation, or a
    /// real gripper over Modbus. <see cref="OnRobotGripper"/> owns one at a time.
    /// </summary>
    /// <remarks>
    /// Implement this to support another transport (for example a robot controller that relays
    /// gripper commands). <see cref="Submit"/> and <see cref="TryGetStatus"/> are called on the
    /// main thread and must not block; any I/O belongs on a background task.
    /// </remarks>
    public interface IGripperBackend : IDisposable
    {
        /// <summary>Starts the backend. Called once.</summary>
        void Start();

        /// <summary>Queues a command. A newer command may replace one that has not been sent yet.</summary>
        void Submit(GripperCommand command);

        /// <summary>Advances the backend by one frame, on the main thread.</summary>
        void Tick(double deltaSeconds);

        /// <summary>Returns the latest status, and true if it changed since the last call.</summary>
        bool TryGetStatus(out GripperStatus status);
    }
}
