using OZEngine.Locale;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AshenOZ.Chinese;

public sealed class LiveControls : MonoBehaviour
{
    private const float ScanIntervalSeconds = 0.1f;
    private const int NodesPerPage = 7;

    private static LiveControls? instance;
    private static TypographyEngine Engine => ChinesePlugin.Engine;

    private readonly List<VisibleNodeInfo> visibleNodes = new();

    private float nextScan;
    private bool panelOpen;
    private int activeTab; // 0 = Global, 1 = Nodes
    private bool onlyOverflowNodes;
    private int nodePage;
    private string? selectedNodeKey;
    private bool wasChinese;
    private bool verifyMenu;
    private string statusHint = "";
    private float statusClearAt;

    public LiveControls(IntPtr ptr) : base(ptr) { }

    public void Awake()
    {
        instance = this;
        verifyMenu = File.Exists(Path.Combine(ChinesePlugin.DataDirectory, "smoke-test.flag"));
    }

    internal static void RequestImmediateRefresh()
    {
        if (instance != null)
            instance.nextScan = 0f;
    }

    public void Update()
    {
        if (verifyMenu)
        {
            var manager = LocaleManager.Seek;
            if (manager != null && manager.Dictionary != null && manager.Dictionary.Count > 0)
            {
                verifyMenu = false;
                ValidateNativeMenu(manager);
            }
        }

        var keyboard = Keyboard.current;
        var forceReapply = false;
        if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
            panelOpen = !panelOpen;

        var presets = FontCatalog.Presets;
        if (panelOpen && keyboard != null && presets.Length > 0)
        {
            var shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            if (keyboard.f5Key.wasPressedThisFrame)
            {
                Engine.Mode = (FontMode)(((int)Engine.Mode + 1) % 3);
                forceReapply = true;
            }
            if (keyboard.f6Key.wasPressedThisFrame)
            {
                if (shift && Engine.Mode != FontMode.SingleReplace)
                    Engine.HeadingIndex = (Engine.HeadingIndex + 1) % presets.Length;
                else
                    Engine.BodyIndex = (Engine.BodyIndex + 1) % presets.Length;
                forceReapply = true;
            }
            if (keyboard.f7Key.wasPressedThisFrame)
            {
                if (shift)
                    Engine.HeadingScale = StepScale(Engine.HeadingScale, -0.05f);
                else
                    Engine.BodyScale = StepScale(Engine.BodyScale, -0.05f);
                forceReapply = true;
            }
            if (keyboard.f9Key.wasPressedThisFrame)
            {
                if (shift)
                    Engine.HeadingScale = StepScale(Engine.HeadingScale, 0.05f);
                else
                    Engine.BodyScale = StepScale(Engine.BodyScale, 0.05f);
                forceReapply = true;
            }
            if (keyboard.f12Key.wasPressedThisFrame)
            {
                Engine.ResetDefaults(save: false);
                SetStatus("Reset to defaults");
                forceReapply = true;
            }
            if (keyboard.f10Key.wasPressedThisFrame)
                ChangeLanguage("en");
            if (keyboard.f11Key.wasPressedThisFrame)
                ChangeLanguage(ChinesePlugin.Code);
        }

        var chinese = ChinesePlugin.IsChinese(GetLanguage());
        if (forceReapply || wasChinese != chinese)
        {
            Engine.Restore();
            visibleNodes.Clear();
            nextScan = 0f;
        }
        wasChinese = chinese;
        if (!chinese || Time.unscaledTime < nextScan)
            return;
        nextScan = Time.unscaledTime + ScanIntervalSeconds;
        Engine.ApplyToAllActive(visibleNodes);
    }

