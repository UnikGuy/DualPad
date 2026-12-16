using DualPad.Core.Models;
using DualPad.Core.Profiles;

namespace DualPad.Core.Processing;

public static class InputProcessor
{
    public static ControllerState Apply(ControllerState raw, ControllerProfile? profile)
    {
        if (profile is null)
        {
            return raw;
        }

        var output = raw.Clone();

        // Sticks
        (output.LeftStickX, output.LeftStickY) = ProcessStick(raw.LeftStickX, raw.LeftStickY, profile.LeftStick);
        (output.RightStickX, output.RightStickY) = ProcessStick(raw.RightStickX, raw.RightStickY, profile.RightStick);

        // Triggers
        output.L2 = ProcessTrigger(raw.L2, profile.LeftTrigger);
        output.R2 = ProcessTrigger(raw.R2, profile.RightTrigger);

        // Digital Button Remapping
        ClearButtons(output);
        if (profile.ButtonMappings is not null)
        {
            foreach (var (source, target) in profile.ButtonMappings)
            {
                if (target == ControllerButton.None)
                {
                    continue;
                }

                if (GetButton(raw, source))
                {
                    SetButton(output, target, true);
                }
            }
        }

        return output;
    }

    public static (byte X, byte Y) ProcessStick(byte rawX, byte rawY, StickSettings settings)
    {
        double nx = (rawX - 128.0) / 128.0;
        double ny = (rawY - 128.0) / 128.0;

        if (settings.InvertX) nx = -nx;
        if (settings.InvertY) ny = -ny;

        double mag = Math.Sqrt(nx * nx + ny * ny);
        double deadzone = Math.Clamp(settings.Deadzone, 0.0, 0.85);
        double maxZone = Math.Clamp(settings.MaxZone, deadzone + 0.05, 1.0);

        if (mag <= deadzone || mag < 1e-6)
        {
            return (128, 128);
        }

        double rescaled = Math.Clamp((mag - deadzone) / (maxZone - deadzone), 0.0, 1.0);
        double curved = ApplyCurve(rescaled, settings.Curve);

        double antiDz = Math.Clamp(settings.AntiDeadzone, 0.0, 0.85);
        double finalMag = (antiDz + curved * (1.0 - antiDz)) * Math.Clamp(settings.Sensitivity, 0.1, 3.0);
        finalMag = Math.Clamp(finalMag, 0.0, 1.0);

        double dirX = nx / mag;
        double dirY = ny / mag;

        int outX = (int)Math.Round(128.0 + dirX * finalMag * 127.5);
        int outY = (int)Math.Round(128.0 + dirY * finalMag * 127.5);

        return ((byte)Math.Clamp(outX, 0, 255), (byte)Math.Clamp(outY, 0, 255));
    }

    public static byte ProcessTrigger(byte rawValue, TriggerSettings settings)
    {
        double norm = rawValue / 255.0;
        double dz = Math.Clamp(settings.Deadzone, 0.0, 0.9);
        if (norm <= dz)
        {
            return 0;
        }

        double rescaled = (norm - dz) / (1.0 - dz);
        double scaled = Math.Clamp(rescaled * Math.Clamp(settings.Sensitivity, 0.1, 3.0), 0.0, 1.0);
        return (byte)Math.Round(scaled * 255.0);
    }

    private static double ApplyCurve(double t, StickCurveType curve) => curve switch
    {
        StickCurveType.EnhancedPrecision => 0.5 * t + 0.5 * t * t * t,
        StickCurveType.Quadratic => t * t,
        StickCurveType.Aggressive => Math.Sqrt(t),
        _ => t
    };

    private static void ClearButtons(ControllerState s)
    {
        s.Cross = s.Circle = s.Square = s.Triangle = false;
        s.DPadUp = s.DPadDown = s.DPadLeft = s.DPadRight = false;
        s.L1 = s.R1 = s.L2Button = s.R2Button = s.L3 = s.R3 = false;
        s.Share = s.Options = s.PS = s.TouchpadClick = s.Mute = false;
    }

    private static bool GetButton(ControllerState s, ControllerButton b) => b switch
    {
        ControllerButton.Cross => s.Cross,
        ControllerButton.Circle => s.Circle,
        ControllerButton.Square => s.Square,
        ControllerButton.Triangle => s.Triangle,
        ControllerButton.DPadUp => s.DPadUp,
        ControllerButton.DPadDown => s.DPadDown,
        ControllerButton.DPadLeft => s.DPadLeft,
        ControllerButton.DPadRight => s.DPadRight,
        ControllerButton.L1 => s.L1,
        ControllerButton.R1 => s.R1,
        ControllerButton.L2Button => s.L2Button,
        ControllerButton.R2Button => s.R2Button,
        ControllerButton.L3 => s.L3,
        ControllerButton.R3 => s.R3,
        ControllerButton.Share => s.Share,
        ControllerButton.Options => s.Options,
        ControllerButton.PS => s.PS,
        ControllerButton.TouchpadClick => s.TouchpadClick,
        ControllerButton.Mute => s.Mute,
        _ => false
    };

    private static void SetButton(ControllerState s, ControllerButton b, bool value)
    {
        switch (b)
        {
            case ControllerButton.Cross: s.Cross |= value; break;
            case ControllerButton.Circle: s.Circle |= value; break;
            case ControllerButton.Square: s.Square |= value; break;
            case ControllerButton.Triangle: s.Triangle |= value; break;
            case ControllerButton.DPadUp: s.DPadUp |= value; break;
            case ControllerButton.DPadDown: s.DPadDown |= value; break;
            case ControllerButton.DPadLeft: s.DPadLeft |= value; break;
            case ControllerButton.DPadRight: s.DPadRight |= value; break;
            case ControllerButton.L1: s.L1 |= value; break;
            case ControllerButton.R1: s.R1 |= value; break;
            case ControllerButton.L2Button: s.L2Button |= value; break;
            case ControllerButton.R2Button: s.R2Button |= value; break;
            case ControllerButton.L3: s.L3 |= value; break;
            case ControllerButton.R3: s.R3 |= value; break;
            case ControllerButton.Share: s.Share |= value; break;
            case ControllerButton.Options: s.Options |= value; break;
            case ControllerButton.PS: s.PS |= value; break;
            case ControllerButton.TouchpadClick: s.TouchpadClick |= value; break;
            case ControllerButton.Mute: s.Mute |= value; break;
        }
    }
}
