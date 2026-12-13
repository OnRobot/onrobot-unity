using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OnRobot.Grippers;
using OnRobot.Modbus;

namespace OnRobot.Tests
{
    /// <summary>
    /// In-process Modbus TCP server on the loopback interface that behaves like an OnRobot Compute
    /// Box with an RG gripper, for tests without hardware. Like the real box it serves one client
    /// at a time, ignores grip while busy, and reports widths in 1/10 mm.
    /// </summary>
    public sealed class MockModbusServer : IDisposable
    {
        /// <summary>One request the server received.</summary>
        public readonly struct Request
        {
            public Request(byte unit, byte function, ushort address, ushort[] values)
            {
                Unit = unit;
                Function = function;
                Address = address;
                Values = values;
            }

            public byte Unit { get; }
            public byte Function { get; }
            public ushort Address { get; }
            public ushort[] Values { get; }
            public bool IsWrite => Function == ModbusTcpFrame.WriteSingleRegister || Function == ModbusTcpFrame.WriteMultipleRegisters;

            public override string ToString() =>
                $"unit {Unit} fc{Function} @{Address} [{(Values == null ? "" : string.Join(",", Values))}]";
        }

        const int k_RegisterCount = 1100;

        readonly TcpListener m_Listener;
        readonly CancellationTokenSource m_Cancel = new CancellationTokenSource();
        readonly object m_Lock = new object();
        readonly ushort[] m_Registers = new ushort[k_RegisterCount];
        readonly List<Request> m_Requests = new List<Request>();
        readonly Stopwatch m_Clock = Stopwatch.StartNew();
        TcpClient m_Active;
        readonly Task m_AcceptLoop;

        // Simulated motion, in counts (1/10 mm), widths without fingertip offset.
        bool m_Moving;
        double m_MoveStartAt;
        double m_MoveFrom;
        double m_MoveTo;
        double m_GripAt = double.NaN;

        /// <summary>Starts listening on 127.0.0.1 on a free port.</summary>
        public MockModbusServer(byte unitId = RgRegisters.DefaultUnitId)
        {
            UnitId = unitId;
            m_Listener = new TcpListener(IPAddress.Loopback, 0);
            m_Listener.Start();
            Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
            WidthMm = 100.0;
            m_AcceptLoop = Task.Run(AcceptLoopAsync);
        }

        /// <summary>Port the server listens on.</summary>
        public int Port { get; }

        /// <summary>Unit id the gripper answers on. Other ids get exception 11 (gateway target failed to respond).</summary>
        public byte UnitId { get; }

        /// <summary>Finger speed, in mm/s.</summary>
        public double SpeedMmPerSecond { get; set; } = 400.0;

        /// <summary>When true, requests are read but never answered (to test timeouts).</summary>
        public bool Silent { get; set; }

        /// <summary>Number of connections accepted so far.</summary>
        public int ConnectionCount { get; private set; }

        /// <summary>Width of an object between the fingers, in mm (without offset), or NaN for none.</summary>
        public double ObjectWidthMm
        {
            get { lock (m_Lock) return m_GripAt / 10.0; }
            set { lock (m_Lock) m_GripAt = value * 10.0; }
        }

        /// <summary>Current width without fingertip offset, in mm.</summary>
        public double WidthMm
        {
            get { lock (m_Lock) { Advance(); return m_Registers[RgRegisters.ActualWidth] / 10.0; } }
            set { lock (m_Lock) { m_Moving = false; SetWidthCounts(value * 10.0); SetStatusBit(RgRegisters.StatusBusy, false); } }
        }

        /// <summary>Raw status bits; set safety bits here to test safety handling.</summary>
        public ushort ExtraStatusBits { get; set; }

        /// <summary>Fingertip offset reported in register 258, in mm.</summary>
        public double FingertipOffsetMm
        {
            get { lock (m_Lock) return (short)m_Registers[RgRegisters.FingertipOffset] / 10.0; }
            set { lock (m_Lock) { m_Registers[RgRegisters.FingertipOffset] = unchecked((ushort)(short)Math.Round(value * 10)); SetWidthCounts(m_Registers[RgRegisters.ActualWidth]); } }
        }

