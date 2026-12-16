using System.Diagnostics;
using DualPad.Core.Devices;
using DualPad.Core.Models;
using DualPad.Core.Output;
using DualPad.Core.Parsing;
using HidSharp;

namespace DualPad.Core.Hid;

public sealed class ControllerDevice : IDisposable
{
    private readonly HidDevice _hidDevice;
    private readonly IReportParser _parser;
    private readonly object _stateLock = new();
    private readonly object _writeLock = new();
    private readonly ControllerState _state = new();
    private readonly OutputState _outputState = new();

    private HidStream? _stream;
    private CancellationTokenSource? _cts;
    private Thread? _readThread;
    private bool _disposed;

    public string DevicePath => _hidDevice.DevicePath;
    public int VendorId => _hidDevice.VendorID;
    public int ProductId => _hidDevice.ProductID;
    public ControllerType ControllerType { get; }
    public ConnectionType ConnectionType { get; }
    public string DisplayName { get; }
    public string SerialNumber { get; }
    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public event Action<ControllerDevice, ControllerState>? StateReceived;
    public event Action<ControllerDevice>? Disconnected;

    public ControllerDevice(HidDevice hidDevice, ControllerType controllerType)
    {
        _hidDevice = hidDevice;
        ControllerType = controllerType;
        ConnectionType = DetectConnectionType(hidDevice);
        DisplayName = KnownControllers.GetDisplayName(controllerType);
        SerialNumber = TryGetSerial(hidDevice);
        _parser = KnownControllers.IsDualSense(controllerType)
            ? new DualSenseParser()
            : new DualShock4Parser();
    }

    public ControllerState GetSnapshot()
    {
        lock (_stateLock)
        {
            return _state.Clone();
        }
    }

    public OutputState GetOutputState()
    {
        lock (_writeLock)
        {
            return _outputState.Clone();
        }
    }

    public bool SetLightbar(byte r, byte g, byte b)
    {
        lock (_writeLock)
        {
            _outputState.LightbarR = r;
            _outputState.LightbarG = g;
            _outputState.LightbarB = b;
            return SendCurrentOutputLocked();
        }
    }

    public bool SetRumble(byte leftMotor, byte rightMotor)
    {
        lock (_writeLock)
        {
            _outputState.LeftMotor = leftMotor;
            _outputState.RightMotor = rightMotor;
            return SendCurrentOutputLocked();
        }
    }

    public bool SetUsbAudio(bool enable, byte speakerVolume, byte headphoneVolume = 0x4F)
    {
        lock (_writeLock)
        {
            _outputState.EnableAudioControl = enable;
            _outputState.SpeakerVolume = enable ? Math.Min((byte)0x4F, speakerVolume) : (byte)0;
            _outputState.HeadphoneVolume = Math.Min((byte)0x4F, headphoneVolume);
            return SendCurrentOutputLocked();
        }
    }

    public bool SendOutput(OutputState output)
    {
        lock (_writeLock)
        {
            _outputState.LeftMotor = output.LeftMotor;
            _outputState.RightMotor = output.RightMotor;
            _outputState.LightbarR = output.LightbarR;
            _outputState.LightbarG = output.LightbarG;
            _outputState.LightbarB = output.LightbarB;
            _outputState.FlashOn = output.FlashOn;
            _outputState.FlashOff = output.FlashOff;
            return SendCurrentOutputLocked();
        }
    }

    private bool SendCurrentOutputLocked()
    {
        var stream = _stream;
        if (stream is null || !IsRunning || _disposed)
        {
            return false;
        }

        try
        {
            byte[] report = OutputReportBuilder.Build(ControllerType, ConnectionType, _outputState);
            stream.Write(report, 0, report.Length);
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"Output report failed: {ex.Message}";
            return false;
        }
    }

    public bool Start()
    {
        if (IsRunning || _disposed)
        {
            return IsRunning;
        }

        try
        {
            if (!_hidDevice.TryOpen(out _stream))
            {
                LastError = "Could not open HID stream (device may be exclusively locked by another app).";
                return false;
            }

            _stream.ReadTimeout = 500;
            TryEnableExtendedBluetoothMode(_stream);

            _cts = new CancellationTokenSource();
            IsRunning = true;
            _readThread = new Thread(() => ReadLoop(_cts.Token))
            {
                Name = $"DualPad-HID-{DisplayName}",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal
            };
            _readThread.Start();
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            CleanupStream();
            return false;
        }
    }

