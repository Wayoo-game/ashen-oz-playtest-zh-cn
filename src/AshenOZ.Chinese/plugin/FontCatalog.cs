using System.Text.Json;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace AshenOZ.Chinese;

internal static class FontCatalog
{
    internal const string DefaultHeadingFontId = "swei-jay-serif-sc-bold";
    internal const string DefaultBodyFontId = "noto-serif-sc-medium";

    private static readonly Dictionary<string, TMP_FontAsset> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Failed = new(StringComparer.OrdinalIgnoreCase);

    internal static FontEntry[] Presets { get; private set; } = Array.Empty<FontEntry>();

    internal static void LoadPresets(string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "runtime-fonts.json");
        if (File.Exists(path))
            Presets = JsonSerializer.Deserialize<FontEntry[]>(File.ReadAllText(path)) ?? Array.Empty<FontEntry>();
    }

    internal static int FindPresetIndex(string? id, int fallback = 0)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            for (var i = 0; i < Presets.Length; i++)
            {
                if (string.Equals(Presets[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }
        return Presets.Length > 0 ? Math.Clamp(fallback, 0, Presets.Length - 1) : 0;
    }

    internal static string GetPresetTitle(int index)
        => Presets.Length > 0 && index >= 0 && index < Presets.Length ? Presets[index].Title : "-";

    internal static bool IsHeadingFont(TMP_FontAsset fontAsset)
    {
        var name = fontAsset.name;
        return name.Contains("HeirofLight", StringComparison.OrdinalIgnoreCase)
            || name.Contains("KaiseiTokumin", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsManagedFont(TMP_FontAsset fontAsset)
    {
        foreach (var cached in Cache.Values)
        {
            if (cached == fontAsset)
                return true;
        }
        return false;
    }

    internal static TMP_FontAsset? GetFont(string id)
    {
        if (Cache.TryGetValue(id, out var cached))
            return cached;
        if (Failed.Contains(id))
            return null;

        var preset = Presets.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
        if (preset == null)
            return null;

        try
        {
            var path = Path.Combine(ChinesePlugin.DataDirectory, preset.File);
            var asset = TMP_FontAsset.CreateFontAsset(
                path,
                0,
                56,
                7,
                GlyphRenderMode.SDFAA,
                2048,
                2048,
                AtlasPopulationMode.Dynamic,
                true);
            if (asset == null || !asset.TryAddCharacters("简体中文", false))
                throw new InvalidDataException("The font did not render the four language-menu characters.");
            asset.name = "AshenOZ zh-CN " + id;
            asset.isMultiAtlasTexturesEnabled = true;
            UnityEngine.Object.DontDestroyOnLoad(asset);
            Cache[id] = asset;
            ChinesePlugin.Logger.LogInfo($"Loaded typography font {id}");
            return asset;
        }
        catch (Exception error)
        {
            Failed.Add(id);
            ChinesePlugin.Logger.LogWarning($"Could not load typography font {id}: {error.Message}");
            return null;
        }
    }

    internal sealed record FontEntry(string Id, string Title, string File);
}
