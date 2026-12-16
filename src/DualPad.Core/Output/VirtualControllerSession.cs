using DualPad.Core.Models;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace DualPad.Core.Output;

public readonly record struct FeedbackEvent(byte LargeMotor, byte SmallMotor, byte? LightbarR, byte? LightbarG, byte? LightbarB);

/// <summary>
/// Manages a virtual Xbox 360 or DualShock 4 controller via ViGEmBus.
/// </summary>
public sealed class VirtualControllerSession : IDisposable
{
    private readonly object _lock = new();
    private ViGEmClient? _client;
    private IXbox360Controller? _xbox;
    private IDualShock4Controller? _ds4;
    private bool _disposed;

    public VirtualControllerType ActiveType { get; private set; } = VirtualControllerType.None;
    public bool IsConnected => ActiveType != VirtualControllerType.None;
    public string StatusMessage { get; private set; } = "Off";

    public event Action<FeedbackEvent>? FeedbackReceived;

    public bool SwitchMode(VirtualControllerType targetType)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return false;
            }

            if (targetType == ActiveType)
            {
                return true;
            }

            DisconnectCurrentLocked();

            if (targetType == VirtualControllerType.None)
            {
                StatusMessage = "Off";
                return true;
            }

            try
            {
                _client ??= new ViGEmClient();

                if (targetType == VirtualControllerType.Xbox360)
                {
                    _xbox = _client.CreateXbox360Controller();
                    _xbox.AutoSubmitReport = false;
                    _xbox.FeedbackReceived += OnXboxFeedback;
                    _xbox.Connect();
                    ActiveType = VirtualControllerType.Xbox360;
                    StatusMessage = "Virtual Xbox 360 Connected";
                }
                else if (targetType == VirtualControllerType.DualShock4)
                {
                    _ds4 = _client.CreateDualShock4Controller();
                    _ds4.AutoSubmitReport = false;
#pragma warning disable CS0618
                    _ds4.FeedbackReceived += OnDs4Feedback;
#pragma warning restore CS0618
                    _ds4.Connect();
                    ActiveType = VirtualControllerType.DualShock4;
                    StatusMessage = "Virtual DualShock 4 Connected";
                }

                return true;
            }
            catch (VigemBusNotFoundException)
            {
                StatusMessage = "ViGEmBus driver not found. Install ViGEmBus and try again.";
                DisconnectCurrentLocked();
                return false;
            }
            catch (Exception ex)
            {
                StatusMessage = $"ViGEm error: {ex.Message}";
                DisconnectCurrentLocked();
                return false;
            }
        }
    }

    public void SubmitState(ControllerState state)
    {
        lock (_lock)
        {
            if (_disposed || ActiveType == VirtualControllerType.None)
            {
                return;
            }

            if (_xbox is not null)
            {
                SubmitXbox360(_xbox, state);
            }
            else if (_ds4 is not null)
            {
                SubmitDualShock4(_ds4, state);
            }
        }
    }

    private static void SubmitXbox360(IXbox360Controller xbox, ControllerState s)
    {
        // Xbox 360 sticks are signed 16-bit (-32768..32767) and Y-axis is inverted relative to DS4 HID
        xbox.SetAxisValue(Xbox360Axis.LeftThumbX, ByteToShortAxis(s.LeftStickX, invert: false));
        xbox.SetAxisValue(Xbox360Axis.LeftThumbY, ByteToShortAxis(s.LeftStickY, invert: true));
        xbox.SetAxisValue(Xbox360Axis.RightThumbX, ByteToShortAxis(s.RightStickX, invert: false));
        xbox.SetAxisValue(Xbox360Axis.RightThumbY, ByteToShortAxis(s.RightStickY, invert: true));

        xbox.SetSliderValue(Xbox360Slider.LeftTrigger, s.L2);
        xbox.SetSliderValue(Xbox360Slider.RightTrigger, s.R2);

        xbox.SetButtonState(Xbox360Button.A, s.Cross);
        xbox.SetButtonState(Xbox360Button.B, s.Circle);
        xbox.SetButtonState(Xbox360Button.X, s.Square);
        xbox.SetButtonState(Xbox360Button.Y, s.Triangle);

        xbox.SetButtonState(Xbox360Button.Up, s.DPadUp);
        xbox.SetButtonState(Xbox360Button.Down, s.DPadDown);
        xbox.SetButtonState(Xbox360Button.Left, s.DPadLeft);
        xbox.SetButtonState(Xbox360Button.Right, s.DPadRight);

        xbox.SetButtonState(Xbox360Button.LeftShoulder, s.L1);
        xbox.SetButtonState(Xbox360Button.RightShoulder, s.R1);
        xbox.SetButtonState(Xbox360Button.LeftThumb, s.L3);
        xbox.SetButtonState(Xbox360Button.RightThumb, s.R3);

        xbox.SetButtonState(Xbox360Button.Back, s.Share);
        xbox.SetButtonState(Xbox360Button.Start, s.Options);
        xbox.SetButtonState(Xbox360Button.Guide, s.PS);

        xbox.SubmitReport();
    }

    private static void SubmitDualShock4(IDualShock4Controller ds4, ControllerState s)
    {
        ds4.SetAxisValue(DualShock4Axis.LeftThumbX, s.LeftStickX);
        ds4.SetAxisValue(DualShock4Axis.LeftThumbY, s.LeftStickY);
        ds4.SetAxisValue(DualShock4Axis.RightThumbX, s.RightStickX);
        ds4.SetAxisValue(DualShock4Axis.RightThumbY, s.RightStickY);

        ds4.SetSliderValue(DualShock4Slider.LeftTrigger, s.L2);
        ds4.SetSliderValue(DualShock4Slider.RightTrigger, s.R2);

        ds4.SetDPadDirection(ToDs4DPad(s));

        ds4.SetButtonState(DualShock4Button.Cross, s.Cross);
        ds4.SetButtonState(DualShock4Button.Circle, s.Circle);
        ds4.SetButtonState(DualShock4Button.Square, s.Square);
        ds4.SetButtonState(DualShock4Button.Triangle, s.Triangle);

        ds4.SetButtonState(DualShock4Button.ShoulderLeft, s.L1);
        ds4.SetButtonState(DualShock4Button.ShoulderRight, s.R1);
        ds4.SetButtonState(DualShock4Button.TriggerLeft, s.L2Button);
        ds4.SetButtonState(DualShock4Button.TriggerRight, s.R2Button);
        ds4.SetButtonState(DualShock4Button.ThumbLeft, s.L3);
        ds4.SetButtonState(DualShock4Button.ThumbRight, s.R3);

        ds4.SetButtonState(DualShock4Button.Share, s.Share);
        ds4.SetButtonState(DualShock4Button.Options, s.Options);
        ds4.SetButtonState(DualShock4SpecialButton.Ps, s.PS);
        ds4.SetButtonState(DualShock4SpecialButton.Touchpad, s.TouchpadClick);

        ds4.SubmitReport();
    }

    private static short ByteToShortAxis(byte value, bool invert)
    {
        int centered = invert ? (127 - value) : (value - 128);
        int scaled = centered * 256;
        if (scaled >= 32512) scaled = short.MaxValue;
        return (short)Math.Clamp(scaled, short.MinValue, short.MaxValue);
    }

    private static DualShock4DPadDirection ToDs4DPad(ControllerState s)
    {
        if (s.DPadUp && s.DPadRight) return DualShock4DPadDirection.Northeast;
        if (s.DPadRight && s.DPadDown) return DualShock4DPadDirection.Southeast;
        if (s.DPadDown && s.DPadLeft) return DualShock4DPadDirection.Southwest;
        if (s.DPadLeft && s.DPadUp) return DualShock4DPadDirection.Northwest;
        if (s.DPadUp) return DualShock4DPadDirection.North;
        if (s.DPadRight) return DualShock4DPadDirection.East;
        if (s.DPadDown) return DualShock4DPadDirection.South;
        if (s.DPadLeft) return DualShock4DPadDirection.West;
        return DualShock4DPadDirection.None;
    }

    private void OnXboxFeedback(object? sender, Xbox360FeedbackReceivedEventArgs e)
    {
        FeedbackReceived?.Invoke(new FeedbackEvent(e.LargeMotor, e.SmallMotor, null, null, null));
    }

    private void OnDs4Feedback(object? sender, DualShock4FeedbackReceivedEventArgs e)
    {
        FeedbackReceived?.Invoke(new FeedbackEvent(
            e.LargeMotor,
            e.SmallMotor,
            e.LightbarColor.Red,
            e.LightbarColor.Green,
            e.LightbarColor.Blue));
    }

    private void DisconnectCurrentLocked()
    {
        if (_xbox is not null)
        {
            _xbox.FeedbackReceived -= OnXboxFeedback;
            try { _xbox.Disconnect(); } catch { }
            _xbox = null;
        }

        if (_ds4 is not null)
        {
#pragma warning disable CS0618
            _ds4.FeedbackReceived -= OnDs4Feedback;
#pragma warning restore CS0618
            try { _ds4.Disconnect(); } catch { }
            _ds4 = null;
        }

        ActiveType = VirtualControllerType.None;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DisconnectCurrentLocked();
            try { _client?.Dispose(); } catch { }
            _client = null;
        }
    }
}
