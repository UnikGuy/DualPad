namespace DualPad.Core.Devices;

public enum ControllerType
{
    Unknown = 0,
    DualShock4V1,
    DualShock4V2,
    DualShock4WirelessAdapter,
    DualSense,
    DualSenseEdge
}

public enum ConnectionType
{
    Unknown = 0,
    Usb,
    Bluetooth
}

public static class KnownControllers
{
    public const int SonyVendorId = 0x054C;

    public static ControllerType Identify(int vendorId, int productId)
    {
        if (vendorId != SonyVendorId)
        {
            return ControllerType.Unknown;
        }

        return productId switch
        {
            0x05C4 => ControllerType.DualShock4V1,
            0x09CC => ControllerType.DualShock4V2,
            0x0BA0 => ControllerType.DualShock4WirelessAdapter,
            0x0CE6 => ControllerType.DualSense,
            0x0DF2 => ControllerType.DualSenseEdge,
            _ => ControllerType.Unknown
        };
    }

    public static string GetDisplayName(ControllerType type) => type switch
    {
        ControllerType.DualShock4V1 => "DualShock 4 (v1)",
        ControllerType.DualShock4V2 => "DualShock 4 (v2)",
        ControllerType.DualShock4WirelessAdapter => "DualShock 4 (USB Adapter)",
        ControllerType.DualSense => "DualSense (PS5)",
        ControllerType.DualSenseEdge => "DualSense Edge",
        _ => "Unknown Controller"
    };

    public static bool IsDualShock4(ControllerType type) =>
        type is ControllerType.DualShock4V1
            or ControllerType.DualShock4V2
            or ControllerType.DualShock4WirelessAdapter;

    public static bool IsDualSense(ControllerType type) =>
        type is ControllerType.DualSense or ControllerType.DualSenseEdge;
}
