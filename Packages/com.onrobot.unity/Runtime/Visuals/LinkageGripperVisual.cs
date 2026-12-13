using System;
using UnityEngine;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Poses a linkage gripper such as the RG2/RG6 kinematically: one driver angle, and every
    /// other joint follows it with a fixed multiplier (URDF mimic joints). The width-to-angle map
    /// is a table measured off the fingertip meshes when the prefab was built.
    /// </summary>
    /// <remarks>
    /// Purely visual: no physics, no colliders. The supplied RG6 prefab was generated from
    /// OnRobot's URDF by the tools in the package's <c>Tools~</c> folder.
    /// </remarks>
    [DisallowMultipleComponent]
    public class LinkageGripperVisual : GripperVisual
    {
        /// <summary>One joint of the linkage.</summary>
        [Serializable]
        public struct Joint
        {
            /// <summary>Transform rotated by this joint.</summary>
            public Transform Transform;

            /// <summary>Rotation of <see cref="Transform"/> at driver angle 0.</summary>
            public Quaternion RestRotation;

            /// <summary>Rotation axis in the joint's own (rest) frame, as in the URDF.</summary>
            public Vector3 Axis;

            /// <summary>Joint angle per radian of driver angle (URDF mimic multiplier; 1 for the driver).</summary>
            public float Multiplier;
        }

        [SerializeField] Joint[] m_Joints = Array.Empty<Joint>();

        [Tooltip("Driver angle range, in radians.")]
        [SerializeField] float m_DriverLower;
        [SerializeField] float m_DriverUpper = 1f;

        [Tooltip("Gap between the fingertip pads, in mm, at evenly spaced driver angles from lower to upper.")]
        [SerializeField] float[] m_WidthTableMm = Array.Empty<float>();

        double m_LastWidth = double.NaN;

        /// <summary>Largest gap between the pads the model reaches, in mm.</summary>
        public override double MaxVisualWidthMm => m_WidthTableMm.Length > 0 ? Max(m_WidthTableMm) : 0.0;

        /// <summary>Smallest gap between the pads the model reaches, in mm (0 unless the pads cannot touch).</summary>
        public double MinVisualWidthMm => m_WidthTableMm.Length > 0 ? Math.Max(0.0, Min(m_WidthTableMm)) : 0.0;

        /// <summary>Configures the linkage. Used by the prefab builder.</summary>
        public void Configure(Joint[] joints, float driverLower, float driverUpper, float[] widthTableMm)
        {
            m_Joints = joints ?? Array.Empty<Joint>();
            m_DriverLower = driverLower;
            m_DriverUpper = driverUpper;
            m_WidthTableMm = widthTableMm ?? Array.Empty<float>();
            m_LastWidth = double.NaN;
        }

        /// <summary>Poses the linkage at a driver angle, in radians.</summary>
        public void SetDriverAngle(float radians)
        {
            foreach (var joint in m_Joints)
            {
                if (joint.Transform == null)
                    continue;

                // Axes are stored in Unity's left-handed frame; the URDF's right-handed positive
                // rotation is a negative one here.
                joint.Transform.localRotation =
                    joint.RestRotation * Quaternion.AngleAxis(-radians * joint.Multiplier * Mathf.Rad2Deg, joint.Axis);
            }
        }

        /// <summary>Driver angle, in radians, that shows <paramref name="widthMm"/>.</summary>
        public float DriverAngleForWidth(double widthMm)
        {
            var table = m_WidthTableMm;
            if (table.Length < 2)
                return m_DriverLower;

            var step = (m_DriverUpper - m_DriverLower) / (table.Length - 1);
            var ascending = table[table.Length - 1] >= table[0];
            var w = (float)widthMm;

            for (var i = 0; i < table.Length - 1; ++i)
            {
                var a = table[i];
                var b = table[i + 1];
                var lo = Math.Min(a, b);
                var hi = Math.Max(a, b);
                if (w >= lo && w <= hi)
                {
                    var t = Mathf.Approximately(a, b) ? 0f : (w - a) / (b - a);
                    return m_DriverLower + step * (i + t);
                }
            }

            // Outside the table: hold the nearer end.
            var nearFirst = ascending ? w < table[0] : w > table[0];
            return nearFirst ? m_DriverLower : m_DriverUpper;
        }

        /// <inheritdoc/>
        public override void SetWidth(double widthMm)
        {
            if (double.IsNaN(widthMm) || widthMm == m_LastWidth)
                return;

            m_LastWidth = widthMm;
            SetDriverAngle(DriverAngleForWidth(widthMm));
        }

        static float Max(float[] values)
        {
            var m = float.MinValue;
            foreach (var v in values)
                m = Math.Max(m, v);
            return m;
        }

        static float Min(float[] values)
        {
            var m = float.MaxValue;
            foreach (var v in values)
                m = Math.Min(m, v);
            return m;
        }
    }
}
