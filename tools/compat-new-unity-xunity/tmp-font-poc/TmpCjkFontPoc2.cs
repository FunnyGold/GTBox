// GTBox isolated POC2-hardened (task-168): opt-in runtime CJK TMP font fallback using a user-supplied regular OTF/TTF.
// - Font path: env GTBOX_TMP_CJK_FONT (preferred) or first non-comment line of font-path.txt next to this DLL; no hardcoded font.
// - Fail-open: missing/invalid/non-regular/bad font -> one BepInEx warning, no Harmony patch installed; game runs normally.
// - Hook safety: prefix catches every exception and falls back to the original FontEngine.LoadFontFace(Font,int) logic + one warning.
// This is an experimental tool, not part of the product; no font file is bundled, copied or redistributed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace GtboxTmpCjkPoc2
{
    [BepInPlugin("gtbox.poc.tmpcjk2", "GTBox TMP CJK Font POC2 (hardened)", "0.3.0")]
    public class TmpCjkFontPoc2 : BaseUnityPlugin
    {
        private const long MinFontBytes = 16 * 1024;
        private const long MaxFontBytes = 64 * 1024 * 1024;
        private static ManualLogSource _log;
        private static bool _warned;
        private static bool _initDone;
        private static bool _active;
        private static Font _osFont;
        private static string _fontPath;
        private static int _patchCalls;
        private static int _patchSuccess;
        private static TMP_FontAsset _fallback;
        private float _nextApply;
        private bool _loggedReady;
        private bool _loggedGlyph;
        private readonly Dictionary<int, string> _lastText = new Dictionary<int, string>();

        private static void WarnOnce(string message)
        {
            if (_warned) return;
            _warned = true;
            if (_log != null) _log.LogWarning("[TmpCjkPoc2] " + message);
        }

        protected void Awake()
        {
            if (_initDone) return;
            _initDone = true;
            _log = Logger;
            try
            {
                string source;
                _fontPath = ResolveConfiguredFont(out source);
                if (_fontPath == null)
                {
                    WarnOnce("no CJK font configured; POC disabled (fail-open). Set env GTBOX_TMP_CJK_FONT or create font-path.txt next to the plugin DLL.");
                    return;
                }
                _log.LogInfo("[TmpCjkPoc2] v0.3.0 font path source=" + source + " path=" + _fontPath);
                string reason;
                if (!ValidateAndProbeFont(_fontPath, out reason))
                {
                    WarnOnce("font rejected: " + reason + "; POC disabled (fail-open)");
                    return;
                }
                _osFont = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans CJK SC", "Noto Sans CJK JP", "Microsoft YaHei", "SimHei" }, 32);
                if (_osFont == null) { WarnOnce("Font.CreateDynamicFontFromOSFont returned null; POC disabled (fail-open)"); return; }
                _log.LogInfo("[TmpCjkPoc2] OS dynamic Font created: " + _osFont.name);
                MethodInfo target = AccessTools.Method(typeof(FontEngine), "LoadFontFace", new[] { typeof(Font), typeof(int) });
                if (target == null) { WarnOnce("Harmony target FontEngine.LoadFontFace(Font,int) not found (TMP/Unity version mismatch?); POC disabled (fail-open)"); return; }
                Harmony harmony = new Harmony("gtbox.poc.tmpcjk2");
                harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(TmpCjkFontPoc2), "FontLoadPrefix")));
                _log.LogInfo("[TmpCjkPoc2] Harmony patched " + target.DeclaringType.FullName + "." + target.Name + " with fail-open prefix");
                _active = true; // enabled only for creating the asset below; prefix only redirects our own _osFont reference
                _fallback = TMP_FontAsset.CreateFontAsset(_osFont);
                _log.LogInfo("[TmpCjkPoc2] TMP_FontAsset.CreateFontAsset(osFont)=" + (_fallback == null ? "null" : "ok") + " patchCalls=" + _patchCalls + " patchSuccess=" + _patchSuccess);
                if (_fallback == null) { _active = false; WarnOnce("TMP_FontAsset.CreateFontAsset returned null; POC disabled (fail-open)"); return; }
                _fallback.name = "GTBoxPoc2CjkFallback";
                _fallback.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                _fallback.ReadFontAssetDefinition();
                _log.LogInfo("[TmpCjkPoc2] dynamic TMP_FontAsset: " + _fallback.name + " face=" + _fallback.faceInfo.familyName + "/" + _fallback.faceInfo.styleName + " pointSize=" + _fallback.faceInfo.pointSize + " atlas=" + _fallback.atlasWidth + "x" + _fallback.atlasHeight);
                SceneManager.sceneLoaded += OnSceneLoaded;
                Apply("awake");
            }
            catch (Exception e)
            {
                _active = false;
                WarnOnce("init failed (fail-open): " + e.GetType().Name + ": " + e.Message);
            }
        }

        // Resolution order: env GTBOX_TMP_CJK_FONT > first non-comment line of font-path.txt in the plugin directory > none.
        private static string ResolveConfiguredFont(out string source)
        {
            source = "none";
            string env = Environment.GetEnvironmentVariable("GTBOX_TMP_CJK_FONT");
            if (!string.IsNullOrWhiteSpace(env)) { source = "env GTBOX_TMP_CJK_FONT"; return env.Trim().Trim('"'); }
            try
            {
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string cfg = Path.Combine(dir, "font-path.txt");
                if (File.Exists(cfg))
                {
                    source = "plugin-dir font-path.txt";
                    foreach (string raw in File.ReadAllLines(cfg))
                    {
                        string line = raw.Trim().Trim('\uFEFF');
                        if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                        return line.Trim('"');
                    }
                    source = "plugin-dir font-path.txt (empty)";
                    return null;
                }
            }
            catch (Exception e) { WarnOnce("font-path.txt read failed (fail-open): " + e.GetType().Name + ": " + e.Message); }
            return null;
        }

        // Only existing, regular-weight standalone .otf/.ttf files of reasonable size (16 KiB..64 MiB) are accepted.
        private bool ValidateAndProbeFont(string path, out string reason)
        {
            reason = null;
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".otf" && ext != ".ttf") { reason = "unsupported extension '" + ext + "' (only .otf/.ttf; no .ttc/.woff)"; return false; }
                string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                string[] nonRegular = { "bold", "italic", "oblique", "black", "heavy", "thin", "light", "medium", "semi", "demi", "extra" };
                foreach (string token in nonRegular)
                    if (name.Contains(token)) { reason = "filename suggests non-regular weight/style ('" + token + "'); only Regular is accepted"; return false; }
                if (!File.Exists(path)) { reason = "file not found: " + path; return false; }
                FileAttributes attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.Directory) != 0) { reason = "path is a directory"; return false; }
                if ((attrs & FileAttributes.ReparsePoint) != 0) { reason = "refusing reparse point/symlink font path"; return false; }
                long size = new FileInfo(path).Length;
                if (size < MinFontBytes || size > MaxFontBytes) { reason = "size " + size + " bytes outside allowed range " + MinFontBytes + ".." + MaxFontBytes; return false; }
                if (FontEngine.InitializeFontEngine() != FontEngineError.Success) { reason = "FontEngine.InitializeFontEngine failed"; return false; }
                FontEngineError loaded = FontEngine.LoadFontFace(path, 90);
                _log.LogInfo("[TmpCjkPoc2] probe FontEngine.LoadFontFace(path,90)=" + loaded + " (" + (int)loaded + ") size=" + size);
                if (loaded != FontEngineError.Success) { reason = "FontEngine.LoadFontFace failed with " + loaded + " (" + (int)loaded + ") for " + path; return false; }
                FaceInfo info = FontEngine.GetFaceInfo();
                string style = info.styleName ?? "";
                if (style.Length > 0 && style.IndexOf("Regular", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    reason = "font face style '" + style + "' is not Regular";
                    return false;
                }
                _log.LogInfo("[TmpCjkPoc2] font accepted: family=" + info.familyName + " style=" + style + " pointSize=" + info.pointSize);
                return true;
            }
            catch (Exception e)
            {
                reason = "validation exception " + e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        // Fail-open prefix: only our own OS dynamic Font is redirected; any exception/disabled state returns true and lets Unity's original method run.
        private static bool FontLoadPrefix(Font font, int pointSize, ref FontEngineError __result)
        {
            if (!_active || _osFont == null || font == null || !ReferenceEquals(font, _osFont)) return true;
            try
            {
                _patchCalls++;
                FontEngineError err = FontEngine.LoadFontFace(_fontPath, pointSize);
                if (err == FontEngineError.Success) _patchSuccess++;
                else WarnOnce("FontEngine.LoadFontFace(path," + pointSize + ") failed inside hook: " + err + " (" + (int)err + "); falling back to original logic");
                __result = err;
                return false;
            }
            catch (Exception e)
            {
                _active = false;
                WarnOnce("hook exception, falling back to original logic (fail-open): " + e.GetType().Name + ": " + e.Message);
                return true;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try { _log.LogInfo("[TmpCjkPoc2] scene loaded: " + scene.name); Apply("scene " + scene.name); }
            catch (Exception e) { WarnOnce("OnSceneLoaded failed (fail-open): " + e.GetType().Name + ": " + e.Message); }
        }

        private void Update()
        {
            if (_fallback == null || !_active) return;
            if (Time.unscaledTime < _nextApply) return;
            _nextApply = Time.unscaledTime + 0.75f;
            Apply("tick");
        }

        private void Apply(string why)
        {
            try
            {
                if (_fallback == null) return;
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
                        catch (Exception e) { WarnOnce("TryAddCharacters failed (continuing): " + e.GetType().Name + ": " + e.Message); }
                    }
                    try { t.ForceMeshUpdate(true, true); updated++; } catch { }
                }
                if (!_loggedReady)
                {
                    _log.LogInfo("[TmpCjkPoc2] fallback registered: globalAdded=" + globalAdded + " fontTables=" + fontTables + " textsUpdated=" + updated + " why=" + why);
                    _loggedReady = true;
                }
                if (updated > 0 && !_loggedGlyph)
                {
                    int glyphCount = _fallback.characterTable == null ? -1 : _fallback.characterTable.Count;
                    _log.LogInfo("[TmpCjkPoc2] after text update: updated=" + updated + " missingChars=" + missingCount + " fallbackCharacters=" + glyphCount + " patchCalls=" + _patchCalls + " patchSuccess=" + _patchSuccess);
                    _loggedGlyph = true;
                }
            }
            catch (Exception e)
            {
                WarnOnce("Apply failed (continuing without further updates): " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