        /// <summary>Copy of all requests received so far.</summary>
        public Request[] Requests
        {
            get { lock (m_Lock) return m_Requests.ToArray(); }
        }

        /// <summary>Copy of the write requests received so far.</summary>
        public Request[] Writes => Array.FindAll(Requests, r => r.IsWrite);

        /// <summary>Reads a holding register.</summary>
        public ushort GetRegister(int address)
        {
            lock (m_Lock)
            {
                Advance();
                return m_Registers[address];
            }
        }

        /// <summary>Sets a holding register.</summary>
        public void SetRegister(int address, ushort value)
        {
            lock (m_Lock)
                m_Registers[address] = value;
        }

        /// <summary>Closes the current client connection, as a pulled cable would.</summary>
        public void DropConnection()
        {
            lock (m_Lock)
            {
                m_Active?.Close();
                m_Active = null;
            }
        }

        /// <summary>Stops the server.</summary>
        public void Dispose()
        {
            m_Cancel.Cancel();
            m_Listener.Stop();
            DropConnection();
            try { m_AcceptLoop.Wait(1000); }
            catch (AggregateException) { }
            m_Cancel.Dispose();
        }

        async Task AcceptLoopAsync()
        {
            while (!m_Cancel.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await m_Listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (Exception)
                {
                    return;   // listener stopped
                }

                lock (m_Lock)
                {
                    // The Compute Box serves one Modbus client: refuse a second one.
                    if (m_Active != null && m_Active.Connected)
                    {
                        client.Close();
                        continue;
                    }

                    m_Active = client;
                    ConnectionCount++;
                }

                _ = Task.Run(() => ServeAsync(client));
            }
        }

