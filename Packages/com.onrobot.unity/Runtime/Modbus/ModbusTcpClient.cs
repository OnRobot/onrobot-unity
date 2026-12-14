using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace OnRobot.Modbus
{
    /// <summary>
    /// Asynchronous Modbus TCP client, with no dependencies beyond the .NET base library.
    /// Supports function codes 3, 6 and 16, which are all an OnRobot Compute Box needs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every call is bounded by <see cref="TimeoutMilliseconds"/>. When a call times out, fails or
    /// is cancelled, the connection is closed, because a late response would otherwise be read as
    /// the answer to the next request. Reconnect with <see cref="ConnectAsync"/>.
    /// </para>
    /// <para>
    /// Calls are serialized internally (one transaction in flight at a time), so the client can
    /// be shared, but it is meant to be owned by a single polling loop. No method touches the
    /// Unity API and all continuations run on the thread pool, so it is safe to use off the
    /// main thread and never blocks it.
    /// </para>
    /// </remarks>
    public sealed class ModbusTcpClient : IDisposable
    {
        readonly SemaphoreSlim m_Gate = new SemaphoreSlim(1, 1);
        readonly object m_SocketLock = new object();
        TcpClient m_Client;
        NetworkStream m_Stream;
        ushort m_TransactionId;
        bool m_Disposed;

        /// <summary>Creates a client for <paramref name="host"/>:<paramref name="port"/>. Does not connect.</summary>
        /// <param name="host">IP address or host name of the Modbus server, such as the Compute Box.</param>
        /// <param name="port">TCP port, 502 for Modbus TCP.</param>
        /// <param name="timeoutMilliseconds">Upper bound on connecting and on every request.</param>
        public ModbusTcpClient(string host, int port = 502, int timeoutMilliseconds = 1000)
        {
            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException("host is required", nameof(host));
            if (port < 1 || port > 65535)
                throw new ArgumentOutOfRangeException(nameof(port));
            if (timeoutMilliseconds < 1)
                throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds));

            Host = host.Trim();
            Port = port;
            TimeoutMilliseconds = timeoutMilliseconds;
        }

        /// <summary>Server address.</summary>
        public string Host { get; }

        /// <summary>Server TCP port.</summary>
        public int Port { get; }

        /// <summary>Upper bound on connecting and on every request, in milliseconds.</summary>
        public int TimeoutMilliseconds { get; }

        /// <summary>True between a successful <see cref="ConnectAsync"/> and the next close or failure.</summary>
        public bool IsConnected
        {
            get
            {
                lock (m_SocketLock)
                    return m_Stream != null;
            }
        }

        /// <summary>
        /// Opens the TCP connection, closing any previous one first. Throws
        /// <see cref="TimeoutException"/> or <see cref="IOException"/> when the server cannot be reached.
        /// </summary>
        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            Close();

            var client = new TcpClient { NoDelay = true };
            try
            {
                var connect = client.ConnectAsync(Host, Port);
                var timeout = Task.Delay(TimeoutMilliseconds, cancellationToken);
                var finished = await Task.WhenAny(connect, timeout).ConfigureAwait(false);

                if (finished != connect)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new TimeoutException($"no answer within {TimeoutMilliseconds} ms");
                }

                await connect.ConfigureAwait(false);   // surfaces a refused connection
            }
            catch (SocketException e)
            {
                client.Dispose();
                throw new IOException($"cannot connect to {Host}:{Port}: {e.Message}", e);
            }
            catch
            {
                client.Dispose();
                throw;
            }

            lock (m_SocketLock)
            {
                if (m_Disposed)
                {
                    client.Dispose();
                    throw new ObjectDisposedException(nameof(ModbusTcpClient));
                }

                m_Client = client;
                m_Stream = client.GetStream();
            }
        }

        /// <summary>Closes the connection. Safe to call at any time, from any thread.</summary>
        public void Close()
        {
            lock (m_SocketLock)
            {
                m_Stream?.Dispose();
                m_Client?.Dispose();
                m_Stream = null;
                m_Client = null;
            }
        }

        /// <summary>Closes the connection and releases the client.</summary>
        public void Dispose()
        {
            lock (m_SocketLock)
                m_Disposed = true;
            Close();
        }

        /// <summary>Reads <paramref name="count"/> holding registers starting at <paramref name="address"/> (function 3).</summary>
        public async Task<ushort[]> ReadHoldingRegistersAsync(byte unitId, ushort address, ushort count,
                                                              CancellationToken cancellationToken = default)
        {
            var pdu = await TransactAsync(unitId, ModbusTcpFrame.ReadHoldingRegistersPdu(address, count), cancellationToken)
                .ConfigureAwait(false);
            return ModbusTcpFrame.ParseReadHoldingRegistersResponse(pdu, count);
        }

        /// <summary>Writes one holding register (function 6).</summary>
        public async Task WriteSingleRegisterAsync(byte unitId, ushort address, ushort value,
                                                   CancellationToken cancellationToken = default)
        {
            var pdu = await TransactAsync(unitId, ModbusTcpFrame.WriteSingleRegisterPdu(address, value), cancellationToken)
                .ConfigureAwait(false);
            ModbusTcpFrame.CheckResponse(ModbusTcpFrame.WriteSingleRegister, pdu);
        }

        /// <summary>Writes consecutive holding registers starting at <paramref name="address"/> (function 16).</summary>
        public async Task WriteMultipleRegistersAsync(byte unitId, ushort address, ushort[] values,
                                                      CancellationToken cancellationToken = default)
        {
            var pdu = await TransactAsync(unitId, ModbusTcpFrame.WriteMultipleRegistersPdu(address, values), cancellationToken)
                .ConfigureAwait(false);
            ModbusTcpFrame.CheckResponse(ModbusTcpFrame.WriteMultipleRegisters, pdu);
        }

        async Task<byte[]> TransactAsync(byte unitId, byte[] requestPdu, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            await m_Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                NetworkStream stream;
                lock (m_SocketLock)
                    stream = m_Stream;
                if (stream == null)
                    throw new IOException($"not connected to {Host}:{Port}");

                var transactionId = unchecked(++m_TransactionId);
                var request = ModbusTcpFrame.BuildAdu(transactionId, unitId, requestPdu);

                using (var timeout = new CancellationTokenSource(TimeoutMilliseconds))
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken))
                // Closing the socket is the only reliable way to abort a pending read on every
                // .NET profile Unity ships, so cancellation closes the connection.
                using (linked.Token.Register(Close))
                {
                    try
                    {
                        await stream.WriteAsync(request, 0, request.Length, linked.Token).ConfigureAwait(false);

                        while (true)
                        {
                            var header = await ReadExactlyAsync(stream, ModbusTcpFrame.HeaderLength, linked.Token).ConfigureAwait(false);
                            ModbusTcpFrame.ParseHeader(header, out var responseId, out var protocolId, out var pduLength, out _);

                            if (protocolId != 0 || pduLength < 1 || pduLength > 253)
                                throw new IOException($"malformed Modbus TCP header (protocol {protocolId}, length {pduLength + 1})");

                            var pdu = await ReadExactlyAsync(stream, pduLength, linked.Token).ConfigureAwait(false);

                            // A stale answer to an earlier, abandoned request: skip it.
                            if (responseId != transactionId)
                                continue;

                            return pdu;
                        }
                    }
                    catch (Exception e) when (!(e is ModbusException))
                    {
                        Close();

                        if (cancellationToken.IsCancellationRequested)
                            throw new OperationCanceledException(cancellationToken);
                        if (timeout.IsCancellationRequested)
                            throw new TimeoutException($"{Host}:{Port} did not answer function {requestPdu[0]} within {TimeoutMilliseconds} ms");
                        if (e is IOException)
                            throw;
                        if (e is ObjectDisposedException || e is SocketException)
                            throw new IOException($"connection to {Host}:{Port} lost: {e.Message}", e);
                        throw;
                    }
                }
            }
            finally
            {
                m_Gate.Release();
            }
        }

        static async Task<byte[]> ReadExactlyAsync(NetworkStream stream, int size, CancellationToken cancellationToken)
        {
            var buffer = new byte[size];
            var read = 0;
            while (read < size)
            {
                var n = await stream.ReadAsync(buffer, read, size - read, cancellationToken).ConfigureAwait(false);
                if (n == 0)
                    throw new IOException("connection closed by the server");
                read += n;
            }

            return buffer;
        }

        void ThrowIfDisposed()
        {
            if (m_Disposed)
                throw new ObjectDisposedException(nameof(ModbusTcpClient));
        }
    }
}
