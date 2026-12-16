namespace DualPad.Core.Output;

public sealed class OutputState
{
    /// <summary>Strong / heavy low-frequency motor (0..255).</summary>
    public byte LeftMotor { get; set; }

    /// <summary>Weak / light high-frequency motor (0..255).</summary>
    public byte RightMotor { get; set; }

    public byte LightbarR { get; set; } = 0x3B;
    public byte LightbarG { get; set; } = 0x82;
    public byte LightbarB { get; set; } = 0xF6;

    public byte FlashOn { get; set; }
    public byte FlashOff { get; set; }

    // DS4 v2 USB Audio routing/volume registers (Report 0x05 bytes 19..22, hardware max = 0x4F / 79)
    public bool EnableAudioControl { get; set; }
    public byte HeadphoneVolume { get; set; } = 0x4F;
    public byte MicVolume { get; set; } = 0x40;
    public byte SpeakerVolume { get; set; } = 0x40;

    public OutputState Clone() => (OutputState)MemberwiseClone();
}
