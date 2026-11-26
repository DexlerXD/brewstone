using Godot;
using BrewStone.Engine.Decks;

namespace BrewStone.Client.Menu;

/// <summary>The settings file shared by the menu and the lobby (user://settings.cfg).</summary>
public static class Settings
{
    private const string Path = "user://settings.cfg";

    /// <summary>The saved settings, or an empty file the first time.</summary>
    public static ConfigFile Load()
    {
        var config = new ConfigFile();
        config.Load(Path);
        return config;
    }

    /// <summary>Changes some values and saves, keeping everything else in the file.</summary>
    public static void Update(Action<ConfigFile> change)
    {
        var config = Load();
        change(config);
        config.Save(Path);
    }

    public static bool Exists => Godot.FileAccess.FileExists(Path);

    // Numeric selections written before the catalog was sorted chronologically.
    private static readonly string[] LegacyFormatIds =
    {
        "standard-2017-12", "standard-2018-03", "standard-boomsday-final",
        "standard-boomsday-release", "standard-witchwood-release", "wild-2017-12", "none",
    };

    public static string FormatId(ConfigFile config, string section)
    {
        var value = config.GetValue(section, "format", GameFormat.Default.Id);
        return value.VariantType == Variant.Type.String
            ? value.AsString()
            : LegacyFormatIds[Math.Clamp(value.AsInt32(), 0, LegacyFormatIds.Length - 1)];
    }

    /// <summary>The card data file chosen in the menu, or one found in the cache.</summary>
    public static string? DataPath
    {
        get
        {
            var path = Load().GetValue("data", "path", "").AsString();
            return !string.IsNullOrEmpty(path) && File.Exists(path) ? path : CardDataStore.FindDefault();
        }
    }
}
