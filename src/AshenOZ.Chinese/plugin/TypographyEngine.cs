using System.Text.Json;
using AshenOZ.UI;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;

namespace AshenOZ.Chinese;

internal enum FontMode
{
    DualReplace = 0,
    SingleReplace = 1,
    Fallback = 2,
}

internal sealed record BaseNodeRule(string? PresetId, float Size, bool Auto, float Min, float Max);

internal sealed record NodeOverride(string? FontId, bool? AutoSize, float? Size, float? Min, float? Max);

internal sealed record UserConfig(
    string Mode,
    string HeadingFontId,
    string BodyFontId,
    float HeadingScale,
    float BodyScale,
    bool? AutoShrinkOnOverflow = null,
    Dictionary<string, NodeOverride>? NodeOverrides = null);

internal sealed record VisibleNodeInfo(
    string NodeKey,
    string Preview,
    bool Overflow,
    float CurrentSize,
    float OriginalSize,
    float OriginalMin,
    float OriginalMax);

internal sealed record TextState(
    TMP_Text Text,
    string NodeKey,
    TMP_FontAsset Font,
    Material Material,
    bool AutoSizing,
    float Size,
    float Min,
    float Max,
    bool IsHeading,
    TMP_FontAsset? Replacement,
    string LastText);

/// <summary>
/// Shared runtime typography engine used by both LiveControls and headless SimpleMode.
/// Resolves base node rules, user overrides, dynamic text sizing, overflow shrink, and clean language restore.
/// </summary>
internal sealed class TypographyEngine
{
    private const int SimplePruneThreshold = 256;

    private readonly Dictionary<string, BaseNodeRule> baseNodeRules = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NodeOverride> nodeOverrides = new(StringComparer.Ordinal);
    private readonly Dictionary<int, TextState> trackedText = new();
    private readonly Dictionary<int, (TMP_FontAsset Base, TMP_FontAsset Added)> addedFallbacks = new();
    private readonly List<TMP_FontAsset> globalFallbacks = new();

    private int pruneCounter;

    internal FontMode Mode { get; set; } = FontMode.DualReplace;
    internal int HeadingIndex { get; set; }
    internal int BodyIndex { get; set; }
    internal float HeadingScale { get; set; } = 1f;
    internal float BodyScale { get; set; } = 1f;
    internal bool AutoShrinkOnOverflow { get; set; } = true;

    internal int BaseRuleCount => baseNodeRules.Count;
    internal int NodeOverrideCount => nodeOverrides.Count;
    internal bool HasTrackedText => trackedText.Count > 0 || addedFallbacks.Count > 0 || globalFallbacks.Count > 0;

    internal IReadOnlyDictionary<string, BaseNodeRule> BaseNodeRules => baseNodeRules;
    internal Dictionary<string, NodeOverride> NodeOverrides => nodeOverrides;

    private static string UserConfigPath => Path.Combine(ChinesePlugin.DataDirectory, "typography-user.json");
    private static string BaseTypographyPath => Path.Combine(ChinesePlugin.DataDirectory, "typography.zh-CN.json");

    internal string ActiveHeadingFontId
    {
        get
        {
            var presets = FontCatalog.Presets;
            return presets.Length > 0 && HeadingIndex >= 0 && HeadingIndex < presets.Length
                ? presets[HeadingIndex].Id
                : FontCatalog.DefaultHeadingFontId;
        }
    }

    internal string ActiveBodyFontId
    {
        get
        {
            var presets = FontCatalog.Presets;
            return presets.Length > 0 && BodyIndex >= 0 && BodyIndex < presets.Length
                ? presets[BodyIndex].Id
                : FontCatalog.DefaultBodyFontId;
        }
    }

