using System;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Modbus TCP register map of the OnRobot RG2 and RG6 behind a Compute Box.
    /// </summary>
    /// <remarks>
    /// Source: OnRobot user manual, section "Modbus TCP" (RG2/RG6 registers). The read side was
    /// verified against a live Compute Box with an RG6; the write side follows the manual.
    /// Widths are in 1/10 mm and forces in 1/10 N on the wire.
    /// </remarks>
    public static class RgRegisters
    {
        /// <summary>Default Modbus unit (device) id of an RG mounted through the Quick Changer.</summary>
        public const byte DefaultUnitId = 65;

        /// <summary>Target force, 1/10 N (write).</summary>
        public const ushort TargetForce = 0;

        /// <summary>Target width, 1/10 mm (write).</summary>
        public const ushort TargetWidth = 1;

        /// <summary>Control register (write): see <see cref="ControlGrip"/>, <see cref="ControlStop"/>, <see cref="ControlGripWithOffset"/>.</summary>
        public const ushort Control = 2;

        /// <summary>Set fingertip offset, 1/10 mm. This package never writes it; set it on the Compute Box.</summary>
        public const ushort SetFingertipOffset = 1031;

        /// <summary>Control value: move to the target width, measured without fingertip offset.</summary>
        public const ushort ControlGrip = 1;

        /// <summary>Control value: stop the current motion.</summary>
        public const ushort ControlStop = 8;

        /// <summary>Control value: move to the target width, measured between the fingertips (with offset).</summary>
        public const ushort ControlGripWithOffset = 16;

        /// <summary>First register of the status block (read as one block).</summary>
        public const ushort StatusBlockStart = 258;

        /// <summary>Number of registers in the status block, 258..275.</summary>
        public const ushort StatusBlockCount = 18;

        /// <summary>Fingertip offset, 1/10 mm, signed (read).</summary>
        public const ushort FingertipOffset = 258;

        /// <summary>Actual depth, 1/10 mm, signed (read).</summary>
        public const ushort ActualDepth = 263;

        /// <summary>Actual relative depth, 1/10 mm, signed (read).</summary>
        public const ushort ActualRelativeDepth = 264;

        /// <summary>Actual width without fingertip offset, 1/10 mm (read).</summary>
        public const ushort ActualWidth = 267;

        /// <summary>Status bits (read): see the <c>Status*</c> masks.</summary>
        public const ushort Status = 268;

        /// <summary>Actual width with fingertip offset, 1/10 mm (read).</summary>
        public const ushort ActualWidthWithOffset = 275;

        /// <summary>Status bit: a motion is in progress. Grip commands are ignored while set.</summary>
        public const ushort StatusBusy = 1 << 0;

        /// <summary>Status bit: an object is gripped (the motion stopped on force).</summary>
        public const ushort StatusGripDetected = 1 << 1;

        /// <summary>Status bit: safety switch 1 pushed.</summary>
        public const ushort StatusS1Pushed = 1 << 2;

        /// <summary>Status bit: safety circuit 1 triggered (power-cycle the tool to clear).</summary>
        public const ushort StatusS1Triggered = 1 << 3;

        /// <summary>Status bit: safety switch 2 pushed.</summary>
        public const ushort StatusS2Pushed = 1 << 4;

        /// <summary>Status bit: safety circuit 2 triggered (power-cycle the tool to clear).</summary>
        public const ushort StatusS2Triggered = 1 << 5;

        /// <summary>Status bit: safety error (power-cycle the tool to clear).</summary>
        public const ushort StatusSafetyError = 1 << 6;
    }

    /// <summary>Decoded RG status block (registers 258..275), in millimetres.</summary>
    public readonly struct RgStatusBlock
    {
        /// <summary>Creates a status block from decoded values.</summary>
        public RgStatusBlock(double fingertipOffsetMm, double depthMm, double relativeDepthMm,
                             double widthMm, double widthWithOffsetMm, ushort statusBits)
        {
            FingertipOffsetMm = fingertipOffsetMm;
            DepthMm = depthMm;
            RelativeDepthMm = relativeDepthMm;
            WidthMm = widthMm;
            WidthWithOffsetMm = widthWithOffsetMm;
            StatusBits = statusBits;
        }

        /// <summary>Fingertip offset configured on the Compute Box, in mm. Can be negative.</summary>
        public double FingertipOffsetMm { get; }

        /// <summary>Actual depth, in mm.</summary>
        public double DepthMm { get; }

        /// <summary>Actual relative depth, in mm.</summary>
        public double RelativeDepthMm { get; }

        /// <summary>Width between the aluminium fingers (without fingertip offset), in mm.</summary>
        public double WidthMm { get; }

        /// <summary>Width between the fingertips (with fingertip offset), in mm.</summary>
        public double WidthWithOffsetMm { get; }

        /// <summary>Raw status register 268.</summary>
        public ushort StatusBits { get; }

        /// <summary>A motion is in progress.</summary>
        public bool Busy => (StatusBits & RgRegisters.StatusBusy) != 0;

        /// <summary>An object is gripped.</summary>
        public bool GripDetected => (StatusBits & RgRegisters.StatusGripDetected) != 0;

        /// <summary>Safety switch 1 pushed.</summary>
        public bool S1Pushed => (StatusBits & RgRegisters.StatusS1Pushed) != 0;

        /// <summary>Safety circuit 1 triggered.</summary>
        public bool S1Triggered => (StatusBits & RgRegisters.StatusS1Triggered) != 0;

        /// <summary>Safety switch 2 pushed.</summary>
        public bool S2Pushed => (StatusBits & RgRegisters.StatusS2Pushed) != 0;

        /// <summary>Safety circuit 2 triggered.</summary>
        public bool S2Triggered => (StatusBits & RgRegisters.StatusS2Triggered) != 0;

        /// <summary>Safety error.</summary>
        public bool SafetyError => (StatusBits & RgRegisters.StatusSafetyError) != 0;

        /// <summary>
        /// A latched safety condition that blocks motion until the tool is power-cycled
        /// (S1/S2 triggered or safety error).
        /// </summary>
        public bool SafetyActive => S1Triggered || S2Triggered || SafetyError;

        /// <summary>Width in mm, with or without fingertip offset.</summary>
        public double Width(bool withFingertipOffset) => withFingertipOffset ? WidthWithOffsetMm : WidthMm;
    }

    /// <summary>Encoding and decoding of RG register values. Pure functions with no I/O.</summary>
    public static class RgProtocol
    {
        /// <summary>Millimetres per width register count.</summary>
        public const double MillimetersPerCount = 0.1;

        /// <summary>Newtons per force register count.</summary>
        public const double NewtonsPerCount = 0.1;

        /// <summary>Decodes the 18-register status block read from <see cref="RgRegisters.StatusBlockStart"/>.</summary>
        public static RgStatusBlock DecodeStatusBlock(ushort[] block)
        {
            if (block == null)
                throw new ArgumentNullException(nameof(block));
            if (block.Length != RgRegisters.StatusBlockCount)
                throw new ArgumentException($"expected {RgRegisters.StatusBlockCount} registers, got {block.Length}", nameof(block));

            ushort Reg(ushort address) => block[address - RgRegisters.StatusBlockStart];

            return new RgStatusBlock(
                fingertipOffsetMm: (short)Reg(RgRegisters.FingertipOffset) * MillimetersPerCount,
                depthMm: (short)Reg(RgRegisters.ActualDepth) * MillimetersPerCount,
                relativeDepthMm: (short)Reg(RgRegisters.ActualRelativeDepth) * MillimetersPerCount,
                widthMm: Reg(RgRegisters.ActualWidth) * MillimetersPerCount,
                widthWithOffsetMm: Reg(RgRegisters.ActualWidthWithOffset) * MillimetersPerCount,
                statusBits: Reg(RgRegisters.Status));
        }

        /// <summary>
        /// Encodes a target force and width as the values of registers 0 and 1, for one
        /// write-multiple starting at <see cref="RgRegisters.TargetForce"/>. Values are rounded to
        /// the nearest 1/10 and clamped to 0..65535; clamp to the gripper's range before calling.
        /// </summary>
        public static ushort[] EncodeTarget(double forceN, double widthMm) =>
            new[] { ToCounts(forceN, NewtonsPerCount), ToCounts(widthMm, MillimetersPerCount) };

        /// <summary>Control value that starts a motion to the target written in registers 0 and 1.</summary>
        public static ushort GripControl(bool useFingertipOffset) =>
            useFingertipOffset ? RgRegisters.ControlGripWithOffset : RgRegisters.ControlGrip;

        /// <summary>Converts a value to register counts at <paramref name="unitsPerCount"/>, rounded and clamped.</summary>
        public static ushort ToCounts(double value, double unitsPerCount)
        {
            if (double.IsNaN(value))
                throw new ArgumentException("value is NaN", nameof(value));

            // Round off binary representation error first (12.35 / 0.1 is 123.4999...), then to whole counts.
            var counts = Math.Round(Math.Round(value / unitsPerCount, 6), MidpointRounding.AwayFromZero);
            return (ushort)Math.Max(0.0, Math.Min(ushort.MaxValue, counts));
        }
    }
}
