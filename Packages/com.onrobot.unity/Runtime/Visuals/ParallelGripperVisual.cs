using UnityEngine;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Poses a simple two-finger model: each finger slides along its local X axis so that the gap
    /// between them equals the width. Use it for your own models, or as a placeholder.
    /// </summary>
    [DisallowMultipleComponent]
    public class ParallelGripperVisual : GripperVisual
    {
        [Tooltip("Finger that moves toward -X as the gripper opens.")]
        [SerializeField] Transform m_LeftFinger;

        [Tooltip("Finger that moves toward +X as the gripper opens.")]
        [SerializeField] Transform m_RightFinger;

        [Tooltip("Largest gap the model shows, in mm.")]
        [SerializeField] double m_MaxWidthMm = 160.0;

        [Tooltip("Thickness of each finger's inner face from its pivot, in mm, so the gap is between the inner faces.")]
        [SerializeField] double m_FingerHalfThicknessMm = 5.0;

        /// <inheritdoc/>
        public override double MaxVisualWidthMm => m_MaxWidthMm;

        /// <summary>Assigns the fingers. Used when building a model in code.</summary>
        public void Configure(Transform leftFinger, Transform rightFinger, double maxWidthMm, double fingerHalfThicknessMm)
        {
            m_LeftFinger = leftFinger;
            m_RightFinger = rightFinger;
            m_MaxWidthMm = maxWidthMm;
            m_FingerHalfThicknessMm = fingerHalfThicknessMm;
        }

        /// <inheritdoc/>
        public override void SetWidth(double widthMm)
        {
            if (double.IsNaN(widthMm))
                return;

            var half = (float)((Mathf.Clamp((float)widthMm, 0f, (float)m_MaxWidthMm) / 2.0 + m_FingerHalfThicknessMm) * 0.001);
            if (m_LeftFinger != null)
                m_LeftFinger.localPosition = new Vector3(-half, m_LeftFinger.localPosition.y, m_LeftFinger.localPosition.z);
            if (m_RightFinger != null)
                m_RightFinger.localPosition = new Vector3(half, m_RightFinger.localPosition.y, m_RightFinger.localPosition.z);
        }
    }
}
