using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using AshenOZ.UI;
using OZEngine.Locale;
using OZEngine.UGUI;
using TMPro;
using UnityEngine;
using LocaleList = Il2CppSystem.Collections.Generic.List<string>;

namespace AshenOZ.Chinese;

[BepInPlugin(Id, "Ashen OZ Simplified Chinese", "0.4.0")]
public sealed class ChinesePlugin : BasePlugin
{
    internal const string Id = "local.ashenoZ.zh-cn";
    internal const string Code = "zh-cn";
    internal const string DisplayName = "简体中文";
    internal static string DataDirectory = "";
    internal static ManualLogSource Logger = null!;
    internal static readonly TypographyEngine Engine = new();

    internal static ConfigEntry<bool> SimpleModeConfig = null!;
    internal static ConfigEntry<string> SimpleHeadingFontConfig = null!;
    internal static ConfigEntry<string> SimpleBodyFontConfig = null!;
    internal static ConfigEntry<bool> SimpleAutoShrinkConfig = null!;
    internal static ConfigEntry<bool> SimpleUseNodeRulesConfig = null!;

    [ThreadStatic]
    private static bool inSimpleApply;
    private static bool? simpleDesiredChinese;

    internal static bool IsChinese(string? code) => string.Equals(code, Code, StringComparison.OrdinalIgnoreCase);
    internal static string LocalePath => Path.Combine(DataDirectory, "Locale_zh-CN.txt");

    public override void Load()
    {
        DataDirectory = Path.GetDirectoryName(typeof(ChinesePlugin).Assembly.Location)!;
        Logger = Log;
        if (!File.Exists(LocalePath))
        {
            Logger.LogError($"Missing external locale: {LocalePath}");
            return;
        }

        FontCatalog.LoadPresets(DataDirectory);

        SimpleModeConfig = Config.Bind(
            "General",
            "SimpleMode",
            false,
            "Lightweight mode: disables LiveControls (F8 console, 0.1s polling, and per-node UI inspector) to minimize CPU/memory overhead.");
        SimpleHeadingFontConfig = Config.Bind(
            "SimpleMode",
            "HeadingFontId",
            FontCatalog.DefaultHeadingFontId,
            "Heading font preset ID used in SimpleMode (if typography-user.json is not present).");
        SimpleBodyFontConfig = Config.Bind(
            "SimpleMode",
            "BodyFontId",
            FontCatalog.DefaultBodyFontId,
            "Body font preset ID used in SimpleMode (if typography-user.json is not present).");
        SimpleAutoShrinkConfig = Config.Bind(
            "SimpleMode",
            "AutoShrinkOnOverflow",
            true,
            "Auto-shrink overflowing TMP_Text in SimpleMode (if typography-user.json is not present).");
        SimpleUseNodeRulesConfig = Config.Bind(
            "SimpleMode",
            "UseNodeRules",
            true,
            "Apply typography.zh-CN.json per-node sizing rules in SimpleMode.");

        var useBaseRules = !SimpleModeConfig.Value || SimpleUseNodeRulesConfig.Value;
        Engine.LoadBaseTypographyRules(useBaseRules);
        Engine.ResetDefaults(
            SimpleHeadingFontConfig.Value,
            SimpleBodyFontConfig.Value,
            SimpleAutoShrinkConfig.Value,
            save: false);
        Engine.LoadUserConfig();

        var patches = new Harmony(Id);
        try
        {
            InstallRequired(patches, typeof(LocaleManager), "FindExternalFiles", nameof(AddLocaleFile));
            InstallRequired(patches, typeof(LocaleManager), "FindExternalFile", nameof(ResolveLocaleFile), typeof(string));
        }
        catch (Exception ex)
        {
            Logger.LogError($"Critical locale hook failed, plugin aborted: {ex.Message}");
            patches.UnpatchSelf();
            throw;
        }

        InstallOptional(patches, typeof(LocaleManager), "LanguageChange", nameof(OnLanguageChanged),
            typeof(string), typeof(Il2CppSystem.Action));
        InstallOptional(patches, typeof(UILanguageSlot), "Set", nameof(StyleChineseSlot), typeof(string), typeof(bool));
        InstallOptional(patches, typeof(UILocalizedFont), "Apply", nameof(OnLocalizedFontApplied));

        if (SimpleModeConfig.Value)
        {
            InstallOptional(patches, typeof(TextMeshProUGUI), "OnEnable", nameof(OnSimpleUGUIEnabled));
            InstallOptional(patches, typeof(TextMeshPro), "OnEnable", nameof(OnSimpleTMP3DEnabled));
            InstallOptional(patches, typeof(TMP_Text), "set_text", nameof(OnSimpleTextMutated), typeof(string));
            InstallOptional(patches, typeof(TMP_Text), "SetText", nameof(OnSimpleTextMutated), typeof(string));
            InstallOptional(patches, typeof(TMP_Text), "SetText", nameof(OnSimpleTextMutated), typeof(string), typeof(bool));
            Logger.LogInfo(
                $"Registered zh-CN in SimpleMode (v0.4.0, LiveControls disabled). Mode={Engine.Mode}, Heading={Engine.ActiveHeadingFontId}, Body={Engine.ActiveBodyFontId}, Rules={Engine.BaseRuleCount}, Overrides={Engine.NodeOverrideCount}, AutoShrink={Engine.AutoShrinkOnOverflow}");

            if (File.Exists(Path.Combine(DataDirectory, "smoke-test.flag")))
            {
                VerifyDiscovery();
                VerifySimpleEngine();
            }
            return;
        }

        var controls = AddComponent<LiveControls>();
        Logger.LogInfo("Registered zh-CN with LiveControls (v0.4.0). F8 opens typography controls.");

        if (File.Exists(Path.Combine(DataDirectory, "smoke-test.flag")))
        {
            VerifyDiscovery();
            controls.VerifyTypography();
        }
    }

