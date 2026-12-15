using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class NetworkClient
{
    sealed class Transport
    {
        public readonly TcpClient socket = new TcpClient { NoDelay = true };
        public readonly Queue<byte[]> outgoing = new Queue<byte[]>();
        public readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        public NetworkStream stream;
        public volatile bool running;
        public int queuedBytes;
        public bool writing;
    }
    const int ReceiveBufferCapacity = 128 * 1024;
    const int MaxQueuedBytes = 4 * 1024 * 1024;
    readonly object lifecycle = new object();
    Transport current;
    public Action<ushort, byte[]> OnPacket;
    public string LastHost { get; private set; }
    public int LastPort { get; private set; }
    public string LastError { get; private set; }
    public bool IsConnected { get { lock (lifecycle) return current != null && current.running; } }
    volatile bool connecting;
    public bool IsConnecting { get => connecting; private set => connecting = value; }
    readonly Func<TcpClient, string, int, Task> dial;
    public NetworkClient() { }
    internal NetworkClient(Func<TcpClient, string, int, Task> dial) { this.dial = dial; }

    // Compatibility entry point: neither connect nor socket writes block Unity.
    public void Connect(string ip, int port) => _ = ConnectAsync(ip, port);
    public async Task<bool> ConnectAsync(string ip, int port, int timeoutMilliseconds = 5000)
    {
        Close();
#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
        if (Environment.GetEnvironmentVariable("VECTOR_TEAM_QA")=="six-unity-full-match"){
            if(!int.TryParse(Environment.GetEnvironmentVariable("VECTOR_QA_PORT"),out int localPort) || localPort<1024 || localPort>65535)
                throw new InvalidOperationException("Missing isolated match endpoint");
            ip="127.0.0.1";
            port=localPort;
        }
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Environment.GetEnvironmentVariable("VECTOR_CAPTURE_OPT_IN") == "local-ranked-qa" &&
            int.TryParse(Environment.GetEnvironmentVariable("VECTOR_QA_PORT"), out int qaPort) && qaPort >= 1024 && qaPort <= 65535)
            port = qaPort;
#endif
        var transport = new Transport();
        lock (lifecycle) {
            LastHost = ip; LastPort = port; LastError = null;
            current = transport; IsConnecting = true;
        }
        try {
            Task connect = dial != null ? dial(transport.socket, ip, port) : transport.socket.ConnectAsync(ip, port);
            Task deadline = Task.Delay(Math.Max(1, timeoutMilliseconds), transport.cancellation.Token);
            if (await Task.WhenAny(connect, deadline).ConfigureAwait(false) != connect) {
                _ = connect.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException("Server connection timed out");
            }
            await connect.ConfigureAwait(false);
            lock (lifecycle) {
                if (current != transport || transport.cancellation.IsCancellationRequested) return false;
                transport.stream = transport.socket.GetStream();
                transport.running = true; IsConnecting = false;
                new Thread(() => ReceiveLoop(transport)) { IsBackground = true, Name = "Vector receive" }.Start();
                new Thread(() => SendLoop(transport)) { IsBackground = true, Name = "Vector send" }.Start();
            }
            return true;
        }
        catch (Exception e) {
            lock (lifecycle) if (current == transport) { LastError = e.GetType().Name; IsConnecting = false; }
            Stop(transport); return false;
        }
        finally { transport.cancellation.Cancel(); transport.cancellation.Dispose(); }
    }
    public void Send(byte[] buffer)
    {
        if (buffer == null) return;
        if (NetworkManager.Instance != null) buffer = NetworkManager.Instance.WrapDeathmatchInput(buffer);
        if (buffer == null) return;
        Transport transport;
        lock (lifecycle) transport = current;
        if (transport == null || !transport.running) return;
        lock (transport.outgoing) {
            if (!transport.running) return;
            // Reliable packets retain order; overload disconnects instead of dropping updates.
            if (transport.queuedBytes + buffer.Length > MaxQueuedBytes) { Stop(transport); return; }
            transport.outgoing.Enqueue(buffer); transport.queuedBytes += buffer.Length;
            Monitor.Pulse(transport.outgoing);
        }
    }
    void SendLoop(Transport transport)
    {
        try {
            while (transport.running) {
                byte[] packet;
                lock (transport.outgoing) {
                    while (transport.running && transport.outgoing.Count == 0) Monitor.Wait(transport.outgoing);
                    if (!transport.running) break;
                    packet = transport.outgoing.Dequeue(); transport.queuedBytes -= packet.Length; transport.writing = true;
                }
                transport.stream.Write(packet, 0, packet.Length);
                lock (transport.outgoing) { transport.writing = false; Monitor.PulseAll(transport.outgoing); }
            }
        }
        catch (Exception e) { if (transport.running) Debug.LogWarning("[NETWORK] Send failed: " + e.GetType().Name); }
        finally { Stop(transport); }
    }
    void ReceiveLoop(Transport transport)
    {
        var buffer = new byte[ReceiveBufferCapacity]; int count = 0;
        try {
            while (transport.running) {
                int read = transport.stream.Read(buffer, count, buffer.Length - count);
                if (read <= 0) break;
                count += read; int offset = 0;
                while (count - offset >= 4) {
                    ushort size = BitConverter.ToUInt16(buffer, offset);
                    if (size < 4) throw new InvalidOperationException("Invalid packet length");
                    if (count - offset < size) break;
                    ushort type = BitConverter.ToUInt16(buffer, offset + 2);
                    var body = new byte[size - 4];
                    Buffer.BlockCopy(buffer, offset + 4, body, 0, body.Length);
                    lock (lifecycle) {
                        if (current != transport || !transport.running) return;
                        OnPacket?.Invoke(type, body);
                    }
                    offset += size;
                }
                if (offset > 0) { Buffer.BlockCopy(buffer, offset, buffer, 0, count - offset); count -= offset; }
                if (count == buffer.Length) throw new InvalidOperationException("Receive buffer overflow");
            }
        }
        catch (Exception e) { if (transport.running) Debug.LogWarning("[NETWORK] Receive failed: " + e.GetType().Name); }
        finally { Stop(transport); }
    }
    static void Stop(Transport transport)
    {
        transport.running = false;
        try { transport.cancellation.Cancel(); } catch (ObjectDisposedException) { }
        try { transport.socket.Close(); } catch { }
        lock (transport.outgoing) { transport.outgoing.Clear(); transport.queuedBytes = 0; Monitor.PulseAll(transport.outgoing); }
    }
    public void Close()
    {
        Transport previous;
        lock (lifecycle) { previous = current; current = null; IsConnecting = false; }
        if (previous != null) Stop(previous);
        // Closing the socket wakes I/O; joining a worker here would stall rendering.
    }
    // Shutdown-only bounded drain preserves the final account-settings write.
    public void FlushBeforeExit(int milliseconds)
    {
        Transport transport; lock (lifecycle) transport = current;
        if (transport == null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        lock (transport.outgoing)
            while (transport.running && (transport.outgoing.Count > 0 || transport.writing))
            {
                int remaining = milliseconds - (int)watch.ElapsedMilliseconds;
                if (remaining <= 0) break;
                Monitor.Wait(transport.outgoing, remaining);
            }
    }
}
