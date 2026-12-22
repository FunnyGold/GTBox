// GTBox isolated POC (task-162): create a dynamic CJK TMP_FontAsset from an OS-installed font at runtime
// and register it as a fallback for already loaded TMP fonts/texts. Test-only; not part of the product.
// shortcut: POC uses OS-installed Noto Sans CJK / Microsoft YaHei etc. by family name (no font file bundled or redistributed).
using System;
using System.Collections.Generic;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GtboxTmpCjkPoc
{
    [BepInPlugin("gtbox.poc.tmpcjk", "GTBox TMP CJK Font POC", "0.1.0")]
    public class TmpCjkFontPoc : BaseUnityPlugin
    {
        private static readonly string[] OsFontNames = { "Noto Sans CJK SC", "Noto Sans CJK JP", "Microsoft YaHei", "SimHei", "DengXian", "SimSun" };
        private TMP_FontAsset _fallback;
        private float _nextApply;
        private bool _loggedReady;
        private readonly Dictionary<int, string> _lastText = new Dictionary<int, string>();

        protected void Awake()
        {
            try
            {
                Font osFont = Font.CreateDynamicFontFromOSFont(OsFontNames, 32);
                if (osFont == null) { Logger.LogError("[TmpCjkPoc] no OS CJK font available"); return; }
                Logger.LogInfo("[TmpCjkPoc] OS dynamic Font created: " + osFont.name);
                _fallback = TMP_FontAsset.CreateFontAsset(osFont);
                if (_fallback == null) { Logger.LogError("[TmpCjkPoc] TMP_FontAsset.CreateFontAsset returned null"); return; }
                _fallback.name = "GTBoxPocCjkFallback";
                _fallback.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                _fallback.ReadFontAssetDefinition();
                Logger.LogInfo("[TmpCjkPoc] dynamic TMP_FontAsset created: " + _fallback.name + " glyphTable=" + (_fallback.characterTable == null ? 0 : _fallback.characterTable.Count));
                SceneManager.sceneLoaded += OnSceneLoaded;
                Apply("awake");
            }
            catch (Exception e)
            {
                Logger.LogError("[TmpCjkPoc] init failed: " + e);
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Logger.LogInfo("[TmpCjkPoc] scene loaded: " + scene.name);
            Apply("scene " + scene.name);
        }

        private void Update()
        {
            if (_fallback == null) return;
            if (Time.unscaledTime < _nextApply) return;
            _nextApply = Time.unscaledTime + 0.75f;
            Apply("tick");
        }

        private static void AddToList(List<TMP_FontAsset> list, TMP_FontAsset fa)
        {
            if (list == null) return;
            if (!list.Contains(fa)) list.Add(fa);
        }

        private void Apply(string why)
        {
            try
            {
                int globalAdded = 0;
                List<TMP_FontAsset> global = TMP_Settings.fallbackFontAssets;
                if (global != null && !global.Contains(_fallback))
                {
                    global.Add(_fallback);
                    globalAdded = 1;
                }
                int fontTables = 0;
                TMP_FontAsset defaultFont = TMP_Settings.defaultFontAsset;
                if (defaultFont != null && defaultFont != _fallback)
                {
                    if (defaultFont.fallbackFontAssetTable == null) defaultFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!defaultFont.fallbackFontAssetTable.Contains(_fallback))
                    {
                        defaultFont.fallbackFontAssetTable.Add(_fallback);
                        fontTables++;
                    }
                }
                TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                for (int i = 0; i < fonts.Length; i++)
                {
                    TMP_FontAsset fa = fonts[i];
                    if (fa == null || fa == _fallback) continue;
                    if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!fa.fallbackFontAssetTable.Contains(_fallback))
                    {
                        fa.fallbackFontAssetTable.Add(_fallback);
                        fontTables++;
                    }
                }
                int updated = 0;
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
                    try { t.ForceMeshUpdate(true, true); updated++; } catch { }
                }
                if (!_loggedReady)
                {
                    Logger.LogInfo("[TmpCjkPoc] fallback registered: globalAdded=" + globalAdded + " fontTables=" + fontTables + " textsUpdated=" + updated + " why=" + why);
                    _loggedReady = true;
                }
            }
            catch (Exception e)
            {
                Logger.LogError("[TmpCjkPoc] apply failed: " + e);
            }
        }
    }
}
