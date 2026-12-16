using DualPad.Core.Profiles;

namespace DualPad.Core.Profiles;

public enum GyroMouseMode
{
    Off = 0,
    AlwaysOn,
    HoldL2,
    HoldR2,
    HoldL1,
    HoldR1,
    HoldTouchpad
}

public sealed class TouchpadSettings
{
    public bool MouseEnabled { get; set; } = true;
    public double Sensitivity { get; set; } = 1.0;
    public bool TapToClick { get; set; } = true;
    public bool TwoFingerScroll { get; set; } = true;
}

public sealed class GyroSettings
{
    public GyroMouseMode Mode { get; set; } = GyroMouseMode.Off;
    public double Sensitivity { get; set; } = 1.0;
    public int Deadzone { get; set; } = 18;
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
}

public sealed class MacroDefinition
{
    public string Name { get; set; } = "New Macro";
    public ControllerButton TriggerButton { get; set; } = ControllerButton.Share;
    public ControllerButton ShiftModifier { get; set; } = ControllerButton.None;
    /// <summary>
    /// Comma-separated sequence of key combos or delays, e.g. "WIN+G" or "CTRL+SHIFT+S" or "SPACE,DELAY:80,E".
    /// </summary>
    public string Sequence { get; set; } = "F5";
    public bool Enabled { get; set; } = true;

    public override string ToString()
    {
        string trigger = ShiftModifier == ControllerButton.None
            ? TriggerButton.ToString()
            : $"{ShiftModifier} + {TriggerButton}";
        return $"{Name} [{trigger} → {Sequence}]";
    }
}
