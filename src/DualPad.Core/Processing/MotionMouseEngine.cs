using System.Diagnostics;
using DualPad.Core.Input;
using DualPad.Core.Models;
using DualPad.Core.Profiles;

namespace DualPad.Core.Processing;

/// <summary>
/// Converts DualShock 4 / DualSense touchpad and gyroscope data into smooth Windows mouse input.
/// </summary>
public sealed class MotionMouseEngine
{
    // Touchpad tracking
    private bool _prevTouch1Active;
    private byte _prevTouch1Id;
    private ushort _prevTouch1X;
    private ushort _prevTouch1Y;
    private ushort _touchStartX;
    private ushort _touchStartY;
    private long _touchStartTicks;
    private bool _hadTwoFingersDuringTouch;
    private bool _prevTouchpadClick;
    private bool _clickWasRight;

    // Sub-pixel accumulators
    private double _accMouseX;
    private double _accMouseY;
    private double _accScrollY;

    public void Process(ControllerState state, ControllerProfile? profile)
    {
        if (profile is null) return;

        if (profile.Touchpad.MouseEnabled)
        {
            ProcessTouchpad(state, profile.Touchpad);
        }

        if (profile.Gyro.Mode != GyroMouseMode.Off)
        {
            ProcessGyro(state, profile.Gyro);
        }

        FlushMouseDeltas();
    }

    private void ProcessTouchpad(ControllerState s, TouchpadSettings cfg)
    {
        var t1 = s.Touch1;
        var t2 = s.Touch2;

        // Physical touchpad click -> left/right mouse button hold
        if (s.TouchpadClick != _prevTouchpadClick)
        {
            if (s.TouchpadClick)
            {
                _clickWasRight = t1.IsActive && t1.X > (s.TouchpadWidth / 2);
                WindowsInputSender.MouseButton(_clickWasRight, down: true);
            }
            else
            {
                WindowsInputSender.MouseButton(_clickWasRight, down: false);
            }
            _prevTouchpadClick = s.TouchpadClick;
        }

        if (t1.IsActive)
        {
            if (!_prevTouch1Active || t1.TrackingId != _prevTouch1Id)
            {
                _touchStartX = t1.X;
                _touchStartY = t1.Y;
                _touchStartTicks = Stopwatch.GetTimestamp();
                _hadTwoFingersDuringTouch = t2.IsActive;
            }
            else
            {
                int dx = t1.X - _prevTouch1X;
                int dy = t1.Y - _prevTouch1Y;

                // Ignore huge wrap glitches
                if (Math.Abs(dx) < 350 && Math.Abs(dy) < 350)
                {
                    if (t2.IsActive && cfg.TwoFingerScroll)
                    {
                        _hadTwoFingersDuringTouch = true;
                        _accScrollY -= dy * 0.85 * cfg.Sensitivity;
                    }
                    else
                    {
                        _accMouseX += dx * 0.75 * cfg.Sensitivity;
                        _accMouseY += dy * 0.75 * cfg.Sensitivity;
                    }
                }
            }

            if (t2.IsActive) _hadTwoFingersDuringTouch = true;

            _prevTouch1Active = true;
            _prevTouch1Id = t1.TrackingId;
            _prevTouch1X = t1.X;
            _prevTouch1Y = t1.Y;
        }
        else if (_prevTouch1Active)
        {
            // Finger lifted: check for quick tap-to-click
            if (cfg.TapToClick)
            {
                double elapsedMs = (Stopwatch.GetTimestamp() - _touchStartTicks) * 1000.0 / Stopwatch.Frequency;
                int moved = Math.Abs(_prevTouch1X - _touchStartX) + Math.Abs(_prevTouch1Y - _touchStartY);
                if (elapsedMs < 220 && moved < 45)
                {
                    WindowsInputSender.MouseClick(rightButton: _hadTwoFingersDuringTouch);
                }
            }

            _prevTouch1Active = false;
            _hadTwoFingersDuringTouch = false;
        }
    }

    private void ProcessGyro(ControllerState s, GyroSettings cfg)
    {
        if (!s.HasExtendedTelemetry || !IsGyroActive(s, cfg.Mode))
        {
            return;
        }

        int yaw = s.GyroY;
        int pitch = s.GyroX;

        if (Math.Abs(yaw) < cfg.Deadzone) yaw = 0;
        if (Math.Abs(pitch) < cfg.Deadzone) pitch = 0;

        if (yaw == 0 && pitch == 0) return;

        // Standard DS4/DualSense orientation: -yaw moves cursor right, -pitch moves cursor up
        double dx = -yaw * 0.012 * cfg.Sensitivity * (cfg.InvertX ? -1.0 : 1.0);
        double dy = -pitch * 0.012 * cfg.Sensitivity * (cfg.InvertY ? -1.0 : 1.0);

        _accMouseX += dx;
        _accMouseY += dy;
    }

    private static bool IsGyroActive(ControllerState s, GyroMouseMode mode) => mode switch
    {
        GyroMouseMode.AlwaysOn => true,
        GyroMouseMode.HoldL2 => s.L2 > 40 || s.L2Button,
        GyroMouseMode.HoldR2 => s.R2 > 40 || s.R2Button,
        GyroMouseMode.HoldL1 => s.L1,
        GyroMouseMode.HoldR1 => s.R1,
        GyroMouseMode.HoldTouchpad => s.Touch1.IsActive || s.TouchpadClick,
        _ => false
    };

    private void FlushMouseDeltas()
    {
        int ix = (int)Math.Truncate(_accMouseX);
        int iy = (int)Math.Truncate(_accMouseY);
        if (ix != 0 || iy != 0)
        {
            _accMouseX -= ix;
            _accMouseY -= iy;
            WindowsInputSender.MoveMouseRelative(ix, iy);
        }

        int scroll = (int)Math.Truncate(_accScrollY);
        if (Math.Abs(scroll) >= 24)
        {
            _accScrollY -= scroll;
            WindowsInputSender.MouseWheel(scroll);
        }
    }
}
