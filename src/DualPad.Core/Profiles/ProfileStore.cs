using System.Text.Json;
using System.Text.Json.Serialization;
using DualPad.Core.Output;

namespace DualPad.Core.Profiles;

public sealed class ProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string ProfilesDirectory { get; }

    public ProfileStore(string? customDirectory = null)
    {
        ProfilesDirectory = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DualPad",
            "Profiles");
    }

    public List<ControllerProfile> LoadAll()
    {
        Directory.CreateDirectory(ProfilesDirectory);
        var profiles = new List<ControllerProfile>();

        foreach (string file in Directory.GetFiles(ProfilesDirectory, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file);
                var profile = JsonSerializer.Deserialize<ControllerProfile>(json, JsonOptions);
                if (profile is not null && !string.IsNullOrWhiteSpace(profile.Name))
                {
                    profile.EnsureCompleteMappings();
                    profiles.Add(profile);
                }
            }
            catch
            {
                // Ignore malformed JSON files rather than failing startup
            }
        }

        if (profiles.Count == 0)
        {
            var xboxDefault = new ControllerProfile
            {
                Name = "Default (Xbox 360)",
                VirtualOutput = VirtualControllerType.Xbox360,
                LightbarR = 59,
                LightbarG = 130,
                LightbarB = 246
            };

            var ds4Native = new ControllerProfile
            {
                Name = "PlayStation Native (DS4)",
                VirtualOutput = VirtualControllerType.DualShock4,
                LightbarPassthrough = true,
                LightbarR = 0,
                LightbarG = 85,
                LightbarB = 255,
                LeftStick = new StickSettings { Deadzone = 0.06 },
                RightStick = new StickSettings { Deadzone = 0.06 }
            };

            Save(xboxDefault);
            Save(ds4Native);
            profiles.Add(xboxDefault);
            profiles.Add(ds4Native);
        }

        return profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void Save(ControllerProfile profile)
    {
        Directory.CreateDirectory(ProfilesDirectory);
        profile.EnsureCompleteMappings();
        string path = GetFilePath(profile.Name);
        string json = JsonSerializer.Serialize(profile, JsonOptions);
        File.WriteAllText(path, json);
    }

    public bool Delete(string profileName)
    {
        string path = GetFilePath(profileName);
        if (File.Exists(path))
        {
            File.Delete(path);
            return true;
        }
        return false;
    }

    public string GetFilePath(string profileName)
    {
        string safe = string.Concat(profileName.Select(c =>
            Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = "Profile";
        }
        return Path.Combine(ProfilesDirectory, $"{safe}.json");
    }
}
