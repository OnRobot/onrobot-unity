using System;
using UnityEngine;

namespace OnRobot.Grippers
{
    /// <summary>How to reach an RG gripper behind an OnRobot Compute Box over Modbus TCP.</summary>
    [Serializable]
    public class ModbusConnectionSettings
    {
        [Tooltip("IP address of the Compute Box. Factory default 192.168.1.1; check the Compute Box web client.")]
        [SerializeField] string m_Host = "192.168.1.1";

        [Tooltip("Modbus TCP port. 502 unless the Compute Box is configured otherwise.")]
        [SerializeField] int m_Port = 502;

        [Tooltip("Modbus unit (device) id. 65 for an RG on the Quick Changer.")]
        [SerializeField] int m_UnitId = RgRegisters.DefaultUnitId;

        [Tooltip("Upper bound on connecting and on every Modbus request, in milliseconds.")]
        [SerializeField] int m_TimeoutMilliseconds = 500;

        [Tooltip("How often the status block is read while connected, in Hz.")]
        [SerializeField] float m_PollRateHz = 50f;

        [Tooltip("Wait between reconnection attempts, in seconds.")]
        [SerializeField] float m_ReconnectSeconds = 1f;

        [Tooltip("Widths measured between the fingertips, using the fingertip offset configured on the Compute Box. " +
                 "Off: widths between the aluminium fingers.")]
        [SerializeField] bool m_UseFingertipOffset = true;

        [Tooltip("A motion that ends within this distance of its target counts as reached, in mm.")]
        [SerializeField] double m_WidthToleranceMm = 2.0;

        /// <summary>IP address or host name of the Compute Box.</summary>
        public string Host { get => m_Host; set => m_Host = value?.Trim(); }

        /// <summary>Modbus TCP port, normally 502.</summary>
        public int Port { get => m_Port; set => m_Port = value; }

        /// <summary>Modbus unit id, 65 for an RG on the Quick Changer.</summary>
        public int UnitId { get => m_UnitId; set => m_UnitId = value; }

        /// <summary>Upper bound on connecting and on every request, in milliseconds.</summary>
        public int TimeoutMilliseconds { get => m_TimeoutMilliseconds; set => m_TimeoutMilliseconds = value; }

        /// <summary>Status poll rate while connected, in Hz.</summary>
        public float PollRateHz { get => m_PollRateHz; set => m_PollRateHz = value; }

        /// <summary>Wait between reconnection attempts, in seconds.</summary>
        public float ReconnectSeconds { get => m_ReconnectSeconds; set => m_ReconnectSeconds = value; }

        /// <summary>Measure and command widths between the fingertips (with the Compute Box's fingertip offset).</summary>
        public bool UseFingertipOffset { get => m_UseFingertipOffset; set => m_UseFingertipOffset = value; }

        /// <summary>A motion that ends within this distance of its target counts as reached, in mm.</summary>
        public double WidthToleranceMm { get => m_WidthToleranceMm; set => m_WidthToleranceMm = value; }

        /// <summary>Returns a copy, so a running backend is not affected by later edits.</summary>
        public ModbusConnectionSettings Clone() => (ModbusConnectionSettings)MemberwiseClone();

        /// <summary>Returns a description of the first invalid setting, or null when all are valid.</summary>
        public string Validate()
        {
            if (string.IsNullOrWhiteSpace(m_Host) || Uri.CheckHostName(m_Host.Trim()) == UriHostNameType.Unknown)
                return $"'{m_Host}' is not a valid IP address or host name";
            if (m_Port < 1 || m_Port > 65535)
                return $"port {m_Port} is outside 1..65535";
            if (m_UnitId < 0 || m_UnitId > 255)
                return $"unit id {m_UnitId} is outside 0..255";
            if (m_TimeoutMilliseconds < 10)
                return "timeout must be at least 10 ms";
            if (!(m_PollRateHz > 0))
                return "poll rate must be above 0 Hz";
            return null;
        }
    }
}
