namespace DualPad.Core.Output;

/// <summary>
/// Standard IEEE 802.3 CRC-32 with optional Bluetooth HID output report header byte (0xA2).
/// Required by PlayStation DualShock 4 and DualSense controllers over Bluetooth.
/// </summary>
public static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        const uint poly = 0xEDB88320u;
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int bit = 0; bit < 8; bit++)
            {
                c = (c & 1) != 0 ? (poly ^ (c >> 1)) : (c >> 1);
            }
            table[i] = c;
        }
        return table;
    }

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            crc = Table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        }
        return ~crc;
    }

    public static uint ComputeBluetoothOutputCrc(ReadOnlySpan<byte> reportWithoutCrc)
    {
        uint crc = 0xFFFFFFFFu;
        // Bluetooth HID SET_REPORT / DATA output header byte
        crc = Table[(crc ^ 0xA2) & 0xFF] ^ (crc >> 8);

        for (int i = 0; i < reportWithoutCrc.Length; i++)
        {
            crc = Table[(crc ^ reportWithoutCrc[i]) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }
}
