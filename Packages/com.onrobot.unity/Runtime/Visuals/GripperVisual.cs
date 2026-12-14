using UnityEngine;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Poses a 3D gripper model for a given width. <see cref="OnRobotGripper"/> calls
    /// <see cref="SetWidth"/> every frame with the simulated or measured width.
    /// </summary>
    /// <remarks>
    /// Derive from this to animate a different model, for example two prismatic fingers
    /// (<see cref="ParallelGripperVisual"/>) or a rig driven by ArticulationBody joints.
    /// </remarks>
    public abstract class GripperVisual : MonoBehaviour
    {
        /// <summary>Largest width the model can show, in mm.</summary>
        public abstract double MaxVisualWidthMm { get; }

        /// <summary>Poses the model at <paramref name="widthMm"/>, clamped to what the model can show.</summary>
        public abstract void SetWidth(double widthMm);
    }
}