    internal static void SwitchToSimpleMode(string headingFontId, string bodyFontId, bool autoShrink)
    {
        SimpleHeadingFontConfig.Value = headingFontId;
        SimpleBodyFontConfig.Value = bodyFontId;
        SimpleAutoShrinkConfig.Value = autoShrink;
        SimpleModeConfig.Value = true;
        try
        {
            SimpleModeConfig.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Could not save BepInEx config: {ex.Message}");
        }
    }

    private static void InstallRequired(Harmony harmony, Type target, string method, string hook, params Type[] signature)
    {
        var original = AccessTools.DeclaredMethod(target, method, signature)
            ?? throw new MissingMethodException(target.FullName, method);
        harmony.Patch(original, postfix: new HarmonyMethod(typeof(ChinesePlugin), hook));
    }

    private static void InstallOptional(Harmony harmony, Type target, string method, string hook, params Type[] signature)
    {
        try
        {
            var original = signature.Length > 0
                ? AccessTools.DeclaredMethod(target, method, signature)
                : AccessTools.DeclaredMethod(target, method);
            if (original == null)
            {
                Logger.LogWarning($"Optional hook skipped (method signature changed): {target.FullName}.{method}");
                return;
            }
            harmony.Patch(original, postfix: new HarmonyMethod(typeof(ChinesePlugin), hook));
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Optional hook failed for {target.FullName}.{method}: {ex.Message}");
        }
    }

