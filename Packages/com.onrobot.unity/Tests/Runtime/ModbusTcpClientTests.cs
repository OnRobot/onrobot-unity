using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NUnit.Framework;
using OnRobot.Modbus;

namespace OnRobot.Tests
{
    /// <summary>ModbusTcpClient against the in-process mock server.</summary>
    public class ModbusTcpClientTests
    {
        MockModbusServer m_Server;

        [SetUp]
        public void SetUp() => m_Server = new MockModbusServer();

        [TearDown]
        public void TearDown() => m_Server.Dispose();

        ModbusTcpClient NewClient(int timeoutMs = 500) => new ModbusTcpClient("127.0.0.1", m_Server.Port, timeoutMs);

        [Test]
        public async Task ReadHoldingRegisters_ReturnsServerValues()
        {
            m_Server.SetRegister(10, 1234);
            m_Server.SetRegister(11, 0xFFFF);

            using (var client = NewClient())
            {
                await client.ConnectAsync();
                var values = await client.ReadHoldingRegistersAsync(65, 10, 2);
                Assert.That(values, Is.EqualTo(new ushort[] { 1234, 0xFFFF }));
            }
        }

        [Test]
        public async Task WriteSingleAndMultiple_AreReadBack()
        {
            using (var client = NewClient())
            {
                await client.ConnectAsync();
                await client.WriteSingleRegisterAsync(65, 20, 42);
                await client.WriteMultipleRegistersAsync(65, 30, new ushort[] { 1, 2, 3 });
                Assert.That(await client.ReadHoldingRegistersAsync(65, 20, 1), Is.EqualTo(new ushort[] { 42 }));
                Assert.That(await client.ReadHoldingRegistersAsync(65, 30, 3), Is.EqualTo(new ushort[] { 1, 2, 3 }));
            }
        }

        [Test]
        public async Task ExceptionResponse_ThrowsModbusExceptionAndKeepsConnection()
        {
            using (var client = NewClient())
            {
                await client.ConnectAsync();
                var e = Assert.ThrowsAsync<ModbusException>(() => client.ReadHoldingRegistersAsync(65, 1099, 5));
                Assert.That(e.ExceptionCode, Is.EqualTo(2));
                Assert.That(e.FunctionCode, Is.EqualTo(3));
                Assert.That(client.IsConnected, Is.True, "an exception response is a valid answer; the link stays up");
                Assert.That(await client.ReadHoldingRegistersAsync(65, 0, 1), Has.Length.EqualTo(1));
            }
        }

        [Test]
        public async Task WrongUnit_ThrowsGatewayException()
        {
            using (var client = NewClient())
            {
                await client.ConnectAsync();
                var e = Assert.ThrowsAsync<ModbusException>(() => client.ReadHoldingRegistersAsync(63, 0, 1));
                Assert.That(e.ExceptionCode, Is.EqualTo(11));
            }
        }

        [Test]
        public async Task SilentServer_TimesOutAndCloses()
        {
            using (var client = NewClient(timeoutMs: 200))
            {
                await client.ConnectAsync();
                m_Server.Silent = true;
                var started = DateTime.UtcNow;
                Assert.ThrowsAsync<TimeoutException>(() => client.ReadHoldingRegistersAsync(65, 0, 1));
                Assert.That((DateTime.UtcNow - started).TotalMilliseconds, Is.LessThan(2000));
                Assert.That(client.IsConnected, Is.False);
            }
        }

        [Test]
        public void ConnectToClosedPort_Fails()
        {
            // Windows retries a refused connection for about 2 s before reporting it, so a short
            // timeout may fire first: either way the connection fails with a clear exception.
            // Grab a free port and release it, so nothing listens there.
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            using (var client = new ModbusTcpClient("127.0.0.1", port, 1000))
            {
                Assert.ThrowsAsync(Is.InstanceOf<IOException>().Or.InstanceOf<TimeoutException>(), () => client.ConnectAsync());
                Assert.That(client.IsConnected, Is.False);
            }
        }

        [Test]
        public void RequestWithoutConnect_ThrowsIOException()
        {
            using (var client = NewClient())
                Assert.ThrowsAsync<IOException>(() => client.ReadHoldingRegistersAsync(65, 0, 1));
        }

        [Test]
        public async Task DroppedConnection_ThrowsIOExceptionAndReconnects()
        {
            using (var client = NewClient())
            {
                await client.ConnectAsync();
                m_Server.DropConnection();
                await Task.Delay(50);
                Assert.ThrowsAsync(Is.InstanceOf<IOException>().Or.InstanceOf<TimeoutException>(),
                    () => client.ReadHoldingRegistersAsync(65, 0, 1));
                Assert.That(client.IsConnected, Is.False);

                await client.ConnectAsync();
                Assert.That(await client.ReadHoldingRegistersAsync(65, 0, 1), Has.Length.EqualTo(1));
            }
        }
    }
}