    internal void ResetDefaults(
        string? headingFontId = null,
        string? bodyFontId = null,
        bool autoShrink = true,
        bool save = false)
    {
        Mode = FontMode.DualReplace;
        HeadingIndex = FontCatalog.FindPresetIndex(headingFontId ?? FontCatalog.DefaultHeadingFontId);
        BodyIndex = FontCatalog.FindPresetIndex(bodyFontId ?? FontCatalog.DefaultBodyFontId);
        HeadingScale = 1f;
        BodyScale = 1f;
        AutoShrinkOnOverflow = autoShrink;
        nodeOverrides.Clear();
        if (save)
            SaveUserConfig();
    }

    internal void LoadBaseTypographyRules(bool enabled = true)
    {
        baseNodeRules.Clear();
        if (!enabled)
            return;

        try
        {
            if (!File.Exists(BaseTypographyPath))
                return;
            using var doc = JsonDocument.Parse(File.ReadAllText(BaseTypographyPath));
            if (!doc.RootElement.TryGetProperty("objects", out var objects) || objects.ValueKind != JsonValueKind.Object)
                return;

            foreach (var prop in objects.EnumerateObject())
            {
                if (!prop.Value.TryGetProperty("zh-CN", out var zh) || zh.ValueKind != JsonValueKind.Object)
                    continue;
                var size = zh.TryGetProperty("size", out var sProp) && sProp.TryGetSingle(out var s) ? s : 24f;
                var auto = zh.TryGetProperty("auto", out var aProp) && aProp.ValueKind == JsonValueKind.True;
                var min = zh.TryGetProperty("min", out var mnProp) && mnProp.TryGetSingle(out var mn) ? mn : 12f;
                var max = zh.TryGetProperty("max", out var mxProp) && mxProp.TryGetSingle(out var mx) ? mx : 72f;
                var preset = zh.TryGetProperty("chinese_fallback_preset", out var pProp) ? pProp.GetString() : null;
                baseNodeRules[prop.Name] = new BaseNodeRule(preset, size, auto, min, max);
            }
            ChinesePlugin.Logger.LogInfo($"Loaded {baseNodeRules.Count} base node typography rules from typography.zh-CN.json");
        }
        catch (Exception ex)
        {
            ChinesePlugin.Logger.LogWarning($"Could not read typography.zh-CN.json: {ex.Message}");
        }
    }

    internal bool LoadUserConfig()
    {
        try
        {
            if (!File.Exists(UserConfigPath))
                return false;
            var cfg = JsonSerializer.Deserialize<UserConfig>(File.ReadAllText(UserConfigPath));
            if (cfg == null)
                return false;
            if (Enum.TryParse<FontMode>(cfg.Mode, ignoreCase: true, out var parsedMode))
                Mode = parsedMode;
            if (!string.IsNullOrWhiteSpace(cfg.HeadingFontId))
                HeadingIndex = FontCatalog.FindPresetIndex(cfg.HeadingFontId, HeadingIndex);
            if (!string.IsNullOrWhiteSpace(cfg.BodyFontId))
                BodyIndex = FontCatalog.FindPresetIndex(cfg.BodyFontId, BodyIndex);
            if (cfg.HeadingScale >= 0.5f && cfg.HeadingScale <= 1.6f)
                HeadingScale = cfg.HeadingScale;
            if (cfg.BodyScale >= 0.5f && cfg.BodyScale <= 1.6f)
                BodyScale = cfg.BodyScale;
            if (cfg.AutoShrinkOnOverflow.HasValue)
                AutoShrinkOnOverflow = cfg.AutoShrinkOnOverflow.Value;
            if (cfg.NodeOverrides != null)
            {
                nodeOverrides.Clear();
                foreach (var kv in cfg.NodeOverrides)
                    nodeOverrides[kv.Key] = kv.Value;
            }
            ChinesePlugin.Logger.LogInfo(
                $"Loaded user typography config: mode={Mode}, heading={FontCatalog.GetPresetTitle(HeadingIndex)}, body={FontCatalog.GetPresetTitle(BodyIndex)}, nodeOverrides={nodeOverrides.Count}");
            return true;
        }
        catch (Exception ex)
        {
            ChinesePlugin.Logger.LogWarning($"Could not read typography-user.json: {ex.Message}");
            return false;
        }
    }

