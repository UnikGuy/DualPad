using System.Buffers.Binary;
using DualPad.Core.Devices;
using DualPad.Core.Models;

namespace DualPad.Core.Parsing;

public sealed class DualSenseParser : IReportParser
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
        state.TouchpadHeight = 1080;

        // Bluetooth minimal report (0x01, 10 bytes) uses the legacy DS4 button ordering
        if (reportId == 0x01 && connection == ConnectionType.Bluetooth && report.Length < 54)
        {
            state.HasExtendedTelemetry = false;
            state.LeftStickX = report[1];
            state.LeftStickY = report[2];
            state.RightStickX = report[3];
            state.RightStickY = report[4];

            byte b5 = report[5];
            DualShock4Parser.ParseDPad(b5 & 0x0F, state);
            state.Square = (b5 & 0x10) != 0;
            state.Cross = (b5 & 0x20) != 0;
            state.Circle = (b5 & 0x40) != 0;
            state.Triangle = (b5 & 0x80) != 0;

            byte b6 = report[6];
            state.L1 = (b6 & 0x01) != 0;
            state.R1 = (b6 & 0x02) != 0;
            state.L2Button = (b6 & 0x04) != 0;
            state.R2Button = (b6 & 0x08) != 0;
            state.Share = (b6 & 0x10) != 0;
            state.Options = (b6 & 0x20) != 0;
            state.L3 = (b6 & 0x40) != 0;
            state.R3 = (b6 & 0x80) != 0;

            byte b7 = report[7];
            state.PS = (b7 & 0x01) != 0;
            state.TouchpadClick = (b7 & 0x02) != 0;
            state.L2 = report[8];
            state.R2 = report[9];
            return true;
        }

        int offset;
        if (reportId == 0x31 && report.Length >= 55)
        {
            offset = 1; // Bluetooth extended report
        }
        else if (reportId == 0x01 && report.Length >= 54)
        {
            offset = 0; // USB full report
        }
        else
        {
            return false;
        }

        state.HasExtendedTelemetry = true;

        state.LeftStickX = report[1 + offset];
        state.LeftStickY = report[2 + offset];
        state.RightStickX = report[3 + offset];
        state.RightStickY = report[4 + offset];
        state.L2 = report[5 + offset];
        state.R2 = report[6 + offset];

        byte b8 = report[8 + offset];
        DualShock4Parser.ParseDPad(b8 & 0x0F, state);
        state.Square = (b8 & 0x10) != 0;
        state.Cross = (b8 & 0x20) != 0;
        state.Circle = (b8 & 0x40) != 0;
        state.Triangle = (b8 & 0x80) != 0;

        byte b9 = report[9 + offset];
        state.L1 = (b9 & 0x01) != 0;
        state.R1 = (b9 & 0x02) != 0;
        state.L2Button = (b9 & 0x04) != 0;
        state.R2Button = (b9 & 0x08) != 0;
        state.Share = (b9 & 0x10) != 0;
        state.Options = (b9 & 0x20) != 0;
        state.L3 = (b9 & 0x40) != 0;
        state.R3 = (b9 & 0x80) != 0;

        byte b10 = report[10 + offset];
        state.PS = (b10 & 0x01) != 0;
        state.TouchpadClick = (b10 & 0x02) != 0;
        state.Mute = (b10 & 0x04) != 0;

        state.GyroX = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(16 + offset, 2));
        state.GyroY = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(18 + offset, 2));
        state.GyroZ = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(20 + offset, 2));
        state.AccelX = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(22 + offset, 2));
        state.AccelY = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(24 + offset, 2));
        state.AccelZ = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(26 + offset, 2));

        state.Touch1 = DualShock4Parser.ParseTouchPoint(report.Slice(33 + offset, 4));
        state.Touch2 = DualShock4Parser.ParseTouchPoint(report.Slice(37 + offset, 4));

        byte batteryByte = report[53 + offset];
        int level = batteryByte & 0x0F;
        int status = (batteryByte & 0xF0) >> 4;
        state.IsCharging = status == 0x1;
        state.BatteryPercent = status == 0x2 ? 100 : Math.Clamp(level * 10 + 5, 0, 100);

        return true;
    }
}
