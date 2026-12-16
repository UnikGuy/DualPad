using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using DualPad.Core.Devices;
using DualPad.Core.Models;
using DualPad.Core.Output;

namespace DualPad.Core.Udp;

/// <summary>
/// Cemuhook / DSU UDP motion server (default 127.0.0.1:26760).
/// Streams 6-axis gyro/accelerometer and controller state to emulators (Cemu, Dolphin, Ryujinx, PCSX2).
/// </summary>
public sealed class DsuMotionServer : IDisposable
{
    private const ushort ProtocolVersion = 1001;
    private const uint MsgVersion = 0x100000;
    private const uint MsgPortsInfo = 0x100001;
    private const uint MsgPadData = 0x100002;

    private readonly uint _serverId = (uint)Random.Shared.Next(1, int.MaxValue);
    private readonly ConcurrentDictionary<IPEndPoint, DateTime> _clients = new();

    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;
    private uint _packetNumber;
    private bool _disposed;

    public bool IsRunning { get; private set; }
    public int Port { get; private set; } = 26760;
    public int ConnectedClientCount => _clients.Count;
    public string StatusMessage { get; private set; } = "Stopped";

    public bool Start(int port = 26760)
    {
        if (IsRunning || _disposed) return IsRunning;

        try
        {
            Port = port;
            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
            _cts = new CancellationTokenSource();
            IsRunning = true;
            StatusMessage = $"Listening on 127.0.0.1:{port}";
            _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"UDP error: {ex.Message}";
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        IsRunning = false;
        _cts?.Cancel();
        try { _udp?.Close(); } catch { }
        try { _udp?.Dispose(); } catch { }
        _udp = null;
        _clients.Clear();
        if (!StatusMessage.StartsWith("UDP error", StringComparison.Ordinal))
        {
            StatusMessage = "Stopped";
        }
    }

    public void PublishState(ControllerState s, ConnectionType connection)
    {
        var udp = _udp;
        if (!IsRunning || udp is null || _clients.IsEmpty)
        {
            return;
        }

        var now = DateTime.UtcNow;
        byte[] packet = BuildPadDataPacket(s, connection, ++_packetNumber);

        foreach (var kvp in _clients)
        {
            if ((now - kvp.Value).TotalSeconds > 5.0)
            {
                _clients.TryRemove(kvp.Key, out _);
                continue;
            }

            try
            {
                udp.Send(packet, packet.Length, kvp.Key);
            }
            catch
            {
                // Ignore transient UDP send failures
            }
        }
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _udp is not null)
        {
            try
            {
                var result = await _udp.ReceiveAsync(ct);
                HandleIncoming(result.Buffer, result.RemoteEndPoint);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                // Keep listening
            }
        }
    }

