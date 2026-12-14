using System;
using NUnit.Framework;
using OnRobot.Grippers;

namespace OnRobot.Tests
{
    /// <summary>RG register encoding and decoding.</summary>
    public class RgProtocolTests
    {
        static ushort[] Block(Action<Func<int, int>, ushort[]> fill)
        {
            var block = new ushort[RgRegisters.StatusBlockCount];
            fill(a => a - RgRegisters.StatusBlockStart, block);
            return block;
        }

        [Test]
        public void RegisterMap_MatchesManual()
        {
            Assert.That(RgRegisters.TargetForce, Is.EqualTo(0));
            Assert.That(RgRegisters.TargetWidth, Is.EqualTo(1));
            Assert.That(RgRegisters.Control, Is.EqualTo(2));
            Assert.That(RgRegisters.ControlGrip, Is.EqualTo(1));
            Assert.That(RgRegisters.ControlStop, Is.EqualTo(8));
            Assert.That(RgRegisters.ControlGripWithOffset, Is.EqualTo(16));
            Assert.That(RgRegisters.StatusBlockStart, Is.EqualTo(258));
            Assert.That(RgRegisters.StatusBlockStart + RgRegisters.StatusBlockCount - 1, Is.EqualTo(RgRegisters.ActualWidthWithOffset));
            Assert.That(RgRegisters.DefaultUnitId, Is.EqualTo(65));
        }

        [Test]
        public void DecodeStatusBlock_ScalesWidthsToMillimetres()
        {
            var block = Block((i, b) =>
            {
                b[i(RgRegisters.ActualWidth)] = 1234;           // 123.4 mm
                b[i(RgRegisters.ActualWidthWithOffset)] = 1100; // 110.0 mm
            });

            var status = RgProtocol.DecodeStatusBlock(block);
            Assert.That(status.WidthMm, Is.EqualTo(123.4).Within(1e-9));
            Assert.That(status.WidthWithOffsetMm, Is.EqualTo(110.0).Within(1e-9));
            Assert.That(status.Width(true), Is.EqualTo(110.0).Within(1e-9));
            Assert.That(status.Width(false), Is.EqualTo(123.4).Within(1e-9));
        }

        [Test]
        public void DecodeStatusBlock_FingertipOffsetAndDepthAreSigned()
        {
            var block = Block((i, b) =>
            {
                b[i(RgRegisters.FingertipOffset)] = unchecked((ushort)(short)-25); // -2.5 mm
                b[i(RgRegisters.ActualDepth)] = unchecked((ushort)(short)-100);
                b[i(RgRegisters.ActualRelativeDepth)] = 42;
            });

            var status = RgProtocol.DecodeStatusBlock(block);
            Assert.That(status.FingertipOffsetMm, Is.EqualTo(-2.5).Within(1e-9));
            Assert.That(status.DepthMm, Is.EqualTo(-10.0).Within(1e-9));
            Assert.That(status.RelativeDepthMm, Is.EqualTo(4.2).Within(1e-9));
        }

        [TestCase((ushort)0, false, false, false)]
        [TestCase(RgRegisters.StatusBusy, true, false, false)]
        [TestCase(RgRegisters.StatusGripDetected, false, true, false)]
        [TestCase(RgRegisters.StatusS1Pushed, false, false, false)]
        [TestCase(RgRegisters.StatusS1Triggered, false, false, true)]
        [TestCase(RgRegisters.StatusS2Triggered, false, false, true)]
        [TestCase(RgRegisters.StatusSafetyError, false, false, true)]
        public void DecodeStatusBlock_StatusBits(ushort bits, bool busy, bool grip, bool safetyActive)
        {
            var status = RgProtocol.DecodeStatusBlock(Block((i, b) => b[i(RgRegisters.Status)] = bits));
            Assert.That(status.StatusBits, Is.EqualTo(bits));
            Assert.That(status.Busy, Is.EqualTo(busy));
            Assert.That(status.GripDetected, Is.EqualTo(grip));
            Assert.That(status.SafetyActive, Is.EqualTo(safetyActive));
        }

        [Test]
        public void DecodeStatusBlock_AllBits()
        {
            var status = RgProtocol.DecodeStatusBlock(Block((i, b) => b[i(RgRegisters.Status)] = 0x7F));
            Assert.That(status.Busy && status.GripDetected && status.S1Pushed && status.S1Triggered &&
                        status.S2Pushed && status.S2Triggered && status.SafetyError, Is.True);
        }

        [Test]
        public void DecodeStatusBlock_RejectsWrongLength()
        {
            Assert.Throws<ArgumentException>(() => RgProtocol.DecodeStatusBlock(new ushort[17]));
            Assert.Throws<ArgumentNullException>(() => RgProtocol.DecodeStatusBlock(null));
        }

        [Test]
        public void EncodeTarget_ForceThenWidthInTenths()
        {
            Assert.That(RgProtocol.EncodeTarget(40.0, 80.0), Is.EqualTo(new ushort[] { 400, 800 }));
            Assert.That(RgProtocol.EncodeTarget(120.0, 160.0), Is.EqualTo(new ushort[] { 1200, 1600 }));
            Assert.That(RgProtocol.EncodeTarget(0.0, 0.0), Is.EqualTo(new ushort[] { 0, 0 }));
        }

        [TestCase(12.34, (ushort)123)]
        [TestCase(12.35, (ushort)124)]
        [TestCase(0.04, (ushort)0)]
        [TestCase(-5.0, (ushort)0)]
        [TestCase(1e9, ushort.MaxValue)]
        public void ToCounts_RoundsAndClamps(double millimetres, ushort expected)
        {
            Assert.That(RgProtocol.ToCounts(millimetres, RgProtocol.MillimetersPerCount), Is.EqualTo(expected));
        }

        [Test]
        public void ToCounts_RejectsNaN()
        {
            Assert.Throws<ArgumentException>(() => RgProtocol.ToCounts(double.NaN, 0.1));
        }

        [Test]
        public void GripControl_SelectsOffsetVariant()
        {
            Assert.That(RgProtocol.GripControl(true), Is.EqualTo(RgRegisters.ControlGripWithOffset));
            Assert.That(RgProtocol.GripControl(false), Is.EqualTo(RgRegisters.ControlGrip));
        }
    }
}