    public void OnGUI()
    {
        if (!panelOpen)
            return;

        const float width = 580f;
        const float height = 470f;
        GUI.Box(new Rect(16f, 16f, width, height), "Ashen OZ  |  Typography Console (zh-CN v0.4)");

        var lang = GetLanguage() ?? "-";
        var y = 44f;
        GUI.Label(new Rect(28f, y, 165f, 24f), $"Language: {lang}");
        if (GUI.Button(new Rect(192f, y, 108f, 24f), "English (F10)"))
            ChangeLanguage("en");
        if (GUI.Button(new Rect(306f, y, 118f, 24f), "简体中文 (F11)"))
            ChangeLanguage(ChinesePlugin.Code);

        var overflowCount = visibleNodes.Count(n => n.Overflow);
        var tab0Label = activeTab == 0 ? "[*Global]" : "Global";
        var tab1Label = overflowCount > 0
            ? (activeTab == 1 ? $"[*Nodes ({overflowCount}!)]" : $"Nodes ({overflowCount}!)")
            : (activeTab == 1 ? "[*Nodes]" : "Nodes");
        if (GUI.Button(new Rect(432f, y, 68f, 24f), tab0Label))
            activeTab = 0;
        if (GUI.Button(new Rect(504f, y, 80f, 24f), tab1Label))
            activeTab = 1;

        y += 30f;
        if (activeTab == 0)
            DrawGlobalTab(y);
        else
            DrawNodesTab(y);

        var footerY = 456f;
        var hint = !string.IsNullOrEmpty(statusHint) && Time.unscaledTime < statusClearAt
            ? statusHint
            : "F5 Mode | F6 Body (+Shift=Heading) | F7/F9 Size | F8 Close";
        GUI.Label(new Rect(28f, footerY, 350f, 22f), hint);
        if (GUI.Button(new Rect(382f, footerY, 114f, 22f), "SimpleMode Next"))
            EnableSimpleModeNextLaunch();
        if (GUI.Button(new Rect(502f, footerY, 82f, 22f), "Close (F8)"))
            panelOpen = false;
    }

    private void EnableSimpleModeNextLaunch()
    {
        SaveWithStatus();
        ChinesePlugin.SwitchToSimpleMode(
            Engine.ActiveHeadingFontId,
            Engine.ActiveBodyFontId,
            Engine.AutoShrinkOnOverflow);
        SetStatus("SimpleMode=true saved (takes effect next launch)");
    }

    private void SaveWithStatus()
    {
        if (Engine.SaveUserConfig(out var error))
            SetStatus($"Saved ({Engine.NodeOverrideCount} node overrides)");
        else
            SetStatus("Save failed: " + error);
    }

