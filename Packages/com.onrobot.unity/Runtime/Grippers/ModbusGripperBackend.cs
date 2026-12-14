using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using OnRobot.Modbus;

namespace OnRobot.Grippers
{
    /// <summary>
    /// Drives a real RG2/RG6 through an OnRobot Compute Box over Modbus TCP.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A single background task owns the one connection the Compute Box allows. It polls the
    /// status block, writes only when a command arrives, and reconnects on its own. The main
    /// thread never waits on the network: <see cref="Submit"/> queues, <see cref="TryGetStatus"/>
    /// reads the latest snapshot.
    /// </para>
    /// <para>
    /// Safety-relevant behaviour:
    /// nothing is written on connect, so connecting never moves the gripper;
    /// the fingertip offset (register 1031) is never written;
    /// a new target during a motion is sent as stop, wait until not busy, then force and width,
    /// then grip, because the gripper ignores grip while busy;
    /// moves are refused while a safety circuit is latched.
    /// </para>
    /// </remarks>
    public sealed class ModbusGripperBackend : IGripperBackend
    {
        // A grip to the current width never raises busy; wait this long for busy before judging.
        const double k_AckTimeoutSeconds = 0.3;
        const double k_StopSettleSeconds = 1.0;

        readonly ModbusConnectionSettings m_Settings;
        readonly double m_ModelMaxWidthMm;
        readonly double m_MaxForceN;
        readonly byte m_Unit;
        readonly object m_Lock = new object();
        readonly Stopwatch m_Clock = Stopwatch.StartNew();
        readonly Func<ModbusConnectionSettings, ModbusTcpClient> m_ClientFactory;

        CancellationTokenSource m_Cancel;
        Task m_Loop;
        ModbusTcpClient m_Client;

        // Shared with the main thread, under m_Lock.
        GripperCommand? m_Pending;
        GripperStatus m_Published;
        bool m_PublishedChanged;

        // Owned by the I/O task.
        bool m_EverConnected;
        double m_ConnectedAt = double.NegativeInfinity;
        double m_FingertipOffsetMm;
        ActiveMotion m_Active;
        double m_TargetWidthMm = double.NaN;
        double m_TargetForceN = double.NaN;
        GripperMotionResult m_LastMotion;
        int m_FinishedMotions;
        string m_Message = string.Empty;
        string m_Error = string.Empty;

        sealed class ActiveMotion
        {
            public string Label;
            public double WidthMm;
            public double StartedAt;
            public bool SeenBusy;
        }

        /// <summary>Creates a backend. Does not connect until <see cref="Start"/>.</summary>
        /// <param name="settings">Connection settings; copied, so later edits do not affect this backend.</param>
        /// <param name="maxWidthMm">Model's largest width before fingertip offset, in mm.</param>
        /// <param name="maxForceN">Model's largest force, in N.</param>
        public ModbusGripperBackend(ModbusConnectionSettings settings, double maxWidthMm, double maxForceN)
            : this(settings, maxWidthMm, maxForceN, null) { }

        /// <summary>Creates a backend with a custom client factory, for tests.</summary>
        public ModbusGripperBackend(ModbusConnectionSettings settings, double maxWidthMm, double maxForceN,
                                    Func<ModbusConnectionSettings, ModbusTcpClient> clientFactory)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            var problem = settings.Validate();
            if (problem != null)
                throw new ArgumentException(problem, nameof(settings));

            m_Settings = settings.Clone();
            m_ModelMaxWidthMm = maxWidthMm;
            m_MaxForceN = maxForceN;
            m_Unit = (byte)m_Settings.UnitId;
            m_ClientFactory = clientFactory ?? (s => new ModbusTcpClient(s.Host, s.Port, s.TimeoutMilliseconds));
            m_Published = GripperStatus.Unknown(GripperConnectionState.Disconnected);
        }

        /// <summary>The Compute Box address in use.</summary>
        public string Description => $"Modbus {m_Settings.Host}:{m_Settings.Port} unit {m_Settings.UnitId}";

        double Now => m_Clock.Elapsed.TotalSeconds;

        double MaxWidthMm =>
            m_ModelMaxWidthMm - (m_Settings.UseFingertipOffset ? 2 * Math.Max(m_FingertipOffsetMm, 0.0) : 0.0);

        /// <inheritdoc/>
        public void Start()
        {
            if (m_Loop != null)
                throw new InvalidOperationException("already started");

            m_Cancel = new CancellationTokenSource();
            m_Client = m_ClientFactory(m_Settings);
            PublishDisconnected();
            m_Loop = Task.Run(() => RunAsync(m_Cancel.Token));
        }