    internal bool SaveUserConfig(out string? error)
    {
        try
        {
            var cfg = new UserConfig(
                Mode.ToString(),
                ActiveHeadingFontId,
                ActiveBodyFontId,
                HeadingScale,
                BodyScale,
                AutoShrinkOnOverflow,
                nodeOverrides.Count > 0 ? new Dictionary<string, NodeOverride>(nodeOverrides) : null);
            File.WriteAllText(UserConfigPath, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
            ChinesePlugin.Logger.LogInfo("Saved user typography config.");
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    internal void SaveUserConfig() => SaveUserConfig(out _);

    internal static void DeleteUserConfig()
    {
        try
        {
            if (File.Exists(UserConfigPath))
                File.Delete(UserConfigPath);
        }
        catch
        {
        }
    }

    internal BaseNodeRule? GetBaseRule(string nodeKey)
        => baseNodeRules.TryGetValue(nodeKey, out var rule) ? rule : null;

    internal NodeOverride? GetNodeOverride(string nodeKey)
        => nodeOverrides.TryGetValue(nodeKey, out var ov) ? ov : null;

    internal NodeOverride GetOrCreateOverride(string key, VisibleNodeInfo? activeNode, BaseNodeRule? baseRule)
    {
        if (nodeOverrides.TryGetValue(key, out var existing))
            return existing;
        return new NodeOverride(
            null,
            null,
            baseRule?.Size ?? activeNode?.OriginalSize,
            baseRule?.Min ?? activeNode?.OriginalMin,
            baseRule?.Max ?? activeNode?.OriginalMax);
    }

    internal string ResolveNodeKey(Transform transform)
    {
        var parts = new List<string>();
        var current = transform;
        while (current != null)
        {
            parts.Add(StripClone(current.name));
            current = current.parent;
        }
        parts.Reverse();

        for (var i = 0; i < parts.Count; i++)
        {
            var candidate = string.Join("/", parts.Skip(i));
            if (nodeOverrides.ContainsKey(candidate) || baseNodeRules.ContainsKey(candidate))
                return candidate;
        }

        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].StartsWith("UI", StringComparison.OrdinalIgnoreCase))
                return string.Join("/", parts.Skip(i));
        }

        return string.Join("/", parts.Skip(Math.Max(0, parts.Count - 4)));
    }

    internal void ApplyToAllActive(List<VisibleNodeInfo>? visibleNodes)
    {
        var presets = FontCatalog.Presets;
        if (presets.Length == 0)
            return;

        var headingFont = FontCatalog.GetFont(ActiveHeadingFontId);
        var bodyFont = FontCatalog.GetFont(ActiveBodyFontId);
        if (Mode == FontMode.Fallback)
            EnsureGlobalFallbacks(bodyFont, headingFont);

        visibleNodes?.Clear();

        foreach (var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_Text>()))
        {
            var text = obj.TryCast<TMP_Text>();
            if (text == null || text.font == null || !text.gameObject.scene.IsValid())
                continue;

            var nodeInfo = ApplyToSingleText(text, headingFont, bodyFont, forceSizeCheck: false, collectVisible: visibleNodes != null);
            if (visibleNodes != null && nodeInfo != null)
                visibleNodes.Add(nodeInfo);
        }

        if (visibleNodes != null)
        {
            visibleNodes.Sort((a, b) =>
            {
                var cmp = b.Overflow.CompareTo(a.Overflow);
                return cmp != 0 ? cmp : string.Compare(a.NodeKey, b.NodeKey, StringComparison.Ordinal);
            });
        }

