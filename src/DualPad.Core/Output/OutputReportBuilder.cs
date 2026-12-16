using System.Buffers.Binary;
using DualPad.Core.Devices;

namespace DualPad.Core.Output;

public static class OutputReportBuilder
{
    public static byte[] Build(ControllerType controllerType, ConnectionType connection, OutputState output)
    {
        if (KnownControllers.IsDualSense(controllerType))
        {
            return connection == ConnectionType.Bluetooth
                ? BuildDualSenseBluetooth(output)
                : BuildDualSenseUsb(output);
        }

        return connection == ConnectionType.Bluetooth
            ? BuildDualShock4Bluetooth(output)
            : BuildDualShock4Usb(output);
    }

    private static byte[] BuildDualShock4Usb(OutputState o)
    {
        byte[] buf = new byte[32];
        buf[0] = 0x05;
        buf[1] = 0x07; // Enable rumble (0x01) + lightbar (0x02) + flash (0x04)
        buf[4] = o.RightMotor;
        buf[5] = o.LeftMotor;
        buf[6] = o.LightbarR;
        buf[7] = o.LightbarG;
        buf[8] = o.LightbarB;
        buf[9] = o.FlashOn;
        buf[10] = o.FlashOff;
        return buf;
    }

    private static byte[] BuildDualShock4Bluetooth(OutputState o)
    {
        byte[] buf = new byte[78];
        buf[0] = 0x11;
        buf[1] = 0xC0; // HID flags
        buf[2] = 0x00;
        buf[3] = 0x07; // Enable rumble + lightbar + flash
        buf[6] = o.RightMotor;
        buf[7] = o.LeftMotor;
        buf[8] = o.LightbarR;
        buf[9] = o.LightbarG;
        buf[10] = o.LightbarB;
        buf[11] = o.FlashOn;
        buf[12] = o.FlashOff;

        uint crc = Crc32.ComputeBluetoothOutputCrc(buf.AsSpan(0, 74));
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(74, 4), crc);
        return buf;
    }

    private static byte[] BuildDualSenseUsb(OutputState o)
    {
        byte[] buf = new byte[48];
        buf[0] = 0x02;
        buf[1] = 0x03; // Enable rumble compatibility mode
        buf[2] = 0x04; // Enable lightbar LED
        buf[3] = o.RightMotor;
        buf[4] = o.LeftMotor;
        buf[45] = o.LightbarR;
        buf[46] = o.LightbarG;
        buf[47] = o.LightbarB;
        return buf;
    }

    private static byte[] BuildDualSenseBluetooth(OutputState o)
    {
        byte[] buf = new byte[78];
        buf[0] = 0x31;
        buf[1] = 0x02;
        buf[2] = 0x03; // Enable rumble compatibility mode
        buf[3] = 0x04; // Enable lightbar LED
        buf[4] = o.RightMotor;
        buf[5] = o.LeftMotor;
        buf[46] = o.LightbarR;
        buf[47] = o.LightbarG;
        buf[48] = o.LightbarB;

        uint crc = Crc32.ComputeBluetoothOutputCrc(buf.AsSpan(0, 74));
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(74, 4), crc);
        return buf;
    }
}