    private void HandleIncoming(byte[] data, IPEndPoint remote)
    {
        if (data.Length < 20) return;
        // Magic "DSUC"
        if (data[0] != (byte)'D' || data[1] != (byte)'S' || data[2] != (byte)'U' || data[3] != (byte)'C')
            return;

        uint msgType = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16, 4));
        switch (msgType)
        {
            case MsgVersion:
                SendPacket(BuildVersionPacket(), remote);
                break;

            case MsgPortsInfo:
                if (data.Length >= 24)
                {
                    int count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(20, 4));
                    for (int i = 0; i < count && (24 + i) < data.Length; i++)
                    {
                        byte slot = data[24 + i];
                        SendPacket(BuildPortInfoPacket(slot, connected: slot == 0), remote);
                    }
                }
                break;

            case MsgPadData:
                _clients[remote] = DateTime.UtcNow;
                break;
        }
    }

    private void SendPacket(byte[] packet, IPEndPoint remote)
    {
        try
        {
            _udp?.Send(packet, packet.Length, remote);
        }
        catch
        {
            // Ignore
        }
    }

    private byte[] BuildVersionPacket()
    {
        byte[] buf = new byte[22];
        WriteHeader(buf, MsgVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(20, 2), ProtocolVersion);
        FinalizeCrc(buf);
        return buf;
    }

    private byte[] BuildPortInfoPacket(byte slot, bool connected)
    {
        byte[] buf = new byte[32];
        WriteHeader(buf, MsgPortsInfo);
        buf[20] = slot;
        buf[21] = connected ? (byte)2 : (byte)0; // 2 = Connected
        buf[22] = connected ? (byte)2 : (byte)0; // 2 = Full Gyro (DS4)
        buf[23] = connected ? (byte)2 : (byte)0; // 2 = Bluetooth / USB
        // Dummy MAC for slot 0
        if (connected)
        {
            buf[24] = 0xD4; buf[25] = 0x4D; buf[26] = 0x00; buf[27] = 0x01; buf[28] = 0x02; buf[29] = 0x03;
            buf[30] = 0x05; // Full battery indicator
        }
        FinalizeCrc(buf);
        return buf;
    }

    private byte[] BuildPadDataPacket(ControllerState s, ConnectionType connection, uint packetNum)
    {
        byte[] buf = new byte[100];
        WriteHeader(buf, MsgPadData);

        buf[20] = 0; // Slot 0
        buf[21] = 2; // Connected
        buf[22] = 2; // Full Gyro
        buf[23] = connection == ConnectionType.Usb ? (byte)1 : (byte)2;
        buf[24] = 0xD4; buf[25] = 0x4D; buf[26] = 0x00; buf[27] = 0x01; buf[28] = 0x02; buf[29] = 0x03;
        buf[30] = ToDsuBattery(s.BatteryPercent, s.IsCharging);
        buf[31] = 1; // Active

        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(32, 4), packetNum);

        // Digital buttons byte 1 (36)
        byte b1 = 0;
        if (s.Share) b1 |= 0x01;
        if (s.L3) b1 |= 0x02;
        if (s.R3) b1 |= 0x04;
        if (s.Options) b1 |= 0x08;
        if (s.DPadUp) b1 |= 0x10;
        if (s.DPadRight) b1 |= 0x20;
        if (s.DPadDown) b1 |= 0x40;
        if (s.DPadLeft) b1 |= 0x80;
        buf[36] = b1;

        // Digital buttons byte 2 (37)
        byte b2 = 0;
        if (s.L2Button || s.L2 > 128) b2 |= 0x01;
        if (s.R2Button || s.R2 > 128) b2 |= 0x02;
        if (s.L1) b2 |= 0x04;
        if (s.R1) b2 |= 0x08;
        if (s.Triangle) b2 |= 0x10;
        if (s.Circle) b2 |= 0x20;
        if (s.Cross) b2 |= 0x40;
        if (s.Square) b2 |= 0x80;
        buf[37] = b2;

        buf[38] = s.PS ? (byte)1 : (byte)0;
        buf[39] = s.TouchpadClick ? (byte)1 : (byte)0;

        // Sticks (DSU expects Y inverted on sticks: 255 = up)
        buf[40] = s.LeftStickX;
        buf[41] = (byte)(255 - s.LeftStickY);
        buf[42] = s.RightStickX;
        buf[43] = (byte)(255 - s.RightStickY);

        // Analog buttons
        buf[54] = s.L2;
        buf[55] = s.R2;

        // Touch 1 (56..61)
        buf[56] = s.Touch1.IsActive ? (byte)1 : (byte)0;
        buf[57] = s.Touch1.TrackingId;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(58, 2), s.Touch1.X);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(60, 2), s.Touch1.Y);

        // Touch 2 (62..67)
        buf[62] = s.Touch2.IsActive ? (byte)1 : (byte)0;
        buf[63] = s.Touch2.TrackingId;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(64, 2), s.Touch2.X);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(66, 2), s.Touch2.Y);

        // Motion timestamp (microseconds)
        ulong micros = (ulong)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L);
        BinaryPrimitives.WriteUInt64LittleEndian(buf.AsSpan(68, 8), micros);

        // Calibrated Accelerometer (in g: ~8192 LSB/g for DS4/DualSense)
        const float accelScale = 1.0f / 8192.0f;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(76, 4), s.AccelX * accelScale);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(80, 4), -s.AccelY * accelScale);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(84, 4), -s.AccelZ * accelScale);

        // Calibrated Gyroscope (in deg/sec: ~16.4 LSB/(deg/s) for DS4/DualSense)
        const float gyroScale = 1.0f / 16.4f;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(88, 4), s.GyroX * gyroScale);   // Pitch
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(92, 4), s.GyroY * gyroScale);   // Yaw
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(96, 4), -s.GyroZ * gyroScale);  // Roll

        FinalizeCrc(buf);
        return buf;
    }

    private void WriteHeader(byte[] buf, uint messageType)
    {
        buf[0] = (byte)'D';
        buf[1] = (byte)'S';
        buf[2] = (byte)'U';
        buf[3] = (byte)'S';
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), ProtocolVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(6, 2), (ushort)(buf.Length - 16));
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(8, 4), 0); // CRC placeholder
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(12, 4), _serverId);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(16, 4), messageType);
    }

    private static void FinalizeCrc(byte[] buf)
    {
        uint crc = Crc32.Compute(buf);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(8, 4), crc);
    }

    private static byte ToDsuBattery(int percent, bool charging)
    {
        if (charging) return 0xEE;
        return percent switch
        {
            >= 90 => 0x05,
            >= 60 => 0x04,
            >= 35 => 0x03,
            >= 15 => 0x02,
            _ => 0x01
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _cts?.Dispose();
    }
}
