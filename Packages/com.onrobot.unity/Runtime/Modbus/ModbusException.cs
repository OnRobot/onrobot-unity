using System.IO;

namespace OnRobot.Modbus
{
    /// <summary>
    /// A Modbus exception response from the device (function code with the high bit set), or a
    /// response that does not match the request.
    /// </summary>
    public class ModbusException : IOException
    {
        /// <summary>Function code of the request that failed.</summary>
        public byte FunctionCode { get; }

        /// <summary>
        /// Modbus exception code from the device, or 0 when the response was malformed rather than
        /// an exception response. 1 illegal function, 2 illegal data address, 3 illegal data value,
        /// 4 server device failure, 6 server device busy, 10/11 gateway errors.
        /// </summary>
        public byte ExceptionCode { get; }

        /// <summary>Creates an exception for <paramref name="functionCode"/>.</summary>
        public ModbusException(byte functionCode, byte exceptionCode, string message)
            : base(message)
        {
            FunctionCode = functionCode;
            ExceptionCode = exceptionCode;
        }

        /// <summary>Human-readable name of a standard Modbus exception code.</summary>
        public static string Describe(byte exceptionCode)
        {
            switch (exceptionCode)
            {
                case 1: return "illegal function";
                case 2: return "illegal data address";
                case 3: return "illegal data value";
                case 4: return "server device failure";
                case 5: return "acknowledge";
                case 6: return "server device busy";
                case 10: return "gateway path unavailable";
                case 11: return "gateway target failed to respond";
                default: return $"exception code {exceptionCode}";
            }
        }
    }
}
