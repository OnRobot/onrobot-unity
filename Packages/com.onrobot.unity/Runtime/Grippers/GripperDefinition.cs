using UnityEngine;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Limits and behaviour of one OnRobot gripper model. The package ships definitions for the
    /// RG2 and RG6. To support another gripper that speaks the same RG register map, create a new
    /// definition (Assets &gt; Create &gt; OnRobot &gt; Gripper Definition) and fill in its limits.
    /// </summary>
    [CreateAssetMenu(menuName = "OnRobot/Gripper Definition", fileName = "GripperDefinition")]
    public class GripperDefinition : ScriptableObject
    {
        [Tooltip("Name shown in the inspector and logs.")]
        [SerializeField] string m_DisplayName = "RG6";

        [Tooltip("Largest width the gripper accepts, in mm, before any fingertip offset. RG6: 160, RG2: 110.")]
        [SerializeField] double m_MaxWidthMm = 160.0;

        [Tooltip("Largest gripping force the gripper accepts, in N. RG6: 120, RG2: 40.")]
        [SerializeField] double m_MaxForceN = 120.0;

        [Tooltip("Finger speed used by Simulated mode, in mm/s. Approximate; the real speed depends on force and load.")]
        [SerializeField] double m_SimulatedSpeedMmPerSecond = 160.0;

        [Tooltip("True when this package's Live mode has been checked against this model on real hardware.")]
        [SerializeField] bool m_VerifiedOnHardware = true;

        /// <summary>Name shown in the inspector and logs.</summary>
        public string DisplayName => m_DisplayName;

        /// <summary>Largest width the gripper accepts, in mm, before any fingertip offset.</summary>
        public double MaxWidthMm => m_MaxWidthMm;

        /// <summary>Largest gripping force the gripper accepts, in N.</summary>
        public double MaxForceN => m_MaxForceN;

        /// <summary>Finger speed used by Simulated mode, in mm/s.</summary>
        public double SimulatedSpeedMmPerSecond => m_SimulatedSpeedMmPerSecond;

        /// <summary>True when Live mode has been checked against this model on real hardware.</summary>
        public bool VerifiedOnHardware => m_VerifiedOnHardware;

        /// <summary>Creates an in-memory definition, for code and tests.</summary>
        public static GripperDefinition Create(string displayName, double maxWidthMm, double maxForceN,
                                               double simulatedSpeedMmPerSecond, bool verifiedOnHardware)
        {
            var definition = CreateInstance<GripperDefinition>();
            definition.name = displayName;
            definition.m_DisplayName = displayName;
            definition.m_MaxWidthMm = maxWidthMm;
            definition.m_MaxForceN = maxForceN;
            definition.m_SimulatedSpeedMmPerSecond = simulatedSpeedMmPerSecond;
            definition.m_VerifiedOnHardware = verifiedOnHardware;
            return definition;
        }

        /// <summary>In-memory RG6 definition: 160 mm, 120 N. Verified on hardware.</summary>
        public static GripperDefinition CreateRG6() => Create("RG6", 160.0, 120.0, 160.0, true);

        /// <summary>In-memory RG2 definition: 110 mm, 40 N. Same protocol as the RG6, not yet verified on hardware.</summary>
        public static GripperDefinition CreateRG2() => Create("RG2", 110.0, 40.0, 110.0, false);
    }
}
