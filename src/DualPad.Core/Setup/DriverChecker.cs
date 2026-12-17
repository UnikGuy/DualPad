using System.Diagnostics;
using System.Text.Json;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;

namespace DualPad.Core.Setup;

public readonly record struct DriverStatus(
    bool ViGEmBusInstalled,
    bool HidHideInstalled,
    string? HidHideClientPath);

public static class DriverChecker
{
    private static readonly string[] HidHideSearchPaths =
    {
        @"C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideClient.exe",
        @"C:\Program Files\Nefarius Software Solutions\HidHide\HidHideClient.exe",
        @"C:\Program Files (x86)\Nefarius Software Solutions\HidHide\HidHideClient.exe"
    };

    public static DriverStatus CheckAll()
    {
        bool vigem = IsViGEmBusInstalled();
        string? hidHideClient = FindHidHideClient();
        bool hidHide = hidHideClient is not null || Process.GetProcessesByName("HidHideWatchdog").Length > 0;
        return new DriverStatus(vigem, hidHide, hidHideClient);
    }

    public static bool IsViGEmBusInstalled()
    {
        try
        {
            using var client = new ViGEmClient();
            return true;
        }
        catch (VigemBusNotFoundException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static string? FindHidHideClient()
    {
        foreach (string path in HidHideSearchPaths)
        {
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}

public sealed class AppSettings
{
    public bool SkipDriverSetupOnStartup { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DualPad",
        "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
        }
        catch
        {
            // Fall back to defaults
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Ignore settings write errors
        }
    }
}