        /// <inheritdoc/>
        public void Submit(GripperCommand command)
        {
            lock (m_Lock)
                m_Pending = command;   // latest wins; an unsent move is superseded
        }

        /// <inheritdoc/>
        public void Tick(double deltaSeconds) { }

        /// <inheritdoc/>
        public bool TryGetStatus(out GripperStatus status)
        {
            lock (m_Lock)
            {
                status = m_Published;
                var changed = m_PublishedChanged;
                m_PublishedChanged = false;
                return changed;
            }
        }

        /// <summary>Stops the I/O task and closes the connection. Waits at most about one second.</summary>
        public void Dispose()
        {
            if (m_Cancel == null)
                return;

            m_Cancel.Cancel();
            m_Client?.Close();   // aborts a pending read
            try
            {
                m_Loop?.Wait(TimeSpan.FromSeconds(1));
            }
            catch (AggregateException)
            {
                // The loop's own failure is already reported through the status.
            }

            m_Client?.Dispose();
            m_Cancel.Dispose();
            m_Cancel = null;
        }

        // ---- I/O task ----------------------------------------------------------------------

        async Task RunAsync(CancellationToken token)
        {
            var period = TimeSpan.FromSeconds(1.0 / m_Settings.PollRateHz);
            var reconnect = TimeSpan.FromSeconds(Math.Max(0.05, m_Settings.ReconnectSeconds));

            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (!m_Client.IsConnected)
                    {
                        if (!await TryConnectAsync(token).ConfigureAwait(false))
                        {
                            FailActive("no connection to the Compute Box");
                            PublishDisconnected();
                            await Task.Delay(reconnect, token).ConfigureAwait(false);
                            continue;
                        }
                    }

                    var started = Now;

                    GripperCommand? command;
                    lock (m_Lock)
                    {
                        command = m_Pending;
                        m_Pending = null;
                    }

                    if (command.HasValue)
                        await ExecuteAsync(command.Value, token).ConfigureAwait(false);

                    var block = await ReadBlockAsync(token).ConfigureAwait(false);
                    TrackActive(block);
                    Publish(block);

                    var rest = period - TimeSpan.FromSeconds(Now - started);
                    if (rest > TimeSpan.Zero)
                        await Task.Delay(rest, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e) when (!token.IsCancellationRequested)
                {
                    m_Client.Close();
                    m_Error = $"Modbus I/O failed: {e.Message}" +
                              (Now - m_ConnectedAt < 1.0
                                  ? ". The Compute Box accepts one Modbus TCP connection; is another client connected?"
                                  : string.Empty);
                    FailActive("connection lost");
                    PublishDisconnected();
                    try
                    {
                        await Task.Delay(reconnect, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
                catch (Exception)
                {
                    break;   // shutting down
                }
            }

            m_Client.Close();
            lock (m_Lock)
            {
                m_Published.Connection = GripperConnectionState.Disconnected;
                m_PublishedChanged = true;
            }
        }

        async Task<bool> TryConnectAsync(CancellationToken token)
        {
            try
            {
                await m_Client.ConnectAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                m_Error = $"cannot connect to {m_Settings.Host}:{m_Settings.Port}: {e.Message}";
                return false;
            }

            m_ConnectedAt = Now;
            m_Error = string.Empty;
            m_Message = $"connected to {m_Settings.Host}:{m_Settings.Port}" +
                        (m_EverConnected ? " (reconnected)" : string.Empty) + "; nothing written";
            m_EverConnected = true;
            return true;
        }

        async Task<RgStatusBlock> ReadBlockAsync(CancellationToken token)
        {
            var registers = await m_Client
                .ReadHoldingRegistersAsync(m_Unit, RgRegisters.StatusBlockStart, RgRegisters.StatusBlockCount, token)
                .ConfigureAwait(false);
            var block = RgProtocol.DecodeStatusBlock(registers);
            m_FingertipOffsetMm = block.FingertipOffsetMm;
            return block;
        }

        async Task ExecuteAsync(GripperCommand command, CancellationToken token)
        {
            var label = command.ToString();

            if (command.Kind == GripperCommandKind.Stop)
            {
                await m_Client.WriteSingleRegisterAsync(m_Unit, RgRegisters.Control, RgRegisters.ControlStop, token)
                    .ConfigureAwait(false);
                if (m_Active != null)
                    Finish(GripperMotionResult.Stopped);
                m_Active = null;
                m_Message = "stop sent";
                return;
            }

            var block = await ReadBlockAsync(token).ConfigureAwait(false);
            var width = Clamp(command.WidthMm, 0.0, MaxWidthMm);
            var force = Clamp(command.ForceN, 0.0, m_MaxForceN);

            if (block.SafetyActive)
            {
                Finish(GripperMotionResult.Rejected);
                m_Message = $"{label} refused: safety circuit active; power-cycle the tool";
                return;
            }

            if (block.Busy)
            {
                // The gripper ignores grip while busy: end the current motion first.
                await m_Client.WriteSingleRegisterAsync(m_Unit, RgRegisters.Control, RgRegisters.ControlStop, token)
                    .ConfigureAwait(false);
                var deadline = Now + k_StopSettleSeconds;
                while (block.Busy && Now < deadline)
                {
                    await Task.Delay(10, token).ConfigureAwait(false);
                    block = await ReadBlockAsync(token).ConfigureAwait(false);
                }

                if (block.Busy)
                {
                    m_Active = null;
                    Finish(GripperMotionResult.Failed);
                    m_Message = $"{label} not sent: gripper still busy {k_StopSettleSeconds:0.#} s after stop";
                    return;
                }
            }

            await m_Client.WriteMultipleRegistersAsync(m_Unit, RgRegisters.TargetForce,
                RgProtocol.EncodeTarget(force, width), token).ConfigureAwait(false);
            await m_Client.WriteSingleRegisterAsync(m_Unit, RgRegisters.Control,
                RgProtocol.GripControl(m_Settings.UseFingertipOffset), token).ConfigureAwait(false);

            m_TargetWidthMm = width;
            m_TargetForceN = force;
            m_Active = new ActiveMotion { Label = label, WidthMm = width, StartedAt = Now };
            m_LastMotion = GripperMotionResult.InProgress;
            m_Message = $"{width:0.0} mm @ {force:0.0} N sent";
        }

        void TrackActive(RgStatusBlock block)
        {
            var active = m_Active;
            if (active == null)
                return;

            if (block.Busy)
            {
                active.SeenBusy = true;
                return;
            }

            if (!active.SeenBusy && Now - active.StartedAt < k_AckTimeoutSeconds)
                return;

            m_Active = null;
            var width = block.Width(m_Settings.UseFingertipOffset);

            if (block.GripDetected)
            {
                Finish(GripperMotionResult.Gripped);
                m_Message = $"gripped at {width:0.0} mm";
            }
            else if (Math.Abs(width - active.WidthMm) <= m_Settings.WidthToleranceMm)
            {
                Finish(GripperMotionResult.Reached);
                m_Message = $"reached {width:0.0} mm";
            }
            else
            {
                Finish(GripperMotionResult.StoppedShort);
                m_Message = $"stopped at {width:0.0} mm, short of {active.WidthMm:0.0} mm, without grip";
            }
        }

        void Finish(GripperMotionResult result)
        {
            m_LastMotion = result;
            m_FinishedMotions++;
        }

        void FailActive(string why)
        {
            if (m_Active == null)
                return;

            Finish(GripperMotionResult.Failed);
            m_Message = $"{m_Active.Label}: {why}";
            m_Active = null;
        }

        void Publish(RgStatusBlock block)
        {
            var status = NewStatus(GripperConnectionState.Connected);
            status.HasWidth = true;
            status.WidthMm = block.Width(m_Settings.UseFingertipOffset);
            status.FingertipOffsetMm = block.FingertipOffsetMm;
            status.IsBusy = block.Busy;
            status.GripDetected = block.GripDetected;
            status.SafetyFault = block.S1Pushed || block.S1Triggered || block.S2Pushed || block.S2Triggered || block.SafetyError;
            status.SafetyLatched = block.SafetyActive;
            status.Error = block.SafetyActive ? "safety circuit active; power-cycle the tool to clear it" : string.Empty;
            Store(status);
        }

        void PublishDisconnected() =>
            Store(NewStatus(m_EverConnected ? GripperConnectionState.Reconnecting : GripperConnectionState.Connecting));

        GripperStatus NewStatus(GripperConnectionState connection)
        {
            var status = GripperStatus.Unknown(connection);
            status.MaxWidthMm = MaxWidthMm;
            status.FingertipOffsetMm = m_FingertipOffsetMm;
            status.TargetWidthMm = m_TargetWidthMm;
            status.TargetForceN = m_TargetForceN;
            status.LastMotion = m_LastMotion;
            status.FinishedMotions = m_FinishedMotions;
            status.Message = m_Message;
            status.Error = m_Error;
            return status;
        }

        void Store(GripperStatus status)
        {
            lock (m_Lock)
            {
                m_Published = status;
                m_PublishedChanged = true;
            }
        }

        static double Clamp(double value, double lower, double upper) =>
            double.IsNaN(value) ? lower : Math.Min(Math.Max(value, lower), upper);
    }
}
