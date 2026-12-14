using System;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Simulated gripper: the fingers move toward the target at a fixed speed, and stop with a grip
    /// when they close on <see cref="ObjectWidthMm"/>. No physics and no hardware, so a digital twin
    /// can be built and its control logic tested before the gripper arrives.
    /// </summary>
    /// <remarks>
    /// The simulation follows the real gripper's command semantics: a move to a width with a force
    /// limit, a stop, busy while moving, grip detected when an object stops the fingers. It does
    /// not model force, slip or the speed variation of the real gripper.
    /// </remarks>
    public sealed class SimulatedGripperBackend : IGripperBackend
    {
        readonly double m_MaxWidthMm;
        readonly double m_SpeedMmPerSecond;
        GripperStatus m_Status;
        bool m_Changed;
        bool m_Moving;

        /// <summary>Creates a simulation of a gripper with the given limits.</summary>
        /// <param name="maxWidthMm">Largest width, in mm.</param>
        /// <param name="speedMmPerSecond">Finger speed, in mm/s.</param>
        /// <param name="startWidthMm">Width at start, in mm. Clamped to 0..<paramref name="maxWidthMm"/>.</param>
        public SimulatedGripperBackend(double maxWidthMm, double speedMmPerSecond, double startWidthMm)
        {
            if (!(maxWidthMm > 0))
                throw new ArgumentOutOfRangeException(nameof(maxWidthMm));
            if (!(speedMmPerSecond > 0))
                throw new ArgumentOutOfRangeException(nameof(speedMmPerSecond));

            m_MaxWidthMm = maxWidthMm;
            m_SpeedMmPerSecond = speedMmPerSecond;
            m_Status = GripperStatus.Unknown(GripperConnectionState.Simulated);
            m_Status.HasWidth = true;
            m_Status.WidthMm = Clamp(double.IsNaN(startWidthMm) ? maxWidthMm : startWidthMm, 0, maxWidthMm);
            m_Status.MaxWidthMm = maxWidthMm;
            m_Status.Message = "simulated";
        }

        /// <summary>
        /// Width of a simulated object between the fingers, in mm, or NaN for none. Closing onto it
        /// stops the fingers at this width with <see cref="GripperStatus.GripDetected"/> set.
        /// </summary>
        public double ObjectWidthMm { get; set; } = double.NaN;

        /// <inheritdoc/>
        public void Start() => m_Changed = true;

        /// <inheritdoc/>
        public void Submit(GripperCommand command)
        {
            if (command.Kind == GripperCommandKind.Stop)
            {
                if (m_Moving)
                {
                    m_Status.LastMotion = GripperMotionResult.Stopped;
                    m_Status.FinishedMotions++;
                }
                m_Moving = false;
                m_Status.IsBusy = false;
                m_Status.Message = "stopped";
                m_Changed = true;
                return;
            }

            m_Status.TargetWidthMm = Clamp(command.WidthMm, 0, m_MaxWidthMm);
            m_Status.TargetForceN = command.ForceN;
            m_Status.LastMotion = GripperMotionResult.InProgress;
            m_Status.Message = command.ToString();
            m_Moving = true;
            m_Changed = true;
        }

        /// <inheritdoc/>
        public void Tick(double deltaSeconds)
        {
            if (!m_Moving)
            {
                // An object removed from closed fingers releases the grip.
                if (m_Status.GripDetected && !IsHeld(m_Status.WidthMm))
                {
                    m_Status.GripDetected = false;
                    m_Changed = true;
                }

                return;
            }

            var width = m_Status.WidthMm;
            var target = m_Status.TargetWidthMm;
            var step = m_SpeedMmPerSecond * Math.Max(0.0, deltaSeconds);
            var next = target > width ? Math.Min(width + step, target) : Math.Max(width - step, target);

            // Closing onto an object: stop at its width with a grip.
            var gripped = false;
            if (next < width && !double.IsNaN(ObjectWidthMm) && ObjectWidthMm <= width && next <= ObjectWidthMm)
            {
                next = ObjectWidthMm;
                gripped = true;
            }

            m_Status.WidthMm = next;
            m_Status.IsBusy = true;
            m_Status.GripDetected = gripped;

            if (gripped)
            {
                Finish(GripperMotionResult.Gripped, $"gripped at {next:0.0} mm");
            }
            else if (Math.Abs(next - target) < 1e-9)
            {
                Finish(GripperMotionResult.Reached, $"reached {next:0.0} mm");
            }

            m_Changed = true;
        }

        /// <inheritdoc/>
        public bool TryGetStatus(out GripperStatus status)
        {
            status = m_Status;
            var changed = m_Changed;
            m_Changed = false;
            return changed;
        }

        /// <inheritdoc/>
        public void Dispose() { }

        void Finish(GripperMotionResult result, string message)
        {
            m_Moving = false;
            m_Status.IsBusy = false;
            m_Status.LastMotion = result;
            m_Status.FinishedMotions++;
            m_Status.Message = message;
        }

        bool IsHeld(double width) => !double.IsNaN(ObjectWidthMm) && Math.Abs(width - ObjectWidthMm) < 0.05;

        static double Clamp(double v, double lo, double hi) => Math.Min(Math.Max(v, lo), hi);
    }
}
