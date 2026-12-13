using System;
using NUnit.Framework;
using OnRobot.Modbus;

namespace OnRobot.Tests
{
    /// <summary>Modbus TCP frame encoding and decoding, byte for byte.</summary>
    public class ModbusTcpFrameTests
    {
        [Test]
        public void ReadHoldingRegisters_RequestBytes()
        {
            var adu = ModbusTcpFrame.BuildAdu(0x0102, 65, ModbusTcpFrame.ReadHoldingRegistersPdu(258, 18));
            Assert.That(adu, Is.EqualTo(new byte[]
            {
                0x01, 0x02, // transaction id
                0x00, 0x00, // protocol id
                0x00, 0x06, // length: unit + 5 PDU bytes
                65,         // unit id
                3, 0x01, 0x02, 0x00, 0x12,
            }));
        }

        [Test]
        public void WriteSingleRegister_RequestBytes()
        {
            Assert.That(ModbusTcpFrame.WriteSingleRegisterPdu(2, 16), Is.EqualTo(new byte[] { 6, 0, 2, 0, 16 }));
        }

        [Test]
        public void WriteMultipleRegisters_RequestBytes()
        {
            Assert.That(ModbusTcpFrame.WriteMultipleRegistersPdu(0, new ushort[] { 400, 800 }),
                Is.EqualTo(new byte[] { 16, 0, 0, 0, 2, 4, 0x01, 0x90, 0x03, 0x20 }));
        }

        [Test]
        public void ParseHeader_ReadsFields()
        {
            ModbusTcpFrame.ParseHeader(new byte[] { 0xAB, 0xCD, 0, 0, 0, 7, 65 },
                out var tid, out var protocol, out var pduLength, out var unit);
            Assert.That(tid, Is.EqualTo(0xABCD));
            Assert.That(protocol, Is.EqualTo(0));
            Assert.That(pduLength, Is.EqualTo(6));
            Assert.That(unit, Is.EqualTo(65));
        }

        [Test]
        public void ParseReadResponse_DecodesBigEndianRegisters()
        {
            var values = ModbusTcpFrame.ParseReadHoldingRegistersResponse(new byte[] { 3, 4, 0x04, 0xD2, 0xFF, 0xFF }, 2);
            Assert.That(values, Is.EqualTo(new ushort[] { 1234, 0xFFFF }));
        }

        [Test]
        public void ParseReadResponse_BadByteCount_Throws()
        {
            var e = Assert.Throws<ModbusException>(() =>
                ModbusTcpFrame.ParseReadHoldingRegistersResponse(new byte[] { 3, 2, 0, 1 }, 2));
            Assert.That(e.ExceptionCode, Is.EqualTo(0));
        }

        [Test]
        public void ExceptionResponse_ThrowsWithCode()
        {
            var e = Assert.Throws<ModbusException>(() => ModbusTcpFrame.CheckResponse(16, new byte[] { 0x90, 2 }));
            Assert.That(e.FunctionCode, Is.EqualTo(16));
            Assert.That(e.ExceptionCode, Is.EqualTo(2));
            StringAssert.Contains("illegal data address", e.Message);
        }

        [Test]
        public void MismatchedFunction_Throws()
        {
            Assert.Throws<ModbusException>(() => ModbusTcpFrame.CheckResponse(6, new byte[] { 3, 0 }));
        }

        [Test]
        public void Counts_OutOfRange_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ModbusTcpFrame.ReadHoldingRegistersPdu(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ModbusTcpFrame.ReadHoldingRegistersPdu(0, 126));
            Assert.Throws<ArgumentOutOfRangeException>(() => ModbusTcpFrame.WriteMultipleRegistersPdu(0, new ushort[0]));
            Assert.Throws<ArgumentOutOfRangeException>(() => ModbusTcpFrame.WriteMultipleRegistersPdu(0, new ushort[124]));
        }
    }
}
