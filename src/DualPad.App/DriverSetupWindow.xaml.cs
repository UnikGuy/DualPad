using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using DualPad.Core.Setup;

namespace DualPad.App;

public partial class DriverSetupWindow : Window
{
    private readonly AppSettings _settings;
    private DriverStatus _status;

    private readonly SolidColorBrush _okBg = new(Color.FromRgb(0x14, 0x33, 0x22));
    private readonly SolidColorBrush _okFg = new(Color.FromRgb(0x22, 0xC5, 0x5E));
    private readonly SolidColorBrush _warnBg = new(Color.FromRgb(0x3B, 0x26, 0x12));
    private readonly SolidColorBrush _warnFg = new(Color.FromRgb(0xF5, 0x9E, 0x0B));

    public DriverSetupWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        SkipStartupCheck.IsChecked = settings.SkipDriverSetupOnStartup;
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        _status = DriverChecker.CheckAll();

        if (_status.ViGEmBusInstalled)
        {
            VigemBadge.Background = _okBg;
            VigemStatusText.Foreground = _okFg;
            VigemStatusText.Text = "Installed ✓";
        }
        else
        {
            VigemBadge.Background = _warnBg;
            VigemStatusText.Foreground = _warnFg;
            VigemStatusText.Text = "Not Installed";
        }

        if (_status.HidHideInstalled)
        {
            HidHideBadge.Background = _okBg;
            HidHideStatusText.Foreground = _okFg;
            HidHideStatusText.Text = "Installed ✓";
        }
        else
        {
            HidHideBadge.Background = _warnBg;
            HidHideStatusText.Foreground = _warnFg;
            HidHideStatusText.Text = "Not Installed";
        }

        OpenHidHideBtn.IsEnabled = _status.HidHideClientPath is not null;

        ActionNoteText.Text = _status.ViGEmBusInstalled && _status.HidHideInstalled
            ? "All recommended drivers are installed and ready!"
            : "After installing a driver, click 'Re-check Drivers' to refresh status.";
    }

    private void InstallVigemWinget_Click(object sender, RoutedEventArgs e)
    {
        LaunchWingetInstall("ViGEm.ViGEmBus", "ViGEmBus");
    }

    private void InstallHidHideWinget_Click(object sender, RoutedEventArgs e)
    {
        LaunchWingetInstall("Nefarius.HidHide", "HidHide");
    }

    private void LaunchWingetInstall(string packageId, string label)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoExit -Command \"Write-Host 'Installing {label} via winget...' -ForegroundColor Cyan; winget install {packageId}; Write-Host 'Done! You may close this window and click Re-check Drivers in DualPad.' -ForegroundColor Green\"",
                UseShellExecute = true
            });
            ActionNoteText.Text = $"Launched winget installer for {label}. Approve the Windows UAC prompt, then click 'Re-check Drivers'.";
        }
        catch (Exception ex)
        {
            ActionNoteText.Text = $"Could not launch winget: {ex.Message}. Use 'Download from GitHub' instead.";
        }
    }

    private void DownloadVigem_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/nefarius/ViGEmBus/releases/latest");

    private void DownloadHidHide_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/nefarius/HidHide/releases/latest");

    private void OpenHidHide_Click(object sender, RoutedEventArgs e)
    {
        if (_status.HidHideClientPath is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(_status.HidHideClientPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ActionNoteText.Text = $"Could not open HidHide Client: {ex.Message}";
        }
    }

    private void CopyExePath_Click(object sender, RoutedEventArgs e)
    {
        string? exePath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exePath))
        {
            Clipboard.SetText(exePath);
            ActionNoteText.Text = $"Copied to clipboard: {exePath}";
        }
    }

    private void Recheck_Click(object sender, RoutedEventArgs e) => RefreshStatus();

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        _settings.SkipDriverSetupOnStartup = SkipStartupCheck.IsChecked == true;
        _settings.Save();
        Close();
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ActionNoteText.Text = $"Could not open browser: {ex.Message}";
        }
    }
}