        PruneDeadEntries();
    }

    internal void ApplySingleEvent(TMP_Text text, bool forceSizeCheck)
    {
        if (text == null || text.font == null || !text.gameObject.scene.IsValid())
            return;

        var presets = FontCatalog.Presets;
        if (presets.Length == 0)
            return;

        var headingFont = FontCatalog.GetFont(ActiveHeadingFontId);
        var bodyFont = FontCatalog.GetFont(ActiveBodyFontId);
        if (Mode == FontMode.Fallback)
            EnsureGlobalFallbacks(bodyFont, headingFont);

        ApplyToSingleText(text, headingFont, bodyFont, forceSizeCheck, collectVisible: false);

        if (++pruneCounter >= SimplePruneThreshold)
        {
            pruneCounter = 0;
            PruneDeadEntries();
        }
    }

    internal VisibleNodeInfo? ApplyToSingleText(
        TMP_Text text,
        TMP_FontAsset? headingFont,
        TMP_FontAsset? bodyFont,
        bool forceSizeCheck,
        bool collectVisible)
    {
        var id = text.GetInstanceID();
        var currentFont = text.font;
        if (currentFont == null)
            return null;

        var currentIsOurs = FontCatalog.IsManagedFont(currentFont);
        var nodeKey = ResolveNodeKey(text.transform);
        var isNew = false;

        if (!trackedText.TryGetValue(id, out var state) || state.Text == null)
        {
            isNew = true;
            var isHeading = !currentIsOurs && FontCatalog.IsHeadingFont(currentFont);
            state = new TextState(
                text,
                nodeKey,
                currentFont,
                text.fontSharedMaterial,
                text.enableAutoSizing,
                text.fontSize,
                text.fontSizeMin,
                text.fontSizeMax,
                isHeading,
                null,
                text.text ?? "");
            trackedText[id] = state;
        }
        else if (!currentIsOurs && currentFont != state.Font)
        {
            state = state with
            {
                NodeKey = nodeKey,
                Font = currentFont,
                Material = text.fontSharedMaterial,
                IsHeading = FontCatalog.IsHeadingFont(currentFont),
                Replacement = null,
            };
            trackedText[id] = state;
        }
        else if (!string.Equals(state.NodeKey, nodeKey, StringComparison.Ordinal))
        {
            state = state with { NodeKey = nodeKey };
            trackedText[id] = state;
        }

        baseNodeRules.TryGetValue(nodeKey, out var baseRule);
        nodeOverrides.TryGetValue(nodeKey, out var ov);

        var globalScale = (Mode != FontMode.SingleReplace && state.IsHeading) ? HeadingScale : BodyScale;
        var baseSize = ov?.Size ?? baseRule?.Size ?? state.Size;
        var baseAuto = ov?.AutoSize ?? baseRule?.Auto ?? state.AutoSizing;
        var baseMin = ov?.Min ?? baseRule?.Min ?? state.Min;
        var baseMax = ov?.Max ?? baseRule?.Max ?? state.Max;

        var targetSize = ov?.Size != null ? baseSize : baseSize * globalScale;
        var targetMin = ov?.Min != null ? baseMin : baseMin * globalScale;
        var targetMax = ov?.Max != null ? baseMax : baseMax * globalScale;

        TMP_FontAsset? targetFont;
        if (!string.IsNullOrEmpty(ov?.FontId))
        {
            targetFont = FontCatalog.GetFont(ov.FontId);
        }
        else
        {
            targetFont = Mode switch
            {
                FontMode.DualReplace => state.IsHeading ? (headingFont ?? bodyFont) : bodyFont,
                FontMode.SingleReplace => bodyFont,
                FontMode.Fallback => null,
                _ => bodyFont,
            };
        }

        var currentTextStr = text.text ?? "";
        var textChanged = !string.Equals(state.LastText, currentTextStr, StringComparison.Ordinal);
        if (ov == null && baseRule == null && (IsSpriteOnlyText(currentTextStr) || IsInteractKeySlot(text)))
        {
            if (state.Replacement != null)
            {
                RestoreSingleState(state);
                state = state with { Replacement = null, LastText = currentTextStr };
                trackedText[id] = state;
            }
            else if (textChanged)
            {
                state = state with { LastText = currentTextStr };
                trackedText[id] = state;
            }
            return BuildVisibleNodeInfo(text, nodeKey, currentTextStr, state, collectVisible);
        }

        var dirty = false;

        if (targetFont != null)
        {
            if (text.font != targetFont)
            {
                text.font = targetFont;
                state = state with { Replacement = targetFont };
                trackedText[id] = state;
                dirty = true;
            }
        }
        else if (!currentIsOurs)
        {
            AddFallback(currentFont, state.IsHeading ? (headingFont ?? bodyFont) : bodyFont);
        }

        if (isNew || textChanged || dirty || forceSizeCheck)
        {
            if (ApplySizingIfNeeded(text, baseAuto, targetSize, targetMin, targetMax))
                dirty = true;
        }

        if (dirty || textChanged || forceSizeCheck)
        {
            text.havePropertiesChanged = true;
            if (text.gameObject.activeInHierarchy)
                text.ForceMeshUpdate(false, true);
            state = state with { LastText = currentTextStr };
            trackedText[id] = state;
        }

        if (AutoShrinkOnOverflow && ov?.AutoSize != false && text.gameObject.activeInHierarchy)
        {
            if (text.isTextOverflowing || text.isTextTruncated)
            {
                var minFloor = targetSize < 5f ? 0.5f : 10f;
                var shrinkMin = Math.Max(minFloor, Math.Min(targetMin, targetSize * 0.55f));
                var shrinkMax = Math.Max(targetSize, targetMax);
                if (!text.enableAutoSizing || text.fontSizeMin > shrinkMin + 0.05f || text.fontSizeMax < shrinkMax - 0.05f)
                {
                    text.enableAutoSizing = true;
                    text.fontSizeMin = shrinkMin;
                    text.fontSizeMax = shrinkMax;
                    text.fontSize = targetSize;
                    text.havePropertiesChanged = true;
                    text.ForceMeshUpdate(false, true);
                }
            }
        }

        return BuildVisibleNodeInfo(text, nodeKey, currentTextStr, state, collectVisible);
    }

    internal void StyleLanguageLabel(TMP_Text label)
    {
        var font = FontCatalog.GetFont(ActiveBodyFontId) ?? FontCatalog.GetFont(FontCatalog.DefaultBodyFontId);
        if (font != null)
            label.font = font;
    }

    internal void TrackForSmokeTest(TMP_Text text, TextState state)
        => trackedText[text.GetInstanceID()] = state;

    internal void Restore()
    {
        var globalList = TMP_Settings.fallbackFontAssets;
        if (globalList != null)
        {
            foreach (var fb in globalFallbacks)
                globalList.Remove(fb);
        }
        globalFallbacks.Clear();

        foreach (var (font, fallback) in addedFallbacks.Values)
        {
            if (font == null)
                continue;
            font.fallbackFontAssetTable?.Remove(fallback);
            font.ClearFallbackCharacterTable();
        }
        addedFallbacks.Clear();

        foreach (var original in trackedText.Values)
            RestoreSingleState(original);
        trackedText.Clear();
    }

    private static void RestoreSingleState(TextState original)
    {
        var text = original.Text;
        if (text == null)
            return;
        if (original.Replacement != null && text.font == original.Replacement)
        {
            text.font = original.Font;
            text.fontSharedMaterial = original.Material;
        }
        text.enableAutoSizing = original.AutoSizing;
        text.fontSizeMin = original.Min;
        text.fontSizeMax = original.Max;
        text.fontSize = original.Size;
        text.havePropertiesChanged = true;
        if (text.gameObject.activeInHierarchy)
            text.ForceMeshUpdate(false, true);
    }

    private static VisibleNodeInfo? BuildVisibleNodeInfo(
        TMP_Text text,
        string nodeKey,
        string currentTextStr,
        TextState state,
        bool collectVisible)
    {
        if (!collectVisible || !text.gameObject.activeInHierarchy || string.IsNullOrWhiteSpace(currentTextStr))
            return null;

        var overflow = text.isTextOverflowing || text.isTextTruncated;
        var preview = currentTextStr.Replace("\n", " ").Replace("\r", "");
        if (preview.Length > 26)
            preview = preview[..26] + "...";
        return new VisibleNodeInfo(
            nodeKey,
            preview,
            overflow,
            text.fontSize,
            state.Size,
            state.Min,
            state.Max);
    }

    internal static bool IsSpriteOnlyText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.Contains("<sprite", StringComparison.OrdinalIgnoreCase))
            return false;

        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch == '<')
            {
                var gt = value.IndexOf('>', i + 1);
                if (gt > i)
                {
                    i = gt;
                    continue;
                }
            }
            if (!char.IsWhiteSpace(ch))
                return false;
        }
        return true;
    }

    private static bool IsInteractKeySlot(TMP_Text text)
    {
        if (!text.name.Contains("Key", StringComparison.OrdinalIgnoreCase))
            return false;
        var slot = text.GetComponentInParent<UIInteractGuideSlot>(true);
        return slot != null && slot.txtKey != null && slot.txtKey.GetInstanceID() == text.GetInstanceID();
    }

    internal void PruneDeadEntries()
    {
        if (trackedText.Count == 0)
            return;

        List<int>? dead = null;
        foreach (var kv in trackedText)
        {
            if (kv.Value.Text == null)
                (dead ??= new List<int>()).Add(kv.Key);
        }
        if (dead == null)
            return;
        foreach (var key in dead)
            trackedText.Remove(key);
    }

    private static string StripClone(string name)
        => name.Replace("(Clone)", "", StringComparison.Ordinal).Trim();

    private static bool ApplySizingIfNeeded(TMP_Text text, bool auto, float size, float min, float max)
    {
        var changed = false;
        if (text.enableAutoSizing != auto)
        {
            text.enableAutoSizing = auto;
            changed = true;
        }
        if (Math.Abs(text.fontSizeMin - min) > 0.01f)
        {
            text.fontSizeMin = min;
            changed = true;
        }
        if (Math.Abs(text.fontSizeMax - max) > 0.01f)
        {
            text.fontSizeMax = max;
            changed = true;
        }
        if (!auto && Math.Abs(text.fontSize - size) > 0.01f)
        {
            text.fontSize = size;
            changed = true;
        }
        return changed;
    }

    private void EnsureGlobalFallbacks(TMP_FontAsset? bodyFont, TMP_FontAsset? headingFont)
    {
        var globalList = TMP_Settings.fallbackFontAssets;
        if (globalList == null)
        {
            globalList = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
            TMP_Settings.fallbackFontAssets = globalList;
        }
        foreach (var fb in new[] { bodyFont, headingFont })
        {
            if (fb == null)
                continue;
            var exists = false;
            foreach (var item in globalList)
            {
                if (item == fb)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                globalList.Insert(0, fb);
                globalFallbacks.Add(fb);
            }
        }
    }

    private void AddFallback(TMP_FontAsset original, TMP_FontAsset? fallback)
    {
        var id = original.GetInstanceID();
        if (fallback == null || addedFallbacks.ContainsKey(id) || FontCatalog.IsManagedFont(original))
            return;
        var chain = original.fallbackFontAssetTable;
        if (chain == null)
            original.fallbackFontAssetTable = chain = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
        chain.Insert(0, fallback);
        original.ClearFallbackCharacterTable();
        addedFallbacks[id] = (original, fallback);
    }
}
