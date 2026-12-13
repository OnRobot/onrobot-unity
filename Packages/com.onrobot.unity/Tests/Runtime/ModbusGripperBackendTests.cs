using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using OnRobot.Grippers;
using OnRobot.Modbus;

namespace OnRobot.Tests
{
    /// <summary>ModbusGripperBackend against the mock Compute Box: the RG command sequence and connection handling.</summary>
    public class ModbusGripperBackendTests
    {
        MockModbusServer m_Server;
        ModbusGripperBackend m_Backend;

        [SetUp]
        public void SetUp() => m_Server = new MockModbusServer();

        [TearDown]
        public void TearDown()
        {
            m_Backend?.Dispose();
            m_Server.Dispose();
        }

        ModbusGripperBackend StartBackend(bool useFingertipOffset = true)
        {
            var settings = new ModbusConnectionSettings
            {
                Host = "127.0.0.1",
                Port = m_Server.Port,
                TimeoutMilliseconds = 300,
                PollRateHz = 100,
                ReconnectSeconds = 0.1f,
                UseFingertipOffset = useFingertipOffset,
            };
            m_Backend = new ModbusGripperBackend(settings, 160, 120);
            m_Backend.Start();
            return m_Backend;
        }

        GripperStatus Status
        {
            get
            {
                m_Backend.TryGetStatus(out var status);
                return status;
            }
        }

        async Task WaitFor(Func<GripperStatus, bool> condition, string what, int timeoutMs = 3000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (condition(Status))
                    return;
                await Task.Delay(10);
            }

            Assert.Fail($"timed out waiting for {what}; last status {Status.Connection}, width {Status.WidthMm}, " +
                        $"motion {Status.LastMotion}, message '{Status.Message}', error '{Status.Error}'");
        }

        [Test]
        public async Task Connect_ReadsStatusAndWritesNothing()
        {
            m_Server.WidthMm = 87.5;
            StartBackend();

            await WaitFor(s => s.Connection == GripperConnectionState.Connected && s.HasWidth, "connected");
            Assert.That(Status.WidthMm, Is.EqualTo(87.5).Within(0.05));
            await Task.Delay(100);
            Assert.That(m_Server.Writes, Is.Empty, "connecting must never write to the gripper");
        }

        [Test]
        public async Task Move_WritesForceAndWidthThenGripWithOffset_AndReachesTarget()
        {
            m_Server.WidthMm = 100;
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");

            m_Backend.Submit(GripperCommand.Move(40.0, 25.0));
            await WaitFor(s => s.LastMotion == GripperMotionResult.Reached, "reached");

            var writes = m_Server.Writes;
            Assert.That(writes.Length, Is.EqualTo(2), string.Join(" | ", writes));
            Assert.That(writes[0].Function, Is.EqualTo(ModbusTcpFrame.WriteMultipleRegisters));
            Assert.That(writes[0].Address, Is.EqualTo(RgRegisters.TargetForce));
            Assert.That(writes[0].Values, Is.EqualTo(new ushort[] { 250, 400 }));
            Assert.That(writes[1].Function, Is.EqualTo(ModbusTcpFrame.WriteSingleRegister));
            Assert.That(writes[1].Address, Is.EqualTo(RgRegisters.Control));
            Assert.That(writes[1].Values[0], Is.EqualTo(RgRegisters.ControlGripWithOffset));
            Assert.That(Status.WidthMm, Is.EqualTo(40.0).Within(0.05));
            Assert.That(Status.FinishedMotions, Is.EqualTo(1));
        }

        [Test]
        public async Task Move_WithoutFingertipOffset_UsesPlainGrip()
        {
            StartBackend(useFingertipOffset: false);
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");

            m_Backend.Submit(GripperCommand.Move(50.0, 20.0));
            await WaitFor(s => s.LastMotion == GripperMotionResult.Reached, "reached");
            Assert.That(m_Server.Writes.Last().Values[0], Is.EqualTo(RgRegisters.ControlGrip));
        }

