using System.Buffers.Binary;
using DualPad.Core.Devices;
using DualPad.Core.Models;

namespace DualPad.Core.Parsing;

public sealed class DualShock4Parser : IReportParser
{
    public bool Parse(ReadOnlySpan<byte> report, ConnectionType connection, ControllerState state)
    {
        if (report.Length < 10)
        {
            return false;
        }

        byte reportId = report[0];
        state.ReportId = reportId;
        state.TouchpadWidth = 1920;
        state.TouchpadHeight = 943;

        int offset;
        bool hasExtended;

        if (reportId == 0x11 && report.Length >= 45)
        {
            // Bluetooth extended report (78 bytes): payload shifted by +2 relative to USB
            offset = 2;
            hasExtended = true;
        }
        else if (reportId == 0x01 && report.Length >= 43 && connection == ConnectionType.Usb)
        {
            // USB full report (64 bytes)
            offset = 0;
            hasExtended = true;
        }
        else if (reportId == 0x01)
        {
            // Bluetooth minimal report (10 bytes) before extended mode activates
            offset = 0;
            hasExtended = false;
        }
        else
        {
            return false;
        }

        state.HasExtendedTelemetry = hasExtended;

        state.LeftStickX = report[1 + offset];
        state.LeftStickY = report[2 + offset];
        state.RightStickX = report[3 + offset];
        state.RightStickY = report[4 + offset];

        byte b5 = report[5 + offset];
        ParseDPad(b5 & 0x0F, state);
        state.Square = (b5 & 0x10) != 0;
        state.Cross = (b5 & 0x20) != 0;
        state.Circle = (b5 & 0x40) != 0;
        state.Triangle = (b5 & 0x80) != 0;

        byte b6 = report[6 + offset];
        state.L1 = (b6 & 0x01) != 0;
        state.R1 = (b6 & 0x02) != 0;
        state.L2Button = (b6 & 0x04) != 0;
        state.R2Button = (b6 & 0x08) != 0;
        state.Share = (b6 & 0x10) != 0;
        state.Options = (b6 & 0x20) != 0;
        state.L3 = (b6 & 0x40) != 0;
        state.R3 = (b6 & 0x80) != 0;

        byte b7 = report[7 + offset];
        state.PS = (b7 & 0x01) != 0;
        state.TouchpadClick = (b7 & 0x02) != 0;
        state.Mute = false;

        state.L2 = report[8 + offset];
        state.R2 = report[9 + offset];

        if (!hasExtended)
        {
            return true;
        }

        // IMU (Gyro & Accelerometer)
        state.GyroX = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(13 + offset, 2));
        state.GyroY = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(15 + offset, 2));
        state.GyroZ = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(17 + offset, 2));
        state.AccelX = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(19 + offset, 2));
        state.AccelY = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(21 + offset, 2));
        state.AccelZ = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(23 + offset, 2));

        // Battery
        byte batteryByte = report[30 + offset];
        bool cableConnected = (batteryByte & 0x10) != 0;
        int rawLevel = batteryByte & 0x0F;
        if (cableConnected)
        {
            state.IsCharging = rawLevel < 11;
            state.BatteryPercent = Math.Clamp(rawLevel * 10, 0, 100);
        }
        else
        {
            state.IsCharging = false;
            state.BatteryPercent = Math.Clamp((rawLevel + 1) * 10, 0, 100);
        }

        // Touchpad (first touch packet)
        state.Touch1 = ParseTouchPoint(report.Slice(35 + offset, 4));
        state.Touch2 = ParseTouchPoint(report.Slice(39 + offset, 4));

        return true;
    }

    internal static void ParseDPad(int dpad, ControllerState state)
    {
        state.DPadUp = dpad is 0 or 1 or 7;
        state.DPadRight = dpad is 1 or 2 or 3;
        state.DPadDown = dpad is 3 or 4 or 5;
        state.DPadLeft = dpad is 5 or 6 or 7;
    }

    internal static TouchPoint ParseTouchPoint(ReadOnlySpan<byte> data)
    {
        bool active = (data[0] & 0x80) == 0;
        byte id = (byte)(data[0] & 0x7F);
        ushort x = (ushort)(((data[2] & 0x0F) << 8) | data[1]);
        ushort y = (ushort)((data[3] << 4) | ((data[2] & 0xF0) >> 4));
        return new TouchPoint(active, id, x, y);
    }
}
