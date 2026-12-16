using DualPad.Core.Input;
using DualPad.Core.Models;
using DualPad.Core.Profiles;

namespace DualPad.Core.Processing;

/// <summary>
/// Edge-triggered macro executor supporting optional shift modifiers and key sequences.
/// </summary>
public sealed class MacroEngine
{
    private readonly HashSet<string> _activeTriggers = new();

    public void Process(ControllerState rawState, ControllerProfile? profile)
    {
        if (profile?.Macros is null || profile.Macros.Count == 0)
        {
            return;
        }

        foreach (var macro in profile.Macros)
        {
            if (!macro.Enabled || macro.TriggerButton == ControllerButton.None)
            {
                continue;
            }

            string key = $"{macro.Name}|{macro.ShiftModifier}|{macro.TriggerButton}";
            bool shiftHeld = macro.ShiftModifier == ControllerButton.None || IsPressed(rawState, macro.ShiftModifier);
            bool triggerHeld = shiftHeld && IsPressed(rawState, macro.TriggerButton);

            if (triggerHeld && !_activeTriggers.Contains(key))
            {
                _activeTriggers.Add(key);
                string seq = macro.Sequence;
                Task.Run(() => ExecuteSequenceAsync(seq));
            }
            else if (!triggerHeld)
            {
                _activeTriggers.Remove(key);
            }
        }
    }

    public static async Task ExecuteSequenceAsync(string sequence)
    {
        if (string.IsNullOrWhiteSpace(sequence)) return;

        string[] steps = sequence.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string step in steps)
        {
            if (step.StartsWith("DELAY:", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(step[6..], out int ms))
                {
                    await Task.Delay(Math.Clamp(ms, 5, 5000));
                }
                continue;
            }

            // Chord like CTRL+SHIFT+S
            string[] keys = step.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var vks = keys.Select(WindowsInputSender.ParseVirtualKey).Where(vk => vk != 0).ToList();
            if (vks.Count == 0) continue;

            foreach (ushort vk in vks) WindowsInputSender.KeyDown(vk);
            await Task.Delay(35);
            for (int i = vks.Count - 1; i >= 0; i--) WindowsInputSender.KeyUp(vks[i]);
            await Task.Delay(25);
        }
    }

    private static bool IsPressed(ControllerState s, ControllerButton b) => b switch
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
        ControllerButton.L2Button => s.L2Button || s.L2 > 128,
        ControllerButton.R2Button => s.R2Button || s.R2 > 128,
        ControllerButton.L3 => s.L3,
        ControllerButton.R3 => s.R3,
        ControllerButton.Share => s.Share,
        ControllerButton.Options => s.Options,
        ControllerButton.PS => s.PS,
        ControllerButton.TouchpadClick => s.TouchpadClick,
        ControllerButton.Mute => s.Mute,
        _ => false
    };
}