    private void DrawGlobalTab(float y)
    {
        var presets = FontCatalog.Presets;
        GUI.Label(new Rect(28f, y, 90f, 24f), "Mode (F5):");
        if (GUI.Button(new Rect(118f, y, 224f, 24f), ModeLabel(Engine.Mode)))
        {
            Engine.Mode = (FontMode)(((int)Engine.Mode + 1) % 3);
            RefreshNow();
        }
        if (GUI.Button(new Rect(348f, y, 134f, 24f), Engine.AutoShrinkOnOverflow ? "AutoShrink: ON" : "AutoShrink: OFF"))
        {
            Engine.AutoShrinkOnOverflow = !Engine.AutoShrinkOnOverflow;
            RefreshNow();
        }
        if (GUI.Button(new Rect(488f, y, 44f, 24f), "Save"))
            SaveWithStatus();
        if (GUI.Button(new Rect(536f, y, 48f, 24f), "Reset"))
        {
            Engine.ResetDefaults(save: false);
            TypographyEngine.DeleteUserConfig();
            SetStatus("Reset to defaults");
            RefreshNow();
        }

        y += 32f;
        var headingTitle = FontCatalog.GetPresetTitle(Engine.HeadingIndex);
        var bodyTitle = FontCatalog.GetPresetTitle(Engine.BodyIndex);

        if (Engine.Mode != FontMode.SingleReplace)
        {
            GUI.Label(new Rect(28f, y, 88f, 24f), "Heading:");
            if (GUI.Button(new Rect(118f, y, 28f, 24f), "<"))
            {
                Engine.HeadingIndex = (Engine.HeadingIndex - 1 + presets.Length) % presets.Length;
                RefreshNow();
            }
            GUI.Label(new Rect(152f, y, 240f, 24f), headingTitle);
            if (GUI.Button(new Rect(396f, y, 28f, 24f), ">"))
            {
                Engine.HeadingIndex = (Engine.HeadingIndex + 1) % presets.Length;
                RefreshNow();
            }
            if (GUI.Button(new Rect(432f, y, 28f, 24f), "-"))
            {
                Engine.HeadingScale = StepScale(Engine.HeadingScale, -0.05f);
                RefreshNow();
            }
            GUI.Label(new Rect(464f, y, 56f, 24f), $"{Engine.HeadingScale:P0}");
            if (GUI.Button(new Rect(522f, y, 28f, 24f), "+"))
            {
                Engine.HeadingScale = StepScale(Engine.HeadingScale, 0.05f);
                RefreshNow();
            }
            y += 28f;
        }

        var bodyLabel = Engine.Mode == FontMode.SingleReplace ? "All Text:" : "Body:";
        GUI.Label(new Rect(28f, y, 88f, 24f), bodyLabel);
        if (GUI.Button(new Rect(118f, y, 28f, 24f), "<"))
        {
            Engine.BodyIndex = (Engine.BodyIndex - 1 + presets.Length) % presets.Length;
            RefreshNow();
        }
        GUI.Label(new Rect(152f, y, 240f, 24f), bodyTitle);
        if (GUI.Button(new Rect(396f, y, 28f, 24f), ">"))
        {
            Engine.BodyIndex = (Engine.BodyIndex + 1) % presets.Length;
            RefreshNow();
        }
        if (GUI.Button(new Rect(432f, y, 28f, 24f), "-"))
        {
            Engine.BodyScale = StepScale(Engine.BodyScale, -0.05f);
            RefreshNow();
        }
        GUI.Label(new Rect(464f, y, 56f, 24f), $"{Engine.BodyScale:P0}");
        if (GUI.Button(new Rect(522f, y, 28f, 24f), "+"))
        {
            Engine.BodyScale = StepScale(Engine.BodyScale, 0.05f);
            RefreshNow();
        }

        y += 32f;
        GUI.Label(new Rect(28f, y, 550f, 22f), $"Presets (click to assign)  |  Rule-matched nodes loaded: {Engine.BaseRuleCount}");
        y += 22f;
        for (var i = 0; i < presets.Length; i++)
        {
            var p = presets[i];
            GUI.Label(new Rect(32f, y, 330f, 22f), $"{i + 1}. {p.Title}");
            if (Engine.Mode != FontMode.SingleReplace)
            {
                var hMark = i == Engine.HeadingIndex ? "[*Heading]" : "[Heading]";
                if (GUI.Button(new Rect(374f, y, 98f, 21f), hMark))
                {
                    Engine.HeadingIndex = i;
                    RefreshNow();
                }
            }
            var bMark = i == Engine.BodyIndex
                ? (Engine.Mode == FontMode.SingleReplace ? "[*Active]" : "[*Body]")
                : (Engine.Mode == FontMode.SingleReplace ? "[Select]" : "[Body]");
            if (GUI.Button(new Rect(478f, y, 102f, 21f), bMark))
            {
                Engine.BodyIndex = i;
                RefreshNow();
            }
            y += 24f;
        }
    }

