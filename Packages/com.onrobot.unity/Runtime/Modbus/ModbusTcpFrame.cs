using System;

namespace OnRobot.Modbus
{
    /// <summary>
    /// Encodes and decodes Modbus TCP frames (MBAP header plus PDU) for the function codes this
    /// package uses: 3 (read holding registers), 6 (write single register) and 16 (write multiple
    /// registers). Pure functions with no I/O, so they can be unit tested.
    /// </summary>
    public static class ModbusTcpFrame
    {
        /// <summary>Read holding registers.</summary>
        public const byte ReadHoldingRegisters = 3;

        /// <summary>Write single register.</summary>
        public const byte WriteSingleRegister = 6;

        /// <summary>Write multiple registers.</summary>
        public const byte WriteMultipleRegisters = 16;

        /// <summary>Length of the MBAP header in bytes.</summary>
        public const int HeaderLength = 7;

        /// <summary>Most registers one read may request (Modbus specification).</summary>
        public const int MaxReadCount = 125;

        /// <summary>Most registers one write-multiple may carry (Modbus specification).</summary>
        public const int MaxWriteCount = 123;

        /// <summary>Builds the PDU of a function 3 request.</summary>
        public static byte[] ReadHoldingRegistersPdu(ushort address, ushort count)
        {
            if (count < 1 || count > MaxReadCount)
                throw new ArgumentOutOfRangeException(nameof(count), count, $"must be 1..{MaxReadCount}");

            return new[] { ReadHoldingRegisters, Hi(address), Lo(address), Hi(count), Lo(count) };
        }

        /// <summary>Builds the PDU of a function 6 request.</summary>
        public static byte[] WriteSingleRegisterPdu(ushort address, ushort value) =>
            new[] { WriteSingleRegister, Hi(address), Lo(address), Hi(value), Lo(value) };

        /// <summary>Builds the PDU of a function 16 request.</summary>
        public static byte[] WriteMultipleRegistersPdu(ushort address, ushort[] values)
        {
            if (values == null)
                throw new ArgumentNullException(nameof(values));
            if (values.Length < 1 || values.Length > MaxWriteCount)
                throw new ArgumentOutOfRangeException(nameof(values), values.Length, $"must hold 1..{MaxWriteCount} values");

            var pdu = new byte[6 + 2 * values.Length];
            pdu[0] = WriteMultipleRegisters;
            pdu[1] = Hi(address);
            pdu[2] = Lo(address);
            pdu[3] = Hi((ushort)values.Length);
            pdu[4] = Lo((ushort)values.Length);
            pdu[5] = (byte)(2 * values.Length);
            for (var i = 0; i < values.Length; ++i)
            {
                pdu[6 + 2 * i] = Hi(values[i]);
                pdu[7 + 2 * i] = Lo(values[i]);
            }

            return pdu;
        }

        /// <summary>Wraps a PDU in an MBAP header (protocol id 0).</summary>
        public static byte[] BuildAdu(ushort transactionId, byte unitId, byte[] pdu)
        {
            if (pdu == null)
                throw new ArgumentNullException(nameof(pdu));

            var frame = new byte[HeaderLength + pdu.Length];
            frame[0] = Hi(transactionId);
            frame[1] = Lo(transactionId);
            frame[4] = Hi((ushort)(pdu.Length + 1));
            frame[5] = Lo((ushort)(pdu.Length + 1));
            frame[6] = unitId;
            Buffer.BlockCopy(pdu, 0, frame, HeaderLength, pdu.Length);
            return frame;
        }

        /// <summary>
        /// Reads an MBAP header. <paramref name="pduLength"/> is the number of bytes that follow
        /// the header (the length field minus the unit id byte).
        /// </summary>
        public static void ParseHeader(byte[] header, out ushort transactionId, out ushort protocolId,
                                       out int pduLength, out byte unitId)
        {
            if (header == null || header.Length < HeaderLength)
                throw new ArgumentException("MBAP header must be 7 bytes", nameof(header));

            transactionId = (ushort)((header[0] << 8) | header[1]);
            protocolId = (ushort)((header[2] << 8) | header[3]);
            pduLength = ((header[4] << 8) | header[5]) - 1;
            unitId = header[6];
        }

        /// <summary>
        /// Checks that a response PDU answers <paramref name="functionCode"/>. Throws
        /// <see cref="ModbusException"/> for an exception response or a mismatched function.
        /// </summary>
        public static void CheckResponse(byte functionCode, byte[] responsePdu)
        {
            if (responsePdu == null || responsePdu.Length < 1)
                throw new ModbusException(functionCode, 0, $"function {functionCode}: empty response");

            if (responsePdu[0] == (byte)(functionCode | 0x80))
            {
                var code = responsePdu.Length > 1 ? responsePdu[1] : (byte)0;
                throw new ModbusException(functionCode, code,
                    $"function {functionCode}: device answered {ModbusException.Describe(code)}");
            }

            if (responsePdu[0] != functionCode)
                throw new ModbusException(functionCode, 0, $"function {functionCode} answered as function {responsePdu[0]}");
        }

        /// <summary>Decodes the response PDU of a function 3 request for <paramref name="count"/> registers.</summary>
        public static ushort[] ParseReadHoldingRegistersResponse(byte[] responsePdu, ushort count)
        {
            CheckResponse(ReadHoldingRegisters, responsePdu);

            if (responsePdu.Length < 2 || responsePdu[1] != 2 * count || responsePdu.Length < 2 + 2 * count)
                throw new ModbusException(ReadHoldingRegisters, 0, $"read of {count} registers: bad byte count");

            var values = new ushort[count];
            for (var i = 0; i < count; ++i)
                values[i] = (ushort)((responsePdu[2 + 2 * i] << 8) | responsePdu[3 + 2 * i]);
            return values;
        }

        static byte Hi(ushort v) => (byte)(v >> 8);
        static byte Lo(ushort v) => (byte)(v & 0xFF);
    }
}
