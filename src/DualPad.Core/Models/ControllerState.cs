namespace DualPad.Core.Models;

public readonly record struct TouchPoint(bool IsActive, byte TrackingId, ushort X, ushort Y);

public sealed class ControllerState
{
    // Analog sticks (raw 0..255, center ~128)
    public byte LeftStickX { get; set; } = 128;
    public byte LeftStickY { get; set; } = 128;
    public byte RightStickX { get; set; } = 128;
    public byte RightStickY { get; set; } = 128;

    // Normalized sticks (-1.0..1.0)
    public double LeftStickXNorm => (LeftStickX - 128.0) / 128.0;
    public double LeftStickYNorm => (LeftStickY - 128.0) / 128.0;
    public double RightStickXNorm => (RightStickX - 128.0) / 128.0;
    public double RightStickYNorm => (RightStickY - 128.0) / 128.0;

    // Analog triggers (0..255)
    public byte L2 { get; set; }
    public byte R2 { get; set; }

    // D-Pad
    public bool DPadUp { get; set; }
    public bool DPadDown { get; set; }
    public bool DPadLeft { get; set; }
    public bool DPadRight { get; set; }

    // Face buttons
    public bool Square { get; set; }
    public bool Cross { get; set; }
    public bool Circle { get; set; }
    public bool Triangle { get; set; }

    // Shoulder & Stick buttons
    public bool L1 { get; set; }
    public bool R1 { get; set; }
    public bool L2Button { get; set; }
    public bool R2Button { get; set; }
    public bool L3 { get; set; }
    public bool R3 { get; set; }

    // System buttons
    public bool Share { get; set; }
    public bool Options { get; set; }
    public bool PS { get; set; }
    public bool TouchpadClick { get; set; }
    public bool Mute { get; set; }

    // IMU (raw 16-bit signed values)
    public short GyroX { get; set; }
    public short GyroY { get; set; }
    public short GyroZ { get; set; }
    public short AccelX { get; set; }
    public short AccelY { get; set; }
    public short AccelZ { get; set; }

    // Touchpad (DS4: 1920x943, DualSense: 1920x1080)
    public TouchPoint Touch1 { get; set; }
    public TouchPoint Touch2 { get; set; }
    public int TouchpadWidth { get; set; } = 1920;
    public int TouchpadHeight { get; set; } = 943;

    // Battery
    public int BatteryPercent { get; set; }
    public bool IsCharging { get; set; }
    public bool HasExtendedTelemetry { get; set; }

    // Diagnostics
    public byte ReportId { get; set; }
    public long PacketCount { get; set; }
    public double PollRateHz { get; set; }
    public double IntervalMs { get; set; }
    public DateTime TimestampUtc { get; set; }

    public ControllerState Clone() => (ControllerState)MemberwiseClone();
}