        [Test]
        public async Task NewTargetWhileBusy_SendsStopFirst()
        {
            m_Server.WidthMm = 150;
            m_Server.SpeedMmPerSecond = 50;   // slow, so the first move is still running
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");

            m_Backend.Submit(GripperCommand.Move(0.0, 20.0));
            await WaitFor(s => s.IsBusy, "busy");
            m_Backend.Submit(GripperCommand.Move(120.0, 20.0));
            m_Server.SpeedMmPerSecond = 1000;
            await WaitFor(s => s.LastMotion == GripperMotionResult.Reached, "second move reached");

            var controls = m_Server.Writes.Where(w => w.Address == RgRegisters.Control).Select(w => w.Values[0]).ToArray();
            Assert.That(controls, Is.EqualTo(new[] { RgRegisters.ControlGripWithOffset, RgRegisters.ControlStop, RgRegisters.ControlGripWithOffset }));
            Assert.That(Status.WidthMm, Is.EqualTo(120.0).Within(0.05));
        }

        [Test]
        public async Task CloseOnObject_ReportsGripped()
        {
            m_Server.WidthMm = 100;
            m_Server.ObjectWidthMm = 60;
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");

            m_Backend.Submit(GripperCommand.Move(0.0, 40.0));
            await WaitFor(s => s.LastMotion == GripperMotionResult.Gripped, "gripped");
            Assert.That(Status.GripDetected, Is.True);
            Assert.That(Status.WidthMm, Is.EqualTo(60.0).Within(0.05));
        }

        [Test]
        public async Task Stop_WritesStopAndReportsStopped()
        {
            m_Server.WidthMm = 150;
            m_Server.SpeedMmPerSecond = 20;
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");

            m_Backend.Submit(GripperCommand.Move(0.0, 20.0));
            await WaitFor(s => s.IsBusy, "busy");
            m_Backend.Submit(GripperCommand.Stop());
            await WaitFor(s => s.LastMotion == GripperMotionResult.Stopped && !s.IsBusy, "stopped");
            Assert.That(m_Server.Writes.Last().Values[0], Is.EqualTo(RgRegisters.ControlStop));
        }

        [Test]
        public async Task SafetyLatched_RejectsMoveWithoutWriting()
        {
            m_Server.ExtraStatusBits = RgRegisters.StatusS1Triggered;
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");
            Assert.That(Status.SafetyLatched, Is.True);

            m_Backend.Submit(GripperCommand.Move(10.0, 20.0));
            await WaitFor(s => s.LastMotion == GripperMotionResult.Rejected, "rejected");
            Assert.That(m_Server.Writes, Is.Empty);
        }

        [Test]
        public async Task FingertipOffset_ReducesMaxWidthAndClampsTarget()
        {
            m_Server.FingertipOffsetMm = 5.0;
            m_Server.WidthMm = 100;
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");
            Assert.That(Status.MaxWidthMm, Is.EqualTo(150.0).Within(1e-6));
            Assert.That(Status.WidthMm, Is.EqualTo(90.0).Within(0.05), "width with offset is reported");

            m_Backend.Submit(GripperCommand.Move(200.0, 20.0));
            await WaitFor(s => s.LastMotion == GripperMotionResult.Reached, "reached");
            Assert.That(m_Server.Writes[0].Values[1], Is.EqualTo(1500));
        }

        [Test]
        public async Task DroppedConnection_Reconnects()
        {
            StartBackend();
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected");

            m_Server.DropConnection();
            await WaitFor(s => s.Connection == GripperConnectionState.Reconnecting, "reconnecting");
            await WaitFor(s => s.Connection == GripperConnectionState.Connected, "connected again");
            Assert.That(m_Server.ConnectionCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(m_Server.Writes, Is.Empty, "reconnecting must not write either");
        }

        [Test]
        public async Task NoServer_StaysConnectingWithError()
        {
            var port = m_Server.Port;
            m_Server.Dispose();
            m_Server = new MockModbusServer();   // TearDown disposes this one
            var settings = new ModbusConnectionSettings
            {
                Host = "127.0.0.1", Port = port, TimeoutMilliseconds = 200, ReconnectSeconds = 0.1f,
            };
            m_Backend = new ModbusGripperBackend(settings, 160, 120);
            m_Backend.Start();

            await WaitFor(s => !string.IsNullOrEmpty(s.Error), "connection error");
            Assert.That(Status.Connection, Is.EqualTo(GripperConnectionState.Connecting));
            Assert.That(Status.HasWidth, Is.False);
        }
    }
}
