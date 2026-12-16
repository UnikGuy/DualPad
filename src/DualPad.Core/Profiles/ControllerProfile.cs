using DualPad.Core.Output;

namespace DualPad.Core.Profiles;

public sealed class StickSettings
{
    public double Deadzone { get; set; } = 0.08;
    public double AntiDeadzone { get; set; } = 0.0;
    public double MaxZone { get; set; } = 1.0;
    public double Sensitivity { get; set; } = 1.0;
    public StickCurveType Curve { get; set; } = StickCurveType.Linear;
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
}

public sealed class TriggerSettings
{
    public double Deadzone { get; set; } = 0.03;
    public double Sensitivity { get; set; } = 1.0;
}

public sealed class ControllerProfile
{
    public string Name { get; set; } = "Default";
    public VirtualControllerType VirtualOutput { get; set; } = VirtualControllerType.Xbox360;

    public bool RumblePassthrough { get; set; } = true;
    public double RumbleStrength { get; set; } = 1.0;

    public bool LightbarPassthrough { get; set; } = true;
    public bool RainbowWhenIdle { get; set; } = true;
    public int IdleRainbowSeconds { get; set; } = 5;
    public byte LightbarR { get; set; } = 59;
    public byte LightbarG { get; set; } = 130;
    public byte LightbarB { get; set; } = 246;

    public StickSettings LeftStick { get; set; } = new();
    public StickSettings RightStick { get; set; } = new();
    public TriggerSettings LeftTrigger { get; set; } = new();
    public TriggerSettings RightTrigger { get; set; } = new();

    public TouchpadSettings Touchpad { get; set; } = new();
    public GyroSettings Gyro { get; set; } = new();
    public List<MacroDefinition> Macros { get; set; } = new();

    public Dictionary<ControllerButton, ControllerButton> ButtonMappings { get; set; } = CreateDefaultMappings();

    /// <summary>
    /// Process names (without .exe, case-insensitive) that automatically activate this profile when focused.
    /// </summary>
    public List<string> AutoProfileProcesses { get; set; } = new();

    public static Dictionary<ControllerButton, ControllerButton> CreateDefaultMappings()
    {
        var map = new Dictionary<ControllerButton, ControllerButton>();
        foreach (var btn in Enum.GetValues<ControllerButton>())
        {
            if (btn != ControllerButton.None)
            {
                map[btn] = btn;
            }
        }
        return map;
    }

    public void EnsureCompleteMappings()
    {
        ButtonMappings ??= new Dictionary<ControllerButton, ControllerButton>();
        foreach (var btn in Enum.GetValues<ControllerButton>())
        {
            if (btn != ControllerButton.None && !ButtonMappings.ContainsKey(btn))
            {
                ButtonMappings[btn] = btn;
            }
        }
    }

    public override string ToString() => Name;
}