    private void DrawNodesTab(float y)
    {
        var presets = FontCatalog.Presets;
        var list = onlyOverflowNodes
            ? visibleNodes.Where(n => n.Overflow).ToList()
            : visibleNodes;

        var totalPages = Math.Max(1, (list.Count + NodesPerPage - 1) / NodesPerPage);
        nodePage = Math.Clamp(nodePage, 0, totalPages - 1);

        GUI.Label(new Rect(28f, y, 210f, 24f), $"Active Nodes: {list.Count}  (Overrides: {Engine.NodeOverrideCount})");
        if (GUI.Button(new Rect(240f, y, 118f, 24f), onlyOverflowNodes ? "Filter: Overflow!" : "Filter: All"))
        {
            onlyOverflowNodes = !onlyOverflowNodes;
            nodePage = 0;
        }
        if (GUI.Button(new Rect(364f, y, 28f, 24f), "<"))
            nodePage = (nodePage - 1 + totalPages) % totalPages;
        GUI.Label(new Rect(396f, y, 48f, 24f), $"{nodePage + 1}/{totalPages}");
        if (GUI.Button(new Rect(446f, y, 28f, 24f), ">"))
            nodePage = (nodePage + 1) % totalPages;
        if (GUI.Button(new Rect(482f, y, 50f, 24f), "Save"))
            SaveWithStatus();
        if (GUI.Button(new Rect(536f, y, 48f, 24f), "Scan"))
            RefreshNow();

        y += 28f;
        var start = nodePage * NodesPerPage;
        for (var i = 0; i < NodesPerPage; i++)
        {
            var idx = start + i;
            if (idx < list.Count)
            {
                var node = list[idx];
                var prefix = node.Overflow ? "[!] " : (Engine.GetNodeOverride(node.NodeKey) != null ? "[*] " : "");
                var shortPath = node.NodeKey.Length > 40 ? "..." + node.NodeKey[^37..] : node.NodeKey;
                var selMark = string.Equals(selectedNodeKey, node.NodeKey, StringComparison.Ordinal) ? "> " : "";
                var info = $"{selMark}{prefix}{shortPath} | {node.CurrentSize:0.#}pt";
                if (GUI.Button(new Rect(28f, y, 556f, 22f), info))
                    selectedNodeKey = node.NodeKey;
            }
            y += 24f;
        }

        y += 6f;
        if (string.IsNullOrEmpty(selectedNodeKey))
        {
            GUI.Label(new Rect(28f, y, 556f, 24f), "Click a node above to customize its font, AutoSize, and min/max/size.");
            return;
        }

        var key = selectedNodeKey;
        var activeNode = visibleNodes.FirstOrDefault(n => string.Equals(n.NodeKey, key, StringComparison.Ordinal));
        var baseRule = Engine.GetBaseRule(key);
        var ov = Engine.GetNodeOverride(key);

        var preview = activeNode?.Preview ?? "-";
        GUI.Label(new Rect(28f, y, 556f, 20f), $"Key: {key}");
        y += 20f;
        GUI.Label(new Rect(28f, y, 556f, 20f), $"Text: {preview}  |  BaseRule: {(baseRule != null ? $"size={baseRule.Size:0.#}, auto={baseRule.Auto}, min={baseRule.Min:0.#}" : "None")}");
        y += 24f;

        var ovFontTitle = string.IsNullOrEmpty(ov?.FontId)
            ? "Inherit (Global)"
            : FontCatalog.GetPresetTitle(FontCatalog.FindPresetIndex(ov.FontId));
        GUI.Label(new Rect(28f, y, 60f, 22f), "Font:");
        if (GUI.Button(new Rect(88f, y, 240f, 22f), ovFontTitle))
        {
            var cur = Engine.GetOrCreateOverride(key, activeNode, baseRule);
            if (string.IsNullOrEmpty(cur.FontId))
                cur = cur with { FontId = presets.Length > 0 ? presets[0].Id : null };
            else
            {
                var nextIdx = FontCatalog.FindPresetIndex(cur.FontId) + 1;
                cur = cur with { FontId = nextIdx < presets.Length ? presets[nextIdx].Id : null };
            }
            Engine.NodeOverrides[key] = cur;
            RefreshNow();
        }

        var autoState = ov?.AutoSize;
        var autoLabel = autoState.HasValue ? (autoState.Value ? "Auto: ON" : "Auto: OFF") : "Auto: Rule";
        if (GUI.Button(new Rect(336f, y, 110f, 22f), autoLabel))
        {
            var cur = Engine.GetOrCreateOverride(key, activeNode, baseRule);
            bool? nextAuto = cur.AutoSize switch
            {
                null => true,
                true => false,
                false => null,
            };
            Engine.NodeOverrides[key] = cur with { AutoSize = nextAuto };
            RefreshNow();
        }
        if (GUI.Button(new Rect(454f, y, 130f, 22f), "Clear Node"))
        {
            Engine.NodeOverrides.Remove(key);
            RefreshNow();
        }

        y += 28f;
        var effSize = ov?.Size ?? baseRule?.Size ?? activeNode?.OriginalSize ?? 24f;
        var effMin = ov?.Min ?? baseRule?.Min ?? activeNode?.OriginalMin ?? 12f;
        var effMax = ov?.Max ?? baseRule?.Max ?? activeNode?.OriginalMax ?? 72f;
        var step = effSize < 5f ? 0.25f : 1f;

        DrawNumericControl(28f, y, "Size", effSize, step, v =>
        {
            var cur = Engine.GetOrCreateOverride(key, activeNode, baseRule);
            Engine.NodeOverrides[key] = cur with { Size = Math.Max(0.5f, v) };
            RefreshNow();
        });
        DrawNumericControl(216f, y, "Min", effMin, step, v =>
        {
            var cur = Engine.GetOrCreateOverride(key, activeNode, baseRule);
            Engine.NodeOverrides[key] = cur with { Min = Math.Max(0.5f, v) };
            RefreshNow();
        });
        DrawNumericControl(404f, y, "Max", effMax, step, v =>
        {
            var cur = Engine.GetOrCreateOverride(key, activeNode, baseRule);
            Engine.NodeOverrides[key] = cur with { Max = Math.Max(0.5f, v) };
            RefreshNow();
        });
    }

    private static void DrawNumericControl(float x, float y, string label, float value, float step, Action<float> onChange)
    {
        GUI.Label(new Rect(x, y, 42f, 22f), label + ":");
        if (GUI.Button(new Rect(x + 42f, y, 26f, 22f), "-"))
            onChange((float)Math.Round(value - step, 2));
        GUI.Label(new Rect(x + 72f, y, 48f, 22f), $"{value:0.##}");
        if (GUI.Button(new Rect(x + 122f, y, 26f, 22f), "+"))
            onChange((float)Math.Round(value + step, 2));
    }

    public void OnDestroy()
    {
        Engine.Restore();
        visibleNodes.Clear();
        if (instance == this)
            instance = null;
    }

    private void RefreshNow()
    {
        Engine.Restore();
        visibleNodes.Clear();
        nextScan = 0f;
        if (ChinesePlugin.IsChinese(GetLanguage()))
            Engine.ApplyToAllActive(visibleNodes);
    }

    private static float StepScale(float current, float delta)
        => (float)Math.Round(Math.Clamp(current + delta, 0.5f, 1.6f), 2);

    private static string ModeLabel(FontMode m) => m switch
    {
        FontMode.DualReplace => "中文双字体直替 (Dual)",
        FontMode.SingleReplace => "单字体统一直替 (Single)",
        FontMode.Fallback => "原字体 + 中文回退 (Fallback)",
        _ => m.ToString(),
    };

    private void SetStatus(string text)
    {
        statusHint = text;
        statusClearAt = Time.unscaledTime + 3f;
    }

    private void ChangeLanguage(string code)
    {
        var manager = LocaleManager.Seek;
        if (manager == null || string.Equals(code, manager.CurrentServiceLocale, StringComparison.OrdinalIgnoreCase))
            return;
        Engine.Restore();
        visibleNodes.Clear();
        manager.LanguageChange(code, null);
        nextScan = 0f;
    }

    private static string? GetLanguage()
    {
        var manager = LocaleManager.Seek;
        return manager == null ? null : manager.CurrentServiceLocale;
    }

    private static void ValidateNativeMenu(LocaleManager manager)
    {
        try
        {
            Il2CppSystem.Action<Il2CppSystem.Collections.Generic.List<LocaleManager.LanguageInfo>> callback =
                (Action<Il2CppSystem.Collections.Generic.List<LocaleManager.LanguageInfo>>)(choices =>
                {
                    var labels = new List<string>();
                    foreach (var choice in choices)
                        labels.Add($"{choice.Code}/{choice.DisplayName}");
                    ChinesePlugin.Logger.LogInfo($"Smoke test, native Language menu: {string.Join(", ", labels)}");
                    if (File.Exists(Path.Combine(ChinesePlugin.DataDirectory, "smoke-switch.flag")))
                        VerifySwitch(manager);
                });
            manager.StartCoroutine(manager.FindLanguages(callback));
        }
        catch (Exception error)
        {
            ChinesePlugin.Logger.LogError($"Smoke test, native menu list failed: {error}");
        }
    }

    private static void VerifySwitch(LocaleManager manager)
    {
        var original = manager.CurrentServiceLocale;
        if (string.IsNullOrWhiteSpace(original))
            return;
        manager.LanguageChange(ChinesePlugin.Code, (Action)(() =>
        {
            ChinesePlugin.Logger.LogInfo($"Smoke test, switched to {manager.CurrentServiceLocale}");
            manager.LanguageChange("en", (Action)(() =>
            {
                ChinesePlugin.Logger.LogInfo($"Smoke test, English restored: {manager.CurrentServiceLocale}");
                if (!string.Equals(original, "en", StringComparison.OrdinalIgnoreCase))
                    manager.LanguageChange(original, null);
            }));
        }));
    }

    internal void VerifyTypography()
    {
        try
        {
            var presets = FontCatalog.Presets;
            var loaded = presets.Count(preset => FontCatalog.GetFont(preset.Id) != null);
            ChinesePlugin.Logger.LogInfo($"Smoke test, Unity fonts with Chinese glyphs: {loaded}/{presets.Length}.");
            var font = FontCatalog.GetFont(FontCatalog.DefaultBodyFontId);
            if (font == null)
                return;
            var probe = new GameObject("Ashen OZ typography smoke test");
            try
            {
                var text = probe.AddComponent<TextMeshPro>();
                text.font = font;
                text.text = ChinesePlugin.DisplayName;
                text.fontSize = 26f;
                text.fontSizeMin = 18f;
                text.fontSizeMax = 32f;
                var original = new TextState(text, "Probe/Text", font, text.fontSharedMaterial, false, 26f, 18f, 32f, false, null, "");
                Engine.TrackForSmokeTest(text, original);
                text.fontSize = 26f * 1.25f;
                var enlarged = text.fontSize;
                Engine.Restore();
                ChinesePlugin.Logger.LogInfo($"Smoke test, live text {original.Size} -> {enlarged} -> {text.fontSize}.");

                var hFont = FontCatalog.GetFont(FontCatalog.DefaultHeadingFontId);
                var spriteOnly = TypographyEngine.IsSpriteOnlyText("<voffset=-2px><sprite name=\"dpad_left\"></voffset>");
                var mixedText = TypographyEngine.IsSpriteOnlyText("<sprite name=\"dpad_left\"> 灵魂契约");
                var fakeOrigFont = hFont ?? font;
                text.font = fakeOrigFont;
                text.text = "<sprite name=\"dpad_left\">";
                text.fontSize = 24f;
                Engine.ApplyToSingleText(text, hFont, font, forceSizeCheck: false, collectVisible: false);
                var keptOrigFont = text.font == fakeOrigFont && Math.Abs(text.fontSize - 24f) < 0.01f;
                Engine.Restore();
                ChinesePlugin.Logger.LogInfo($"Smoke test, sprite guard spriteOnly={spriteOnly}, mixed={mixedText}, keptFontAndSize={keptOrigFont}.");
            }
            finally
            {
                UnityEngine.Object.Destroy(probe);
            }
        }
        catch (Exception error)
        {
            ChinesePlugin.Logger.LogError($"Smoke test, typography failed: {error}");
        }
    }
}