        async Task ServeAsync(TcpClient client)
        {
            try
            {
                using (client)
                {
                    var stream = client.GetStream();
                    while (!m_Cancel.IsCancellationRequested)
                    {
                        var header = await ReadExactlyAsync(stream, ModbusTcpFrame.HeaderLength).ConfigureAwait(false);
                        ModbusTcpFrame.ParseHeader(header, out var tid, out _, out var length, out var unit);
                        var pdu = await ReadExactlyAsync(stream, length).ConfigureAwait(false);

                        var response = Handle(unit, pdu);
                        if (Silent)
                            continue;

                        var adu = ModbusTcpFrame.BuildAdu(tid, unit, response);
                        await stream.WriteAsync(adu, 0, adu.Length).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception)
            {
                // Client went away or server stopped.
            }
            finally
            {
                lock (m_Lock)
                {
                    if (m_Active == client)
                        m_Active = null;
                }
            }
        }

        byte[] Handle(byte unit, byte[] pdu)
        {
            var function = pdu[0];
            lock (m_Lock)
            {
                Advance();

                if (unit != UnitId)
                    return Exception(function, 11);

                switch (function)
                {
                    case ModbusTcpFrame.ReadHoldingRegisters:
                    {
                        var address = U16(pdu, 1);
                        var count = U16(pdu, 3);
                        m_Requests.Add(new Request(unit, function, address, null));
                        if (count < 1 || count > 125 || address + count > k_RegisterCount)
                            return Exception(function, 2);

                        var response = new byte[2 + 2 * count];
                        response[0] = function;
                        response[1] = (byte)(2 * count);
                        for (var i = 0; i < count; ++i)
                        {
                            var value = m_Registers[address + i];
                            if (address + i == RgRegisters.Status)
                                value |= ExtraStatusBits;
                            response[2 + 2 * i] = (byte)(value >> 8);
                            response[3 + 2 * i] = (byte)value;
                        }

                        return response;
                    }
                    case ModbusTcpFrame.WriteSingleRegister:
                    {
                        var address = U16(pdu, 1);
                        var value = U16(pdu, 3);
                        m_Requests.Add(new Request(unit, function, address, new[] { value }));
                        if (address >= k_RegisterCount)
                            return Exception(function, 2);
                        Write(address, value);
                        return (byte[])pdu.Clone();
                    }
                    case ModbusTcpFrame.WriteMultipleRegisters:
                    {
                        var address = U16(pdu, 1);
                        var count = U16(pdu, 3);
                        var values = new ushort[count];
                        for (var i = 0; i < count; ++i)
                            values[i] = U16(pdu, 6 + 2 * i);
                        m_Requests.Add(new Request(unit, function, address, values));
                        if (address + count > k_RegisterCount)
                            return Exception(function, 2);
                        for (var i = 0; i < count; ++i)
                            Write((ushort)(address + i), values[i]);
                        return new[] { function, pdu[1], pdu[2], pdu[3], pdu[4] };
                    }
                    default:
                        return Exception(function, 1);
                }
            }
        }

        void Write(ushort address, ushort value)
        {
            m_Registers[address] = value;
            if (address != RgRegisters.Control)
                return;

            if (value == RgRegisters.ControlStop)
            {
                m_Moving = false;
                SetStatusBit(RgRegisters.StatusBusy, false);
                return;
            }

            if (value != RgRegisters.ControlGrip && value != RgRegisters.ControlGripWithOffset)
                return;

            // The real gripper ignores grip while busy.
            if ((m_Registers[RgRegisters.Status] & RgRegisters.StatusBusy) != 0)
                return;

            var target = (double)m_Registers[RgRegisters.TargetWidth];
            if (value == RgRegisters.ControlGripWithOffset)
                target += 2 * (short)m_Registers[RgRegisters.FingertipOffset];

            var current = (double)m_Registers[RgRegisters.ActualWidth];
            SetStatusBit(RgRegisters.StatusGripDetected, false);
            if (Math.Abs(target - current) < 0.5)
                return;   // already there: never raises busy

            m_Moving = true;
            m_MoveStartAt = m_Clock.Elapsed.TotalSeconds;
            m_MoveFrom = current;
            m_MoveTo = target;
            SetStatusBit(RgRegisters.StatusBusy, true);
        }

        void Advance()
        {
            if (!m_Moving)
                return;

            var elapsed = m_Clock.Elapsed.TotalSeconds - m_MoveStartAt;
            var travelled = elapsed * SpeedMmPerSecond * 10.0;
            var direction = Math.Sign(m_MoveTo - m_MoveFrom);
            var width = m_MoveFrom + direction * travelled;

            if (direction < 0 && !double.IsNaN(m_GripAt) && m_MoveFrom >= m_GripAt && width <= m_GripAt)
            {
                SetWidthCounts(m_GripAt);
                m_Moving = false;
                SetStatusBit(RgRegisters.StatusBusy, false);
                SetStatusBit(RgRegisters.StatusGripDetected, true);
                return;
            }

            if ((direction > 0 && width >= m_MoveTo) || (direction < 0 && width <= m_MoveTo) || direction == 0)
            {
                SetWidthCounts(m_MoveTo);
                m_Moving = false;
                SetStatusBit(RgRegisters.StatusBusy, false);
                return;
            }

            SetWidthCounts(width);
        }

        void SetWidthCounts(double counts)
        {
            var width = (ushort)Math.Max(0, Math.Round(counts));
            m_Registers[RgRegisters.ActualWidth] = width;
            var offset = (short)m_Registers[RgRegisters.FingertipOffset];
            m_Registers[RgRegisters.ActualWidthWithOffset] = (ushort)Math.Max(0, width - 2 * offset);
        }

        void SetStatusBit(ushort bit, bool on)
        {
            if (on)
                m_Registers[RgRegisters.Status] |= bit;
            else
                m_Registers[RgRegisters.Status] &= (ushort)~bit;
        }

        static byte[] Exception(byte function, byte code) => new[] { (byte)(function | 0x80), code };

        static ushort U16(byte[] b, int i) => (ushort)((b[i] << 8) | b[i + 1]);

        static async Task<byte[]> ReadExactlyAsync(NetworkStream stream, int size)
        {
            var buffer = new byte[size];
            var read = 0;
            while (read < size)
            {
                var n = await stream.ReadAsync(buffer, read, size - read).ConfigureAwait(false);
                if (n == 0)
                    throw new IOException("closed");
                read += n;
            }

            return buffer;
        }
    }
}