    private static void AddLocaleFile(ref LocaleList __result)
    {
        if (!File.Exists(LocalePath))
            return;
        __result ??= new LocaleList();
        foreach (var file in __result)
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(file), "Locale_zh-CN", StringComparison.OrdinalIgnoreCase))
                return;
        }
        __result.Add(LocalePath);
    }

    private static void ResolveLocaleFile(string __0, ref string __result)
    {
        if (IsChinese(__0) && string.IsNullOrEmpty(__result) && File.Exists(LocalePath))
            __result = LocalePath;
    }

    private static void OnLanguageChanged(string __0)
    {
        if (!SimpleModeConfig.Value)
        {
            LiveControls.RequestImmediateRefresh();
            return;
        }

        if (inSimpleApply)
            return;
        inSimpleApply = true;
        try
        {
            if (IsChinese(__0))
            {
                simpleDesiredChinese = true;
                Engine.ApplyToAllActive(visibleNodes: null);
            }
            else
            {
                simpleDesiredChinese = false;
                if (Engine.HasTrackedText)
                    Engine.Restore();
            }

            var manager = LocaleManager.Seek;
            if (manager != null && IsChinese(manager.CurrentServiceLocale) == IsChinese(__0))
                simpleDesiredChinese = null;
        }
        finally
        {
            inSimpleApply = false;
        }
    }

    private static void OnLocalizedFontApplied(UILocalizedFont __instance)
    {
        if (!SimpleModeConfig.Value)
        {
            LiveControls.RequestImmediateRefresh();
            return;
        }
        if (__instance != null && __instance.text != null)
            ApplySimpleIfChinese(__instance.text, forceSizeCheck: false);
    }

    private static void OnSimpleUGUIEnabled(TextMeshProUGUI __instance)
        => ApplySimpleIfChinese(__instance, forceSizeCheck: false);

    private static void OnSimpleTMP3DEnabled(TextMeshPro __instance)
        => ApplySimpleIfChinese(__instance, forceSizeCheck: false);

    private static void OnSimpleTextMutated(TMP_Text __instance)
        => ApplySimpleIfChinese(__instance, forceSizeCheck: true);

    private static void ApplySimpleIfChinese(TMP_Text? text, bool forceSizeCheck)
    {
        if (inSimpleApply || text == null)
            return;

        var manager = LocaleManager.Seek;
        var currentIsChinese = manager != null && IsChinese(manager.CurrentServiceLocale);

        if (simpleDesiredChinese == false)
        {
            if (!currentIsChinese)
                simpleDesiredChinese = null;
            if (Engine.HasTrackedText)
            {
                inSimpleApply = true;
                try { Engine.Restore(); }
                finally { inSimpleApply = false; }
            }
            return;
        }

        if (!currentIsChinese && simpleDesiredChinese != true)
        {
            if (Engine.HasTrackedText)
            {
                inSimpleApply = true;
                try { Engine.Restore(); }
                finally { inSimpleApply = false; }
            }
            return;
        }

        if (currentIsChinese)
            simpleDesiredChinese = null;

        inSimpleApply = true;
        try
        {
            Engine.ApplySingleEvent(text, forceSizeCheck);
        }
        finally
        {
            inSimpleApply = false;
        }
    }

    private static void StyleChineseSlot(UILanguageSlot __instance, string __0)
    {
        if (__0 != DisplayName || __instance.label == null)
            return;
        Engine.StyleLanguageLabel(__instance.label);
    }

    private static void VerifyDiscovery()
    {
        try
        {
            var method = AccessTools.DeclaredMethod(typeof(LocaleManager), "FindExternalFiles", Type.EmptyTypes);
            var files = (LocaleList)method.Invoke(null, null)!;
            Logger.LogInfo($"Smoke test, external files: {string.Join(", ", Enumerate(files))}");
            var find = AccessTools.DeclaredMethod(typeof(LocaleManager), "FindExternalFile", new[] { typeof(string) });
            var resolved = find.Invoke(null, new object[] { Code }) as string;
            var parse = AccessTools.DeclaredMethod(typeof(LocaleManager), "ReadLocaleFile", new[] { typeof(string) });
            var data = (Il2CppSystem.Collections.Generic.Dictionary<string, string>)parse.Invoke(null, new object?[] { resolved })!;
            var create = AccessTools.DeclaredMethod(typeof(LocaleManager), "MakeLanguageInfo");
            var info = (LocaleManager.LanguageInfo)create.Invoke(null, new object[] { Code, data, true })!;
            var languageChain = AccessTools.DeclaredMethod(typeof(LocaleManager), "BuildLanguageChain", new[] { typeof(string) });
            var chain = (LocaleList)languageChain.Invoke(null, new object[] { Code })!;
            Logger.LogInfo($"Smoke test, locale {info.Code}/{info.DisplayName}, selectable={info.Selectable}, external={info.IsExternal}, chain={string.Join(", ", Enumerate(chain))}");
        }
        catch (Exception error)
        {
            Logger.LogError($"Smoke test, locale discovery failed: {error}");
        }
    }

    private static void VerifySimpleEngine()
    {
        try
        {
            var bodyFont = FontCatalog.GetFont(Engine.ActiveBodyFontId);
            if (bodyFont == null)
            {
                Logger.LogError("Smoke test, SimpleMode body font failed to load.");
                return;
            }
            var probe = new GameObject("Ashen OZ SimpleMode smoke test");
            try
            {
                var origFont = bodyFont;
                var text = probe.AddComponent<TextMeshPro>();
                text.font = origFont;
                text.text = DisplayName;
                text.fontSize = 26f;
                text.fontSizeMin = 18f;
                text.fontSizeMax = 32f;

                var hFont = FontCatalog.GetFont(Engine.ActiveHeadingFontId) ?? bodyFont;
                Engine.TrackForSmokeTest(text, new TextState(text, "Probe/Text", origFont, text.fontSharedMaterial, false, 26f, 18f, 32f, true, hFont, text.text));
                text.font = hFont;
                text.fontSize = 32.5f;
                var enlarged = text.fontSize;
                Engine.Restore();
                Logger.LogInfo($"Smoke test, SimpleMode restore 26 -> {enlarged} -> {text.fontSize}, loaded rules={Engine.BaseRuleCount}.");
            }
            finally
            {
                UnityEngine.Object.Destroy(probe);
            }
        }
        catch (Exception error)
        {
            Logger.LogError($"Smoke test, SimpleMode check failed: {error}");
        }
    }

    private static IEnumerable<string> Enumerate(LocaleList items)
    {
        foreach (var item in items)
            yield return item;
    }
}
