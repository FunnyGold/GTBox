// GTBox isolated POC2 (task-166): redirect TMP's FontEngine.LoadFontFace(OS dynamic Font, size) to the real
// OFL Noto Sans CJK OTF file via Harmony, then let TMP_FontAsset.CreateFontAsset(Font) build a dynamic CJK font
// asset and register it as fallback for loaded TMP fonts/texts. Test-only; not part of the product.
// shortcut: POC2 only intercepts the OS dynamic Font instance it creates, uses the machine's installed Noto Sans CJK OTF
// (or other installed CJK font files as diagnostics fallback); no font file is copied or redistributed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace GtboxTmpCjkPoc2
{
    [BepInPlugin("gtbox.poc.tmpcjk2", "GTBox TMP CJK Font POC2", "0.2.0")]
    public class TmpCjkFontPoc2 : BaseUnityPlugin
    {
        private static Font _osFont;
        private static string _fontPath;
        private static byte[] _fontBytes;
        private static bool _useBytes;
        private static int _patchCalls;
        private static int _patchSuccess;
        private static FontEngineError _firstDirect;
        private static TMP_FontAsset _fallback;
        private static float _nextApply;
        private static bool _loggedReady;
        private static bool _loggedGlyph;
        private readonly Dictionary<int, string> _lastText = new Dictionary<int, string>();
        private static readonly List<FontEngineError> _prefixErrors = new List<FontEngineError>();

        protected void Awake()
        {
            try
            {
                string fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                string[] candidates = { "NotoSansCJK-Regular.otf", "NotoSansCJK-Medium.otf", "NotoSansCJK-Bold.otf" };
                foreach (string name in candidates)
                {
                    string p = Path.Combine(fontsDir, name);
                    if (File.Exists(p)) { _fontPath = p; break; }
                }
                if (_fontPath == null)
                {
                    Logger.LogError("[TmpCjkPoc2] Noto Sans CJK OTF not found under " + fontsDir);
                    return;
                }
                Logger.LogInfo("[TmpCjkPoc2] font file: " + _fontPath + " size=" + new FileInfo(_fontPath).Length + " bytes");
                FontEngineError init = FontEngine.InitializeFontEngine();
                Logger.LogInfo("[TmpCjkPoc2] FontEngine.InitializeFontEngine() = " + init + " (" + (int)init + ")");
                _firstDirect = FontEngine.LoadFontFace(_fontPath, 90);
                Logger.LogInfo("[TmpCjkPoc2] direct FontEngine.LoadFontFace(path,90) = " + _firstDirect + " (" + (int)_firstDirect + ")");
                if (_firstDirect != FontEngineError.Success)
                {
                    try
                    {
                        _fontBytes = File.ReadAllBytes(_fontPath);
                        FontEngineError viaBytes = FontEngine.LoadFontFace(_fontBytes, 90);
                        Logger.LogInfo("[TmpCjkPoc2] direct FontEngine.LoadFontFace(bytes,90) = " + viaBytes + " (" + (int)viaBytes + ")");
                        if (viaBytes == FontEngineError.Success) _useBytes = true;
                    }
                    catch (Exception e) { Logger.LogError("[TmpCjkPoc2] bytes load failed: " + e); }
                    if (!_useBytes)
                    {
                        // Still try TMP CreateFontAsset through the prefix with the file path (it may succeed at pointSize 90 even if direct failed? log and stop).
                        Logger.LogWarning("[TmpCjkPoc2] Noto OTF direct loads did not return Success; will still try TMP CreateFontAsset via prefix");
                    }
                }
                _osFont = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans CJK SC", "Noto Sans CJK JP", "Microsoft YaHei", "SimHei" }, 32);
                if (_osFont == null) { Logger.LogError("[TmpCjkPoc2] Font.CreateDynamicFontFromOSFont returned null"); return; }
                Logger.LogInfo("[TmpCjkPoc2] OS dynamic Font created: " + _osFont.name);
                Harmony harmony = new Harmony("gtbox.poc.tmpcjk2");
                MethodInfo target = AccessTools.Method(typeof(FontEngine), "LoadFontFace", new[] { typeof(Font), typeof(int) });
                if (target == null) { Logger.LogError("[TmpCjkPoc2] Harmony target FontEngine.LoadFontFace(Font,int) not found"); return; }
                MethodInfo prefix = AccessTools.Method(typeof(TmpCjkFontPoc2), "FontLoadPrefix");
                harmony.Patch(target, prefix: new HarmonyMethod(prefix));
                Logger.LogInfo("[TmpCjkPoc2] Harmony patched " + target.DeclaringType.FullName + "." + target.Name + " with prefix");
                _fallback = TMP_FontAsset.CreateFontAsset(_osFont);
                Logger.LogInfo("[TmpCjkPoc2] TMP_FontAsset.CreateFontAsset(osFont) = " + (_fallback == null ? "null" : "ok") + " patchCalls=" + _patchCalls + " patchSuccess=" + _patchSuccess + " firstDirect=" + _firstDirect + " (" + (int)_firstDirect + ")");
                if (_fallback == null) { Logger.LogError("[TmpCjkPoc2] CreateFontAsset returned null; no font fallback registered"); return; }
                _fallback.name = "GTBoxPoc2CjkFallback";
                _fallback.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                _fallback.ReadFontAssetDefinition();
                Logger.LogInfo("[TmpCjkPoc2] dynamic TMP_FontAsset created: " + _fallback.name + " face=" + _fallback.faceInfo.familyName + "/" + _fallback.faceInfo.styleName + " pointSize=" + _fallback.faceInfo.pointSize + " atlas=" + _fallback.atlasWidth + "x" + _fallback.atlasHeight);
                SceneManager.sceneLoaded += OnSceneLoaded;
                Apply("awake");
            }
            catch (Exception e)
            {
                Logger.LogError("[TmpCjkPoc2] init failed: " + e);
            }
        }

        private static bool FontLoadPrefix(Font font, int pointSize, ref FontEngineError __result)
        {
            if (font == null || _osFont == null || !ReferenceEquals(font, _osFont)) return true;
            _patchCalls++;
            try
            {
                FontEngineError err;
                if (_useBytes && _fontBytes != null) err = FontEngine.LoadFontFace(_fontBytes, pointSize);
                else err = FontEngine.LoadFontFace(_fontPath, pointSize);
                if (err == FontEngineError.Success) _patchSuccess++;
                else if (_prefixErrors.Count < 8) _prefixErrors.Add(err);
                __result = err;
                return false;
            }
            catch (Exception e)
            {
                if (_prefixErrors.Count < 8) _prefixErrors.Add((FontEngineError)(-1));
                System.Console.Error.WriteLine("[TmpCjkPoc2] prefix exception: " + e);
                return true;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Logger.LogInfo("[TmpCjkPoc2] scene loaded: " + scene.name);
            Apply("scene " + scene.name);
        }

        private void Update()
        {
            if (_fallback == null) return;
            if (Time.unscaledTime < _nextApply) return;
            _nextApply = Time.unscaledTime + 0.75f;
            Apply("tick");
        }

        private void Apply(string why)
        {
            try
            {
                int globalAdded = 0;
                List<TMP_FontAsset> global = TMP_Settings.fallbackFontAssets;
                if (global != null && !global.Contains(_fallback)) { global.Add(_fallback); globalAdded = 1; }
                int fontTables = 0;
                TMP_FontAsset defaultFont = TMP_Settings.defaultFontAsset;
                if (defaultFont != null && defaultFont != _fallback)
                {
                    if (defaultFont.fallbackFontAssetTable == null) defaultFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!defaultFont.fallbackFontAssetTable.Contains(_fallback)) { defaultFont.fallbackFontAssetTable.Add(_fallback); fontTables++; }
                }
                TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                for (int i = 0; i < fonts.Length; i++)
                {
                    TMP_FontAsset fa = fonts[i];
                    if (fa == null || fa == _fallback) continue;
                    if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!fa.fallbackFontAssetTable.Contains(_fallback)) { fa.fallbackFontAssetTable.Add(_fallback); fontTables++; }
                }
                int updated = 0;
                int missingCount = 0;
                TMP_Text[] texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
                for (int i = 0; i < texts.Length; i++)
                {
                    TMP_Text t = texts[i];
                    if (t == null) continue;
                    int id = t.GetInstanceID();
                    string txt = t.text ?? "";
                    string prev;
                    if (_lastText.TryGetValue(id, out prev) && prev == txt) continue;
                    _lastText[id] = txt;
                    if (txt.Length > 0)
                    {
                        try
                        {
                            string missing;
                            _fallback.TryAddCharacters(txt, out missing);
                            if (!string.IsNullOrEmpty(missing)) missingCount += missing.Length;
                        }
                        catch (Exception e) { Logger.LogError("[TmpCjkPoc2] TryAddCharacters failed: " + e.Message); }
                    }
                    try { t.ForceMeshUpdate(true, true); updated++; } catch { }
                }
                if (!_loggedReady)
                {
                    Logger.LogInfo("[TmpCjkPoc2] fallback registered: globalAdded=" + globalAdded + " fontTables=" + fontTables + " textsUpdated=" + updated + " why=" + why);
                    _loggedReady = true;
                }
                if (updated > 0 && !_loggedGlyph)
                {
                    int glyphCount = _fallback.characterTable == null ? -1 : _fallback.characterTable.Count;
                    Logger.LogInfo("[TmpCjkPoc2] after text update: updated=" + updated + " missingChars=" + missingCount + " fallbackCharacters=" + glyphCount + " patchCalls=" + _patchCalls + " patchSuccess=" + _patchSuccess);
                    _loggedGlyph = true;
                }
            }
            catch (Exception e)
            {
                Logger.LogError("[TmpCjkPoc2] apply failed: " + e);
            }
        }
    }
}
