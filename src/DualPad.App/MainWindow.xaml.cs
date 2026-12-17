using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DualPad.Core.Automation;
using DualPad.Core.Hid;
using DualPad.Core.Models;
using DualPad.Core.Output;
using DualPad.Core.Processing;
using DualPad.Core.Profiles;
using DualPad.Core.Setup;
using DualPad.Core.Udp;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace DualPad.App;

public partial class MainWindow : Window
{
    private readonly ControllerManager _manager = new();
    private readonly VirtualControllerSession _virtualSession = new();
    private readonly ProfileStore _profileStore = new();
    private readonly AutoProfileMonitor _autoMonitor = new();
    private readonly MotionMouseEngine _motionMouse = new();
    private readonly MacroEngine _macroEngine = new();
    private readonly DsuMotionServer _udpServer = new();
    private readonly AppSettings _appSettings = AppSettings.Load();
    private WinForms.NotifyIcon? _trayIcon;

    private readonly ObservableCollection<ControllerDevice> _controllers = new();
    private readonly ObservableCollection<ControllerProfile> _profiles = new();
    private readonly Dictionary<ControllerButton, ComboBox> _mappingCombos = new();
    private readonly DispatcherTimer _uiTimer;

    private readonly SolidColorBrush _activeBtnBg = new(Color.FromRgb(0x3B, 0x82, 0xF6));
    private readonly SolidColorBrush _inactiveBtnBg = new(Color.FromRgb(0x24, 0x2A, 0x36));
    private readonly SolidColorBrush _connectedDot = new(Color.FromRgb(0x22, 0xC5, 0x5E));
    private readonly SolidColorBrush _disconnectedDot = new(Color.FromRgb(0xEF, 0x44, 0x44));
    private readonly SolidColorBrush _statusOkBrush = new(Color.FromRgb(0x22, 0xC5, 0x5E));
    private readonly SolidColorBrush _statusWarnBrush = new(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private readonly SolidColorBrush _statusMutedBrush = new(Color.FromRgb(0x9A, 0xA4, 0xB8));

    private ControllerDevice? _selectedController;
    private ControllerProfile? _activeProfile;
    private ControllerProfile? _manualProfile;
    private bool _isAutoSwitched;

    private bool _isUpdatingUi;
    private bool _isUpdatingVirtualMode;
    private volatile bool _rumblePassthroughEnabled = true;
    private volatile bool _lightbarPassthroughEnabled = true;
    private double _rumbleStrength = 1.0;

    private byte _lastStrongRumble;
    private byte _lastWeakRumble;
    private byte? _gameLightbarR;
    private byte? _gameLightbarG;
    private byte? _gameLightbarB;
    private DateTime _lastInputActivityUtc = DateTime.UtcNow;
    private DateTime _lastRainbowUpdateUtc = DateTime.MinValue;
    private double _rainbowHue;
    private bool _wasInRainbowIdle;

    public MainWindow()
    {
        InitializeComponent();

        ControllerCombo.ItemsSource = _controllers;
        ProfileCombo.ItemsSource = _profiles;

        var curves = Enum.GetValues<StickCurveType>();
        LsCurveCombo.ItemsSource = curves;
        RsCurveCombo.ItemsSource = curves;

        GyroModeCombo.ItemsSource = Enum.GetValues<GyroMouseMode>();
        var allButtons = Enum.GetValues<ControllerButton>();
        MacroShiftCombo.ItemsSource = allButtons;
        MacroShiftCombo.SelectedItem = ControllerButton.None;
        MacroTriggerCombo.ItemsSource = allButtons.Where(b => b != ControllerButton.None).ToArray();
        MacroTriggerCombo.SelectedItem = ControllerButton.Share;

        InitializeTrayIcon();
        BuildButtonMappingRows();

        _manager.ControllerConnected += OnControllerConnected;
        _manager.ControllerDisconnected += OnControllerDisconnected;
        _virtualSession.FeedbackReceived += OnVirtualFeedbackReceived;
        _autoMonitor.ForegroundProcessChanged += OnForegroundProcessChanged;

        RumblePassthroughCheck.Checked += (_, _) =>
        {
            _rumblePassthroughEnabled = true;
            if (!_isUpdatingUi && _activeProfile is not null) _activeProfile.RumblePassthrough = true;
        };
        RumblePassthroughCheck.Unchecked += (_, _) =>
        {
            _rumblePassthroughEnabled = false;
            if (!_isUpdatingUi && _activeProfile is not null) _activeProfile.RumblePassthrough = false;
            _selectedController?.SetRumble(0, 0);
            _lastStrongRumble = 0;
            _lastWeakRumble = 0;
        };

        LightbarPassthroughCheck.Checked += (_, _) =>
        {
            _lightbarPassthroughEnabled = true;
            if (!_isUpdatingUi && _activeProfile is not null) _activeProfile.LightbarPassthrough = true;
        };
        LightbarPassthroughCheck.Unchecked += (_, _) =>
        {
            _lightbarPassthroughEnabled = false;
            if (!_isUpdatingUi && _activeProfile is not null) _activeProfile.LightbarPassthrough = false;
            _gameLightbarR = _gameLightbarG = _gameLightbarB = null;
            ApplyLightbarToController();
        };

        RainbowIdleCheck.Checked += (_, _) =>
        {
            if (!_isUpdatingUi && _activeProfile is not null) _activeProfile.RainbowWhenIdle = true;
        };
        RainbowIdleCheck.Unchecked += (_, _) =>
        {
            if (!_isUpdatingUi && _activeProfile is not null) _activeProfile.RainbowWhenIdle = false;
            if (_wasInRainbowIdle)
            {
                _wasInRainbowIdle = false;
                ApplyLightbarToController();
            }
        };

        _uiTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _uiTimer.Tick += UiTimer_Tick;

        Loaded += (_, _) =>
        {
            if (!_appSettings.SkipDriverSetupOnStartup && !DriverChecker.IsViGEmBusInstalled())
            {
                OpenDriverSetupWizard();
            }

            LoadProfiles();
            RefreshRunningApps();
            _manager.Start();
            _autoMonitor.Start(500);
            _uiTimer.Start();
        };

        Closed += (_, _) =>
        {
            _uiTimer.Stop();
            _autoMonitor.Dispose();
            _udpServer.Dispose();
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            DetachSelectedController();
            _virtualSession.Dispose();
            _manager.Dispose();
        };
    }

    private void BuildButtonMappingRows()
    {
        var allTargets = Enum.GetValues<ControllerButton>();
        var editableSources = new[]
        {
            ControllerButton.Cross, ControllerButton.Circle, ControllerButton.Square, ControllerButton.Triangle,
            ControllerButton.L1, ControllerButton.R1, ControllerButton.L2Button, ControllerButton.R2Button,
            ControllerButton.L3, ControllerButton.R3, ControllerButton.Share, ControllerButton.Options,
            ControllerButton.PS, ControllerButton.TouchpadClick,
            ControllerButton.DPadUp, ControllerButton.DPadDown, ControllerButton.DPadLeft, ControllerButton.DPadRight
        };

        foreach (var src in editableSources)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var label = new TextBlock
            {
                Text = src.ToString(),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                Foreground = (Brush)FindResource("TextPrimary")
            };
            Grid.SetColumn(label, 0);

            var arrow = new TextBlock
            {
                Text = "→",
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)FindResource("TextMuted")
            };
            Grid.SetColumn(arrow, 1);

            var combo = new ComboBox
            {
                ItemsSource = allTargets,
                SelectedItem = src,
                Height = 25,
                Tag = src
            };
            combo.SelectionChanged += ButtonMappingCombo_SelectionChanged;
            Grid.SetColumn(combo, 2);

            row.Children.Add(label);
            row.Children.Add(arrow);
            row.Children.Add(combo);

            _mappingCombos[src] = combo;
            ButtonMappingPanel.Children.Add(row);
        }
    }

    private void LoadProfiles()
    {
        _profiles.Clear();
        foreach (var p in _profileStore.LoadAll())
        {
            _profiles.Add(p);
        }

        if (_profiles.Count > 0)
        {
            _manualProfile = _profiles[0];
            ProfileCombo.SelectedItem = _profiles[0];
        }
    }

    private void ApplyProfileToUi(ControllerProfile profile, bool fromAutoSwitch)
    {
        _activeProfile = profile;
        if (!fromAutoSwitch)
        {
            _manualProfile = profile;
            _isAutoSwitched = false;
        }
        else
        {
            _isAutoSwitched = true;
        }

        _isUpdatingUi = true;
        try
        {
            if (!ReferenceEquals(ProfileCombo.SelectedItem, profile))
            {
                ProfileCombo.SelectedItem = profile;
            }

            ProfileNameBox.Text = profile.Name;
            LinkedProcessesTitle.Text = $"PROCESSES LINKED TO \"{profile.Name.ToUpperInvariant()}\"";
            RefreshLinkedProcessesList();

            // Lightbar & Rumble
            SliderR.Value = profile.LightbarR;
            SliderG.Value = profile.LightbarG;
            SliderB.Value = profile.LightbarB;
            RumblePassthroughCheck.IsChecked = profile.RumblePassthrough;
            _rumblePassthroughEnabled = profile.RumblePassthrough;
            LightbarPassthroughCheck.IsChecked = profile.LightbarPassthrough;
            _lightbarPassthroughEnabled = profile.LightbarPassthrough;
            RainbowIdleCheck.IsChecked = profile.RainbowWhenIdle;

            // Stick tuning
            LsDeadzoneSlider.Value = profile.LeftStick.Deadzone;
            LsAntiDzSlider.Value = profile.LeftStick.AntiDeadzone;
            LsSensSlider.Value = profile.LeftStick.Sensitivity;
            LsCurveCombo.SelectedItem = profile.LeftStick.Curve;
            LsInvertXCheck.IsChecked = profile.LeftStick.InvertX;
            LsInvertYCheck.IsChecked = profile.LeftStick.InvertY;

            RsDeadzoneSlider.Value = profile.RightStick.Deadzone;
            RsAntiDzSlider.Value = profile.RightStick.AntiDeadzone;
            RsSensSlider.Value = profile.RightStick.Sensitivity;
            RsCurveCombo.SelectedItem = profile.RightStick.Curve;
            RsInvertXCheck.IsChecked = profile.RightStick.InvertX;
            RsInvertYCheck.IsChecked = profile.RightStick.InvertY;

            // Triggers & Rumble Strength
            L2DeadzoneSlider.Value = profile.LeftTrigger.Deadzone;
            R2DeadzoneSlider.Value = profile.RightTrigger.Deadzone;
            RumbleStrengthSlider.Value = profile.RumbleStrength;
            _rumbleStrength = profile.RumbleStrength;

            // Phase 4: Touchpad-as-Mouse, Gyro-to-Mouse & Macros
            profile.Touchpad ??= new TouchpadSettings();
            profile.Gyro ??= new GyroSettings();
            profile.Macros ??= new List<MacroDefinition>();

            TouchMouseEnabledCheck.IsChecked = profile.Touchpad.MouseEnabled;
            TouchTapClickCheck.IsChecked = profile.Touchpad.TapToClick;
            TouchTwoFingerScrollCheck.IsChecked = profile.Touchpad.TwoFingerScroll;
            TouchSensSlider.Value = profile.Touchpad.Sensitivity;

            GyroModeCombo.SelectedItem = profile.Gyro.Mode;
            GyroSensSlider.Value = profile.Gyro.Sensitivity;
            GyroDzSlider.Value = profile.Gyro.Deadzone;
            GyroInvertXCheck.IsChecked = profile.Gyro.InvertX;
            GyroInvertYCheck.IsChecked = profile.Gyro.InvertY;
            UpdatePhase4Labels();
            RefreshMacrosList();

            UpdateTuningValueLabels();

            // Button mappings
            profile.EnsureCompleteMappings();
            foreach (var (src, combo) in _mappingCombos)
            {
                combo.SelectedItem = profile.ButtonMappings.TryGetValue(src, out var dst) ? dst : src;
            }

            // Virtual output mode
            int targetIdx = profile.VirtualOutput switch
            {
                VirtualControllerType.Xbox360 => 1,
                VirtualControllerType.DualShock4 => 2,
                _ => 0
            };
            SwitchVirtualOutput(profile.VirtualOutput, targetIdx);
            ApplyLightbarToController();
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void UpdateTuningValueLabels()
    {
        LsDeadzoneVal.Text = $"{Math.Round(LsDeadzoneSlider.Value * 100)}%";
        LsAntiDzVal.Text = $"{Math.Round(LsAntiDzSlider.Value * 100)}%";
        LsSensVal.Text = $"{LsSensSlider.Value:0.00}x";

        RsDeadzoneVal.Text = $"{Math.Round(RsDeadzoneSlider.Value * 100)}%";
        RsAntiDzVal.Text = $"{Math.Round(RsAntiDzSlider.Value * 100)}%";
        RsSensVal.Text = $"{RsSensSlider.Value:0.00}x";

        L2DeadzoneVal.Text = $"{Math.Round(L2DeadzoneSlider.Value * 100)}%";
        R2DeadzoneVal.Text = $"{Math.Round(R2DeadzoneSlider.Value * 100)}%";
        RumbleStrengthVal.Text = $"{Math.Round(RumbleStrengthSlider.Value * 100)}%";
    }

    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi || ProfileCombo.SelectedItem is not ControllerProfile selected)
        {
            return;
        }

        ApplyProfileToUi(selected, fromAutoSwitch: false);
    }

    private void ProfileTuning_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null)
        {
            return;
        }

        _activeProfile.LeftStick.Deadzone = Math.Round(LsDeadzoneSlider.Value, 2);
        _activeProfile.LeftStick.AntiDeadzone = Math.Round(LsAntiDzSlider.Value, 2);
        _activeProfile.LeftStick.Sensitivity = Math.Round(LsSensSlider.Value, 2);

        _activeProfile.RightStick.Deadzone = Math.Round(RsDeadzoneSlider.Value, 2);
        _activeProfile.RightStick.AntiDeadzone = Math.Round(RsAntiDzSlider.Value, 2);
        _activeProfile.RightStick.Sensitivity = Math.Round(RsSensSlider.Value, 2);

        _activeProfile.LeftTrigger.Deadzone = Math.Round(L2DeadzoneSlider.Value, 2);
        _activeProfile.RightTrigger.Deadzone = Math.Round(R2DeadzoneSlider.Value, 2);
        _activeProfile.RumbleStrength = Math.Round(RumbleStrengthSlider.Value, 2);
        _rumbleStrength = _activeProfile.RumbleStrength;

        UpdateTuningValueLabels();
    }

    private void ProfileTuning_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null)
        {
            return;
        }

        if (LsCurveCombo.SelectedItem is StickCurveType lsCurve)
            _activeProfile.LeftStick.Curve = lsCurve;
        if (RsCurveCombo.SelectedItem is StickCurveType rsCurve)
            _activeProfile.RightStick.Curve = rsCurve;
    }

    private void ProfileTuning_CheckedChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null)
        {
            return;
        }

        _activeProfile.LeftStick.InvertX = LsInvertXCheck.IsChecked == true;
        _activeProfile.LeftStick.InvertY = LsInvertYCheck.IsChecked == true;
        _activeProfile.RightStick.InvertX = RsInvertXCheck.IsChecked == true;
        _activeProfile.RightStick.InvertY = RsInvertYCheck.IsChecked == true;
    }

    private void ButtonMappingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null)
        {
            return;
        }

        if (sender is ComboBox combo && combo.Tag is ControllerButton src && combo.SelectedItem is ControllerButton dst)
        {
            _activeProfile.ButtonMappings[src] = dst;
        }
    }

    private void ResetMappings_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null) return;
        _activeProfile.ButtonMappings = ControllerProfile.CreateDefaultMappings();
        _isUpdatingUi = true;
        foreach (var (src, combo) in _mappingCombos)
        {
            combo.SelectedItem = src;
        }
        _isUpdatingUi = false;
        ProfileSaveStatusText.Text = "Mappings reset (click Save Profile to persist).";
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null) return;

        string newName = ProfileNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            ProfileSaveStatusText.Text = "Profile name cannot be empty.";
            return;
        }

        if (!string.Equals(_activeProfile.Name, newName, StringComparison.OrdinalIgnoreCase))
        {
            _profileStore.Delete(_activeProfile.Name);
            _activeProfile.Name = newName;
            ProfileCombo.Items.Refresh();
        }

        _profileStore.Save(_activeProfile);
        LinkedProcessesTitle.Text = $"PROCESSES LINKED TO \"{_activeProfile.Name.ToUpperInvariant()}\"";
        ProfileSaveStatusText.Text = $"Saved \"{_activeProfile.Name}\" at {DateTime.Now:HH:mm:ss}";
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        int n = _profiles.Count + 1;
        string name = $"Custom Profile {n}";
        while (_profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            n++;
            name = $"Custom Profile {n}";
        }

        var created = new ControllerProfile { Name = name };
        _profileStore.Save(created);
        _profiles.Add(created);
        ApplyProfileToUi(created, fromAutoSwitch: false);
        ProfileSaveStatusText.Text = $"Created \"{name}\".";
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null || _profiles.Count <= 1)
        {
            ProfileSaveStatusText.Text = "At least one profile must remain.";
            return;
        }

        var toDelete = _activeProfile;
        _profileStore.Delete(toDelete.Name);
        _profiles.Remove(toDelete);
        ApplyProfileToUi(_profiles[0], fromAutoSwitch: false);
        ProfileSaveStatusText.Text = $"Deleted \"{toDelete.Name}\".";
    }

    private void OpenProfilesFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_profileStore.ProfilesDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", _profileStore.ProfilesDirectory) { UseShellExecute = true });
    }

    // === AUTO-PROFILES ===

    private void AutoProfileEnabled_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _autoMonitor.IsEnabled = AutoProfileEnabledCheck.IsChecked == true;
    }

    private void OnForegroundProcessChanged(string procName)
    {
        Dispatcher.BeginInvoke(() =>
        {
            string displayProc = string.IsNullOrWhiteSpace(procName) ? "--" : $"{procName}.exe";
            if (AutoProfileEnabledCheck.IsChecked != true)
            {
                AutoProfileStatusText.Text = $"Active foreground window: {displayProc} (Auto-Profile paused)";
                return;
            }

            var matched = _profiles.FirstOrDefault(p =>
                p.AutoProfileProcesses.Any(x => string.Equals(x, procName, StringComparison.OrdinalIgnoreCase)));

            if (matched is not null)
            {
                if (!ReferenceEquals(_activeProfile, matched))
                {
                    ApplyProfileToUi(matched, fromAutoSwitch: true);
                }
                AutoProfileStatusText.Text = $"Active foreground window: {displayProc} → Auto-switched to \"{matched.Name}\"";
            }
            else
            {
                if (_isAutoSwitched && AutoProfileRevertCheck.IsChecked == true && _manualProfile is not null)
                {
                    ApplyProfileToUi(_manualProfile, fromAutoSwitch: false);
                }
                AutoProfileStatusText.Text = $"Active foreground window: {displayProc} (Using \"{_activeProfile?.Name ?? "--"}\")";
            }
        });
    }

    private void RefreshLinkedProcessesList()
    {
        LinkedProcessesList.ItemsSource = null;
        if (_activeProfile is not null)
        {
            LinkedProcessesList.ItemsSource = _activeProfile.AutoProfileProcesses;
        }
    }

    private void RefreshRunningApps()
    {
        RunningAppsList.ItemsSource = AutoProfileMonitor.GetRunningWindowedProcesses();
    }

    private void RefreshRunningApps_Click(object sender, RoutedEventArgs e) => RefreshRunningApps();

    private void AddManualProcess_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null) return;
        string proc = ManualProcessBox.Text.Trim();
        if (proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            proc = proc[..^4];

        if (string.IsNullOrWhiteSpace(proc)) return;

        LinkProcessToActiveProfile(proc);
        ManualProcessBox.Clear();
    }

    private void LinkRunningApp_Click(object sender, RoutedEventArgs e)
    {
        if (RunningAppsList.SelectedItem is string proc)
        {
            LinkProcessToActiveProfile(proc);
        }
    }

    private void LinkProcessToActiveProfile(string procName)
    {
        if (_activeProfile is null) return;

        if (!_activeProfile.AutoProfileProcesses.Any(x => string.Equals(x, procName, StringComparison.OrdinalIgnoreCase)))
        {
            _activeProfile.AutoProfileProcesses.Add(procName);
            _profileStore.Save(_activeProfile);
            RefreshLinkedProcessesList();
        }
    }

    private void RemoveLinkedProcess_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null || LinkedProcessesList.SelectedItem is not string proc) return;
        _activeProfile.AutoProfileProcesses.Remove(proc);
        _profileStore.Save(_activeProfile);
        RefreshLinkedProcessesList();
    }

    // === CONTROLLER & VIRTUAL OUTPUT ===

    private void OnControllerConnected(ControllerDevice device)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!_controllers.Contains(device))
            {
                _controllers.Add(device);
            }

            if (_selectedController is null)
            {
                ControllerCombo.SelectedItem = device;
            }
        });
    }

    private void OnControllerDisconnected(ControllerDevice device)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _controllers.Remove(device);

            if (ReferenceEquals(_selectedController, device))
            {
                DetachSelectedController();
                var next = _controllers.FirstOrDefault();
                ControllerCombo.SelectedItem = next;
                if (next is null)
                {
                    RenderDisconnected();
                }
            }
        });
    }

    private void ControllerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        DetachSelectedController();
        _selectedController = ControllerCombo.SelectedItem as ControllerDevice;

        if (_selectedController is not null)
        {
            _selectedController.StateReceived += OnControllerStateReceived;
            ApplyLightbarToController();
            ApplyUsbSpeakerToController();
        }
        else
        {
            RenderDisconnected();
        }
    }

    private void DetachSelectedController()
    {
        if (_selectedController is not null)
        {
            _selectedController.StateReceived -= OnControllerStateReceived;
            _selectedController.SetRumble(0, 0);
            _selectedController = null;
        }
    }

    private void OnControllerStateReceived(ControllerDevice device, ControllerState rawState)
    {
        var profile = _activeProfile;

        // Phase 4: Touchpad/Gyro mouse, Macros, and Cemuhook UDP motion server
        _motionMouse.Process(rawState, profile);
        _macroEngine.Process(rawState, profile);
        if (_udpServer.IsRunning)
        {
            _udpServer.PublishState(rawState, device.ConnectionType);
        }

        if (_virtualSession.IsConnected)
        {
            var processed = InputProcessor.Apply(rawState, profile);
            _virtualSession.SubmitState(processed);
        }
    }

    private void OnVirtualFeedbackReceived(FeedbackEvent fb)
    {
        byte scaledLarge = (byte)Math.Clamp(Math.Round(fb.LargeMotor * _rumbleStrength), 0, 255);
        byte scaledSmall = (byte)Math.Clamp(Math.Round(fb.SmallMotor * _rumbleStrength), 0, 255);
        _lastStrongRumble = scaledLarge;
        _lastWeakRumble = scaledSmall;

        var controller = _selectedController;
        if (controller is null) return;

        bool sendRumble = _rumblePassthroughEnabled;
        bool sendLightbar = _lightbarPassthroughEnabled &&
                            fb.LightbarR.HasValue &&
                            fb.LightbarG.HasValue &&
                            fb.LightbarB.HasValue;

        if (sendLightbar)
        {
            _gameLightbarR = fb.LightbarR;
            _gameLightbarG = fb.LightbarG;
            _gameLightbarB = fb.LightbarB;
        }

        if (sendRumble && sendLightbar)
        {
            var outState = controller.GetOutputState();
            outState.LeftMotor = scaledLarge;
            outState.RightMotor = scaledSmall;
            outState.LightbarR = fb.LightbarR!.Value;
            outState.LightbarG = fb.LightbarG!.Value;
            outState.LightbarB = fb.LightbarB!.Value;
            controller.SendOutput(outState);
        }
        else if (sendRumble)
        {
            controller.SetRumble(scaledLarge, scaledSmall);
        }
        else if (sendLightbar)
        {
            controller.SetLightbar(fb.LightbarR!.Value, fb.LightbarG!.Value, fb.LightbarB!.Value);
        }
    }

    private void VirtualModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingVirtualMode || _isUpdatingUi)
        {
            return;
        }

        if (VirtualModeCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string tag)
        {
            return;
        }

        var mode = tag switch
        {
            "Xbox360" => VirtualControllerType.Xbox360,
            "DualShock4" => VirtualControllerType.DualShock4,
            _ => VirtualControllerType.None
        };

        if (_activeProfile is not null)
        {
            _activeProfile.VirtualOutput = mode;
        }

        SwitchVirtualOutput(mode, VirtualModeCombo.SelectedIndex);
    }

    private void SwitchVirtualOutput(VirtualControllerType mode, int comboIndex)
    {
        bool ok = _virtualSession.SwitchMode(mode);
        if (mode != VirtualControllerType.DualShock4)
        {
            _gameLightbarR = _gameLightbarG = _gameLightbarB = null;
        }

        VirtualStatusText.Text = $"Status: {_virtualSession.StatusMessage}";
        VirtualStatusText.Foreground = !ok
            ? _statusWarnBrush
            : (_virtualSession.IsConnected ? _statusOkBrush : _statusMutedBrush);

        _isUpdatingVirtualMode = true;
        VirtualModeCombo.SelectedIndex = ok ? comboIndex : 0;
        _isUpdatingVirtualMode = false;
    }

    private void ColorPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;

        string[] parts = tag.Split(',');
        if (parts.Length == 3 &&
            byte.TryParse(parts[0], out byte r) &&
            byte.TryParse(parts[1], out byte g) &&
            byte.TryParse(parts[2], out byte b))
        {
            _isUpdatingUi = true;
            SliderR.Value = r;
            SliderG.Value = g;
            SliderB.Value = b;
            _isUpdatingUi = false;
            ApplyLightbarToController();
        }
    }

    private void LightbarSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _isUpdatingUi) return;
        ApplyLightbarToController();
    }

    private void ApplyLightbarToController()
    {
        byte r = (byte)Math.Round(SliderR.Value);
        byte g = (byte)Math.Round(SliderG.Value);
        byte b = (byte)Math.Round(SliderB.Value);

        if (_activeProfile is not null)
        {
            _activeProfile.LightbarR = r;
            _activeProfile.LightbarG = g;
            _activeProfile.LightbarB = b;
        }

        ValR.Text = r.ToString();
        ValG.Text = g.ToString();
        ValB.Text = b.ToString();
        LightbarPreview.Background = new SolidColorBrush(Color.FromRgb(r, g, b));

        _selectedController?.SetLightbar(r, g, b);
    }

    private async void TestRumbleButton_Click(object sender, RoutedEventArgs e)
    {
        var controller = _selectedController;
        if (controller is null) return;

        TestRumbleButton.IsEnabled = false;
        try
        {
            byte strong = (byte)Math.Clamp(Math.Round(180 * _rumbleStrength), 0, 255);
            byte weak = (byte)Math.Clamp(Math.Round(140 * _rumbleStrength), 0, 255);
            _lastStrongRumble = strong;
            _lastWeakRumble = weak;
            controller.SetRumble(strong, weak);
            await Task.Delay(450);
        }
        finally
        {
            _lastStrongRumble = 0;
            _lastWeakRumble = 0;
            controller.SetRumble(0, 0);
            TestRumbleButton.IsEnabled = true;
        }
    }

    private void RescanButton_Click(object sender, RoutedEventArgs e) => _manager.ScanNow();

    private void DriverSetupButton_Click(object sender, RoutedEventArgs e) => OpenDriverSetupWizard();

    private void OpenDriverSetupWizard()
    {
        var wizard = new DriverSetupWindow(_appSettings) { Owner = this };
        wizard.ShowDialog();
    }

    private void UsbSpeaker_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        ApplyUsbSpeakerToController();
    }

    private void UsbSpeakerVol_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        UsbSpeakerVolVal.Text = $"{Math.Round(UsbSpeakerVolSlider.Value / 79.0 * 100)}%";
        if (UsbSpeakerCheck.IsChecked == true)
        {
            ApplyUsbSpeakerToController();
        }
    }

    private void ApplyUsbSpeakerToController()
    {
        bool enabled = UsbSpeakerCheck.IsChecked == true;
        byte vol = (byte)Math.Clamp(Math.Round(UsbSpeakerVolSlider.Value), 0, 79);
        UsbSpeakerVolVal.Text = $"{Math.Round(vol / 79.0 * 100)}%";
        _selectedController?.SetUsbAudio(enabled, vol);
    }

    // === PHASE 4: MOTION, MACROS, UDP & SYSTEM TRAY ===

    private void InitializeTrayIcon()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Show DualPad", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Close));

        Drawing.Icon trayIconImage = Drawing.SystemIcons.Application;
        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
            {
                trayIconImage = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath) ?? trayIconImage;
            }
        }
        catch { }

        _trayIcon = new WinForms.NotifyIcon
        {
            Text = "DualPad — Controller Hub",
            Icon = trayIconImage,
            ContextMenuStrip = menu,
            Visible = false
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && MinimizeToTrayCheck.IsChecked == true)
        {
            HideToTray();
        }
    }

    private void HideToTray_Click(object sender, RoutedEventArgs e) => HideToTray();

    private void HideToTray()
    {
        if (_trayIcon is null) return;
        Hide();
        _trayIcon.Visible = true;
    }

    private void RestoreFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            if (_trayIcon is not null) _trayIcon.Visible = false;
        });
    }

    private void UpdatePhase4Labels()
    {
        TouchSensVal.Text = $"{TouchSensSlider.Value:0.00}x";
        GyroSensVal.Text = $"{GyroSensSlider.Value:0.00}x";
        GyroDzVal.Text = $"{Math.Round(GyroDzSlider.Value)}";
    }

    private void Phase4Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null) return;

        _activeProfile.Touchpad.MouseEnabled = TouchMouseEnabledCheck.IsChecked == true;
        _activeProfile.Touchpad.TapToClick = TouchTapClickCheck.IsChecked == true;
        _activeProfile.Touchpad.TwoFingerScroll = TouchTwoFingerScrollCheck.IsChecked == true;
        _activeProfile.Gyro.InvertX = GyroInvertXCheck.IsChecked == true;
        _activeProfile.Gyro.InvertY = GyroInvertYCheck.IsChecked == true;
    }

    private void Phase4Sliders_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null) return;

        _activeProfile.Touchpad.Sensitivity = Math.Round(TouchSensSlider.Value, 2);
        _activeProfile.Gyro.Sensitivity = Math.Round(GyroSensSlider.Value, 2);
        _activeProfile.Gyro.Deadzone = (int)Math.Round(GyroDzSlider.Value);
        UpdatePhase4Labels();
    }

    private void Phase4Combo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingUi || _activeProfile is null) return;

        if (GyroModeCombo.SelectedItem is GyroMouseMode mode)
        {
            _activeProfile.Gyro.Mode = mode;
        }
    }

    private void UdpServerCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;

        if (UdpServerEnabledCheck.IsChecked == true)
        {
            bool ok = _udpServer.Start(26760);
            UdpStatusText.Text = $"UDP Server: {_udpServer.StatusMessage} | Clients: {_udpServer.ConnectedClientCount}";
            UdpStatusText.Foreground = ok ? _statusOkBrush : _statusWarnBrush;
        }
        else
        {
            _udpServer.Stop();
            UdpStatusText.Text = "UDP Server: Stopped";
            UdpStatusText.Foreground = _statusMutedBrush;
        }
    }

    private void RefreshMacrosList()
    {
        MacrosList.ItemsSource = null;
        if (_activeProfile is not null)
        {
            MacrosList.ItemsSource = _activeProfile.Macros;
        }
    }

    private void AddMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null) return;
        string name = MacroNameBox.Text.Trim();
        string seq = MacroSeqBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(seq)) return;

        var trigger = MacroTriggerCombo.SelectedItem is ControllerButton tb ? tb : ControllerButton.Share;
        var shift = MacroShiftCombo.SelectedItem is ControllerButton sb ? sb : ControllerButton.None;

        _activeProfile.Macros.Add(new MacroDefinition
        {
            Name = name,
            TriggerButton = trigger,
            ShiftModifier = shift,
            Sequence = seq,
            Enabled = true
        });
        _profileStore.Save(_activeProfile);
        RefreshMacrosList();
    }

    private void RemoveMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is null || MacrosList.SelectedItem is not MacroDefinition selected) return;
        _activeProfile.Macros.Remove(selected);
        _profileStore.Save(_activeProfile);
        RefreshMacrosList();
    }

    private void TestMacro_Click(object sender, RoutedEventArgs e)
    {
        if (MacrosList.SelectedItem is MacroDefinition selected)
        {
            Task.Run(() => MacroEngine.ExecuteSequenceAsync(selected.Sequence));
        }
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (_udpServer.IsRunning)
        {
            UdpStatusText.Text = $"UDP Server: {_udpServer.StatusMessage} | Clients: {_udpServer.ConnectedClientCount}";
        }

        StrongRumbleBar.Value = _lastStrongRumble;
        WeakRumbleBar.Value = _lastWeakRumble;
        RumbleMeterText.Text = $"Strong: {_lastStrongRumble}   |   Weak: {_lastWeakRumble}";

        if (_lightbarPassthroughEnabled && _virtualSession.ActiveType == VirtualControllerType.DualShock4 &&
            _gameLightbarR.HasValue && _gameLightbarG.HasValue && _gameLightbarB.HasValue)
        {
            LightbarPreview.Background = new SolidColorBrush(Color.FromRgb(
                _gameLightbarR.Value, _gameLightbarG.Value, _gameLightbarB.Value));
        }

        var controller = _selectedController;
        if (controller is null)
        {
            RenderDisconnected();
            return;
        }

        var rawState = controller.GetSnapshot();
        var processed = InputProcessor.Apply(rawState, _activeProfile);
        RenderState(controller, processed);
        UpdateIdleRainbow(controller, rawState);
    }

    private void UpdateIdleRainbow(ControllerDevice controller, ControllerState s)
    {
        if (HasUserInput(s))
        {
            _lastInputActivityUtc = DateTime.UtcNow;
            if (_wasInRainbowIdle)
            {
                _wasInRainbowIdle = false;
                ApplyLightbarToController();
            }
            return;
        }

        if (RainbowIdleCheck.IsChecked != true) return;

        if (_lightbarPassthroughEnabled &&
            _virtualSession.ActiveType == VirtualControllerType.DualShock4 &&
            _gameLightbarR.HasValue)
        {
            return;
        }

        var now = DateTime.UtcNow;
        int idleSec = _activeProfile?.IdleRainbowSeconds ?? 5;
        if ((now - _lastInputActivityUtc).TotalSeconds < idleSec) return;

        _wasInRainbowIdle = true;
        if ((now - _lastRainbowUpdateUtc).TotalMilliseconds < 50) return;

        _lastRainbowUpdateUtc = now;
        _rainbowHue = (_rainbowHue + 3.0) % 360.0;
        var (r, g, b) = HsvToRgb(_rainbowHue, 1.0, 1.0);
        LightbarPreview.Background = new SolidColorBrush(Color.FromRgb(r, g, b));
        controller.SetLightbar(r, g, b);
    }

    private static bool HasUserInput(ControllerState s) =>
        s.Cross || s.Circle || s.Square || s.Triangle ||
        s.DPadUp || s.DPadDown || s.DPadLeft || s.DPadRight ||
        s.L1 || s.R1 || s.L2Button || s.R2Button || s.L3 || s.R3 ||
        s.Share || s.Options || s.PS || s.TouchpadClick || s.Mute ||
        s.Touch1.IsActive || s.Touch2.IsActive ||
        s.L2 > 15 || s.R2 > 15 ||
        Math.Abs(s.LeftStickX - 128) > 24 || Math.Abs(s.LeftStickY - 128) > 24 ||
        Math.Abs(s.RightStickX - 128) > 24 || Math.Abs(s.RightStickY - 128) > 24;

    private static (byte R, byte G, byte B) HsvToRgb(double hue, double saturation, double value)
    {
        double c = value * saturation;
        double x = c * (1 - Math.Abs((hue / 60.0) % 2 - 1));
        double m = value - c;

        var (r1, g1, b1) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return ((byte)Math.Round((r1 + m) * 255), (byte)Math.Round((g1 + m) * 255), (byte)Math.Round((b1 + m) * 255));
    }

    private void RenderDisconnected()
    {
        StatusDot.Fill = _disconnectedDot;
        ConnectionText.Text = "Disconnected";
        BatteryText.Text = "Battery: --%";
        PollRateText.Text = "0 Hz (0.0 ms)";
        DiagVidPidText.Text = "VID / PID: --";
        DiagReportText.Text = "Report ID: -- (Telemetry: --)";
        DiagPacketsText.Text = "Packets: 0";
        bool hidHideRunning = Process.GetProcessesByName("HidHideWatchdog").Length > 0;
        DiagHintText.Text = hidHideRunning
            ? "No controller visible. HidHide is active on this PC and may be cloaking your controller — add DualPad.exe to HidHide Configuration Client (Applications tab) or disable cloaking, then click Rescan."
            : "No supported controller detected. Connect a DualShock 4 or DualSense over USB or Bluetooth and click Rescan.";
    }

    private void RenderState(ControllerDevice controller, ControllerState s)
    {
        StatusDot.Fill = _connectedDot;
        ConnectionText.Text = $"{controller.ConnectionType}";
        BatteryText.Text = s.HasExtendedTelemetry
            ? $"Battery: {s.BatteryPercent}%{(s.IsCharging ? " ⚡" : "")}"
            : "Battery: N/A (Basic BT)";
        PollRateText.Text = $"{s.PollRateHz:0} Hz ({s.IntervalMs:0.0} ms)";

        Canvas.SetLeft(LeftStickDot, 58 + s.LeftStickXNorm * 52);
        Canvas.SetTop(LeftStickDot, 58 + s.LeftStickYNorm * 52);
        LeftStickText.Text = $"L-Stick: {s.LeftStickX,3}, {s.LeftStickY,3}";

        Canvas.SetLeft(RightStickDot, 58 + s.RightStickXNorm * 52);
        Canvas.SetTop(RightStickDot, 58 + s.RightStickYNorm * 52);
        RightStickText.Text = $"R-Stick: {s.RightStickX,3}, {s.RightStickY,3}";

        L2Bar.Value = s.L2;
        L2Text.Text = $"L2: {s.L2}";
        R2Bar.Value = s.R2;
        R2Text.Text = $"R2: {s.R2}";

        SetBtn(BtnUp, s.DPadUp);
        SetBtn(BtnDown, s.DPadDown);
        SetBtn(BtnLeft, s.DPadLeft);
        SetBtn(BtnRight, s.DPadRight);

        SetBtn(BtnCross, s.Cross);
        SetBtn(BtnCircle, s.Circle);
        SetBtn(BtnSquare, s.Square);
        SetBtn(BtnTriangle, s.Triangle);

        SetBtn(BtnL1, s.L1);
        SetBtn(BtnR1, s.R1);
        SetBtn(BtnL2, s.L2Button);
        SetBtn(BtnR2, s.R2Button);
        SetBtn(BtnL3, s.L3);
        SetBtn(BtnR3, s.R3);

        SetBtn(BtnShare, s.Share);
        SetBtn(BtnOptions, s.Options);
        SetBtn(BtnPS, s.PS);
        SetBtn(BtnTouchClick, s.TouchpadClick);
        SetBtn(BtnMute, s.Mute);

        RenderTouchPoint(TouchDot1, s.Touch1, s.TouchpadWidth, s.TouchpadHeight);
        RenderTouchPoint(TouchDot2, s.Touch2, s.TouchpadWidth, s.TouchpadHeight);
        string t1 = s.Touch1.IsActive ? $"({s.Touch1.X}, {s.Touch1.Y})" : "--";
        string t2 = s.Touch2.IsActive ? $"({s.Touch2.X}, {s.Touch2.Y})" : "--";
        TouchInfoText.Text = $"Touch 1: {t1}   |   Touch 2: {t2}";

        GyroXText.Text = $"X: {s.GyroX,6}";
        GyroYText.Text = $"Y: {s.GyroY,6}";
        GyroZText.Text = $"Z: {s.GyroZ,6}";
        AccelXText.Text = $"X: {s.AccelX,6}";
        AccelYText.Text = $"Y: {s.AccelY,6}";
        AccelZText.Text = $"Z: {s.AccelZ,6}";

        DiagVidPidText.Text = $"VID / PID: 0x{controller.VendorId:X4} / 0x{controller.ProductId:X4} ({controller.DisplayName})";
        DiagReportText.Text = $"Report ID: 0x{s.ReportId:X2} (Extended: {(s.HasExtendedTelemetry ? "Yes" : "No")})";
        DiagPacketsText.Text = $"Packets: {s.PacketCount:N0}";
        DiagHintText.Text = s.HasExtendedTelemetry
            ? "Receiving full HID reports (sticks, buttons, gyro, accel, touchpad, battery)."
            : "Receiving basic 0x01 HID reports. Extended gyro/touchpad/battery mode was not enabled by the controller.";
    }

    private void SetBtn(Border border, bool pressed) =>
        border.Background = pressed ? _activeBtnBg : _inactiveBtnBg;

    private void RenderTouchPoint(FrameworkElement dot, TouchPoint tp, int padW, int padH)
    {
        if (!tp.IsActive || padW <= 0 || padH <= 0)
        {
            dot.Visibility = Visibility.Collapsed;
            return;
        }

        double w = TouchpadCanvas.ActualWidth > 0 ? TouchpadCanvas.ActualWidth : TouchpadCanvas.Width;
        double h = TouchpadCanvas.ActualHeight > 0 ? TouchpadCanvas.ActualHeight : TouchpadCanvas.Height;
        double x = (tp.X / (double)padW) * w - 9;
        double y = (tp.Y / (double)padH) * h - 9;
        Canvas.SetLeft(dot, Math.Clamp(x, 0, Math.Max(0, w - 18)));
        Canvas.SetTop(dot, Math.Clamp(y, 0, Math.Max(0, h - 18)));
        dot.Visibility = Visibility.Visible;
    }
}