    private void TryEnableExtendedBluetoothMode(HidStream stream)
    {
        if (ConnectionType != ConnectionType.Bluetooth)
        {
            return;
        }

        try
        {
            int maxFeatureLen = _hidDevice.GetMaxFeatureReportLength();
            if (maxFeatureLen <= 0)
            {
                return;
            }

            byte[] featureBuf = new byte[maxFeatureLen];
            // Reading calibration feature report switches DS4 (0x02) / DualSense (0x05)
            // from minimal 10-byte 0x01 mode into full extended 0x11 / 0x31 mode (gyro, touchpad, battery).
            featureBuf[0] = KnownControllers.IsDualSense(ControllerType) ? (byte)0x05 : (byte)0x02;
            stream.GetFeature(featureBuf);
        }
        catch
        {
            // Fallback to minimal report 0x01 if the controller or BT stack doesn't support this feature report.
        }
    }

    private void ReadLoop(CancellationToken ct)
    {
        int inputLength = Math.Max(64, _hidDevice.GetMaxInputReportLength());
        byte[] buffer = new byte[inputLength];

        var sw = Stopwatch.StartNew();
        long rateWindowStartTicks = sw.ElapsedTicks;
        int packetsInWindow = 0;
        double currentHz = 0;
        double avgIntervalMs = 0;
        long totalPackets = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_stream is null)
                {
                    break;
                }

                int bytesRead = _stream.Read(buffer, 0, buffer.Length);
                if (bytesRead <= 0)
                {
                    continue;
                }

                long nowTicks = sw.ElapsedTicks;
                totalPackets++;
                packetsInWindow++;

                double windowSeconds = (nowTicks - rateWindowStartTicks) / (double)Stopwatch.Frequency;
                if (windowSeconds >= 0.5)
                {
                    currentHz = packetsInWindow / windowSeconds;
                    avgIntervalMs = currentHz > 0 ? 1000.0 / currentHz : 0;
                    packetsInWindow = 0;
                    rateWindowStartTicks = nowTicks;
                }

                ControllerState? snapshotForSubscribers = null;
                lock (_stateLock)
                {
                    if (_parser.Parse(buffer.AsSpan(0, bytesRead), ConnectionType, _state))
                    {
                        _state.PacketCount = totalPackets;
                        _state.PollRateHz = currentHz;
                        _state.IntervalMs = avgIntervalMs;
                        _state.TimestampUtc = DateTime.UtcNow;

                        if (StateReceived is not null)
                        {
                            snapshotForSubscribers = _state.Clone();
                        }
                    }
                }

                if (snapshotForSubscribers is not null)
                {
                    StateReceived?.Invoke(this, snapshotForSubscribers);
                }
            }
            catch (TimeoutException)
            {
                // Normal when idle or waiting for input reports; loop checks cancellation token.
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                break;
            }
        }

        IsRunning = false;
        CleanupStream();

        if (!ct.IsCancellationRequested)
        {
            Disconnected?.Invoke(this);
        }
    }

    private static ConnectionType DetectConnectionType(HidDevice device)
    {
        string path = device.DevicePath ?? string.Empty;
        if (path.Contains("00001124", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("bth", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionType.Bluetooth;
        }

        int maxInput = device.GetMaxInputReportLength();
        if (maxInput > 64)
        {
            return ConnectionType.Bluetooth;
        }

        return ConnectionType.Usb;
    }

    private static string TryGetSerial(HidDevice device)
    {
        try
        {
            return device.GetSerialNumber() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private void CleanupStream()
    {
        try
        {
            _stream?.Dispose();
        }
        catch
        {
            // Ignore stream cleanup errors
        }
        finally
        {
            _stream = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts?.Cancel();
        CleanupStream();
        _readThread?.Join(750);
        _cts?.Dispose();
    }

    public override string ToString() => $"{DisplayName} ({ConnectionType})";
}
