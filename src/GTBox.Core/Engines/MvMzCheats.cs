using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

public sealed class CheatOptions
{
    public bool GodMode { get; set; }
    public bool Noclip { get; set; }
    public bool NoEncounter { get; set; }
    public bool AlwaysDash { get; set; }
    /// <summary>移动速度倍率（1 = 原速）。</summary>
    public double SpeedMultiplier { get; set; } = 1.0;
    /// <summary>是否附带游戏内作弊面板（热键呼出）。</summary>
    public bool InGamePanel { get; set; }
    /// <summary>面板热键，如 F8 / Ctrl+F8 / Alt+1。</summary>
    public string Hotkey { get; set; } = "F8";

    public bool Any => GodMode || Noclip || NoEncounter || AlwaysDash || SpeedMultiplier > 1.001 || InGamePanel;

    public string Summary()
    {
        var parts = new List<string>();
        if (GodMode) parts.Add("无敌");
        if (Noclip) parts.Add("穿墙");
        if (NoEncounter) parts.Add("不遇敌");
        if (AlwaysDash) parts.Add("始终冲刺");
        if (SpeedMultiplier > 1.001) parts.Add($"移速×{SpeedMultiplier:0.##}");
        if (InGamePanel) parts.Add($"面板 {Hotkey}");
        return parts.Count == 0 ? "无" : string.Join("、", parts);
    }
}

/// <summary>
/// MV/MZ 作弊插件：只放一个 js/plugins 插件（可一键卸载），不改 data、不改内存。
/// 面板热键与被动项在 GTBox 设置页配置，安装时写进插件；面板里的开关运行时立即生效。
/// </summary>
public static class MvMzCheats
{
    public const string PluginName = "GTBoxCheats";

    private static bool IsMv(GameEntry g) => g.EngineId.Equals("mv", StringComparison.OrdinalIgnoreCase);
    private static string JsDir(GameEntry g) => IsMv(g) ? Path.Combine(g.RootDir, "www", "js") : Path.Combine(g.RootDir, "js");
    public static string PluginPath(GameEntry g) => Path.Combine(JsDir(g), "plugins", PluginName + ".js");
    public static string PluginsIndexPath(GameEntry g) => Path.Combine(JsDir(g), "plugins.js");
    public static bool IsInstalled(GameEntry g) => File.Exists(PluginPath(g));

    public static string[] HotkeyOptions { get; } =
    {
        "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
        "Ctrl+F1", "Ctrl+F2", "Ctrl+F3", "Ctrl+F4", "Ctrl+F5", "Ctrl+F6", "Ctrl+F7", "Ctrl+F8",
        "Ctrl+F9", "Ctrl+F10", "Ctrl+F11", "Ctrl+F12",
        "Alt+F8", "Shift+F8"
    };

    /// <summary>按原文件是否带 BOM 写回（Encoding.GetBytes 不会带 preamble，必须自己拼）。</summary>
    private static void WriteTextPreservingBom(string path, string text, bool bom)
    {
        var enc = new UTF8Encoding(false);
        var body = enc.GetBytes(text);
        if (!bom)
        {
            EncodingHelper.WriteBytes(path, body);
            return;
        }
        var preamble = new UTF8Encoding(true).GetPreamble();
        var result = new byte[preamble.Length + body.Length];
        preamble.CopyTo(result, 0);
        body.CopyTo(result, preamble.Length);
        EncodingHelper.WriteBytes(path, result);
    }

    public static (bool ok, string message) Install(GameEntry g, CheatOptions options)
    {
        try
        {
            var index = PluginsIndexPath(g);
            if (!File.Exists(index)) return (false, "找不到 js/plugins.js，这个目录可能不是 MV/MZ 游戏。");
            if (!options.Any) return (false, "没有勾选任何作弊项");

            // 先备份要动到的现有文件：备份失败就中止，不能先写插件再发现备份不了
            var pluginPath = PluginPath(g);
            var toBackup = new List<string> { Path.GetRelativePath(g.RootDir, index).Replace('\\', '/') };
            if (File.Exists(pluginPath))
                toBackup.Add(Path.GetRelativePath(g.RootDir, pluginPath).Replace('\\', '/'));
            var backup = new BackupService().Create(g, toBackup, "patch", "安装作弊插件前备份");

            var dir = Path.Combine(JsDir(g), "plugins");
            Directory.CreateDirectory(dir);
            EncodingHelper.WriteText(pluginPath, BuildPlugin(options), new UTF8Encoding(false));

            var rawBytes = File.ReadAllBytes(index);
            var hadBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            var js = hadBom ? Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3) : Encoding.UTF8.GetString(rawBytes);
            if (!js.Contains(PluginName, StringComparison.Ordinal))
            {
                File.SetAttributes(index, File.GetAttributes(index) & ~FileAttributes.ReadOnly);
                js += Environment.NewLine +
                      "// GTBox cheats" + Environment.NewLine +
                      "if (typeof $plugins !== 'undefined') { $plugins.push({name:'" + PluginName + "',status:true,description:'GTBox 作弊（单机）',parameters:{}}); }" +
                      Environment.NewLine;
                WriteTextPreservingBom(index, js, hadBom);
                Log.Info("作弊插件已注册 plugins.js（备份 " + backup.Id + "）");
            }
            var msg = $"已安装作弊插件：{options.Summary()}（启动游戏生效，可一键卸载）";
            Log.Info(msg);
            return (true, msg);
        }
        catch (Exception ex)
        {
            Log.Error("安装作弊插件失败：" + ex);
            return (false, "安装失败：" + ex.Message);
        }
    }

    public static (bool ok, string message) Uninstall(GameEntry g)
    {
        try
        {
            var plugin = PluginPath(g);
            if (File.Exists(plugin))
            {
                File.SetAttributes(plugin, File.GetAttributes(plugin) & ~FileAttributes.ReadOnly);
                File.Delete(plugin);
            }
            var index = PluginsIndexPath(g);
            if (File.Exists(index))
            {
                var raw = File.ReadAllBytes(index);
                var hadBom2 = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
                var text = hadBom2 ? Encoding.UTF8.GetString(raw, 3, raw.Length - 3) : Encoding.UTF8.GetString(raw);
                var lines = text.Replace("\r\n", "\n").Split('\n')
                    .Where(l => !l.Contains("GTBox", StringComparison.Ordinal)).ToArray();
                File.SetAttributes(index, File.GetAttributes(index) & ~FileAttributes.ReadOnly);
                WriteTextPreservingBom(index, string.Join(Environment.NewLine, lines), hadBom2);
            }
            return (true, "已卸载作弊插件");
        }
        catch (Exception ex)
        {
            return (false, "卸载失败：" + ex.Message);
        }
    }

    internal static string BuildPlugin(CheatOptions o)
    {
        return Template.Replace("__CFG__", BuildCfg(o));
    }

    /// <summary>
    /// 注入模式用的同一份脚本：不写任何文件，直接在游戏页面里执行。
    /// 默认所有作弊项**关闭**、只带面板（游戏内按热键呼出再勾选），避免未经确认就改游戏行为。
    /// </summary>
    public static string BuildInlineScript(CheatOptions? o = null)
    {
        o ??= new CheatOptions { InGamePanel = true, Hotkey = "F8" };
        return Template.Replace("__CFG__", BuildCfg(o));
    }

    private static string BuildCfg(CheatOptions o)
    {
        var cfg = "{ god: " + B(o.GodMode) + ", noclip: " + B(o.Noclip) +
                  ", noEncounter: " + B(o.NoEncounter) + ", alwaysDash: " + B(o.AlwaysDash) +
                  ", speed: " + o.SpeedMultiplier.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                  ", panel: " + B(o.InGamePanel) +
                  ", hotkey: '" + (o.Hotkey ?? "F8").Replace("'", "") + "' }";
        return cfg;
    }

    private static string B(bool v) => v ? "true" : "false";

    private const string Template = """
/*:
 * @plugindesc GTBox 作弊插件（单机用，可随时卸载）
 * @author GTBox
 */
(function () {
    'use strict';
    // 幂等守卫：插件模式只会执行一次；注入模式下可能被重复注入（刷新/切场景），这里防重
    if (window.__gtboxCheatInstalled) return;
    window.__gtboxCheatInstalled = true;
    var cfg = __CFG__;
    var live = {
        god: cfg.god, noclip: cfg.noclip, noEncounter: cfg.noEncounter,
        alwaysDash: cfg.alwaysDash, speed: cfg.speed
    };

    // 面板里的开关用 localStorage 记着，重启游戏后仍然生效
    try {
        var savedLive = localStorage.getItem('gtbox-cheats');
        if (savedLive) {
            var s = JSON.parse(savedLive);
            if (typeof s.god === 'boolean') live.god = s.god;
            if (typeof s.noclip === 'boolean') live.noclip = s.noclip;
            if (typeof s.noEncounter === 'boolean') live.noEncounter = s.noEncounter;
            if (typeof s.alwaysDash === 'boolean') live.alwaysDash = s.alwaysDash;
            if (typeof s.speed === 'number') live.speed = s.speed;
        }
    } catch (e) { }

    function persist() {
        try { localStorage.setItem('gtbox-cheats', JSON.stringify(live)); } catch (e) { }
    }

    function safe(fn) { try { fn(); } catch (e) { console.warn('GTBoxCheats', e); } }

    // ── 被动项（读 live，面板里改立即生效）──
    safe(function () {
        var gainHp = Game_Battler.prototype.gainHp;
        Game_Battler.prototype.gainHp = function (value) {
            if (value < 0 && live.god && this.isActor && this.isActor()) return;
            return gainHp.call(this, value);
        };
    });
    safe(function () {
        var base = Game_Player.prototype.isCollided;
        Game_Player.prototype.isCollided = function (x, y) {
            return live.noclip ? false : base.call(this, x, y);
        };
    });
    safe(function () {
        var base = Game_Player.prototype.updateEncounterCount;
        Game_Player.prototype.updateEncounterCount = function () {
            if (live.noEncounter) return;
            return base.call(this);
        };
    });
    safe(function () {
        var base = Game_Player.prototype.isDashButtonPressed;
        Game_Player.prototype.isDashButtonPressed = function () {
            return live.alwaysDash ? true : base.call(this);
        };
    });
    safe(function () {
        var base = Game_CharacterBase.prototype.distancePerFrame;
        Game_CharacterBase.prototype.distancePerFrame = function () {
            return base.call(this) * (live.speed > 1 ? live.speed : 1);
        };
    });

    // ── 游戏内面板 ──
    if (!cfg.panel) return;

    var panel = null, statusEl = null;

    function keyCodeOf(name) {
        var table = { F1: 112, F2: 113, F3: 114, F4: 115, F5: 116, F6: 117, F7: 118, F8: 119, F9: 120, F10: 121, F11: 122, F12: 123 };
        return table[name.toUpperCase()] || 0;
    }

    function matches(e) {
        var parts = String(cfg.hotkey || 'F8').split('+');
        var key = parts.pop();
        var needCtrl = parts.indexOf('Ctrl') >= 0;
        var needAlt = parts.indexOf('Alt') >= 0;
        var needShift = parts.indexOf('Shift') >= 0;
        if (!!e.ctrlKey !== needCtrl || !!e.altKey !== needAlt || !!e.shiftKey !== needShift) return false;
        if (keyCodeOf(key) && e.keyCode === keyCodeOf(key)) return true;
        return (e.key || '').toUpperCase() === key.toUpperCase();
    }

    function el(tag, style, html) {
        var node = document.createElement(tag);
        if (style) node.style.cssText = style;
        if (html) node.innerHTML = html;
        return node;
    }

    function num(id, def) {
        var node = document.getElementById(id);
        var v = node ? parseInt(node.value, 10) : def;
        return isNaN(v) ? def : v;
    }

    function setStatus(text) {
        if (statusEl) statusEl.textContent = text;
    }

        function itemData(type) {
            if (type === 'weapon') return $dataWeapons;
            if (type === 'armor') return $dataArmors;
            return $dataItems;
        }

    function fillItemOptions() {
        var sel = document.getElementById('gtb-itemid');
        if (!sel) return;
        var type = document.getElementById('gtb-itemtype').value;
        var list = itemData(type);
        var cur = sel.value;
        sel.innerHTML = '';
        if (!list) return;
        for (var i = 1; i < list.length; i++) {
            if (!list[i]) continue;
            var opt = document.createElement('option');
            opt.value = String(i);
            opt.textContent = i + '：' + list[i].name;
            sel.appendChild(opt);
        }
        if (cur) sel.value = cur;
    }

    function fillSkillOptions() {
        var sel = document.getElementById('gtb-skillid');
        if (!sel || sel.options.length || typeof $dataSkills === 'undefined' || !$dataSkills) return;
        for (var i = 1; i < $dataSkills.length; i++) {
            if (!$dataSkills[i]) continue;
            var opt = document.createElement('option');
            opt.value = String(i);
            opt.textContent = i + '：' + $dataSkills[i].name;
            sel.appendChild(opt);
        }
    }

    function updateCoord() {
        var node = document.getElementById('gtb-coord');
        if (!node || typeof $gamePlayer === 'undefined' || !$gamePlayer) return;
        var map = (typeof $gameMap !== 'undefined' && $gameMap) ? $gameMap.mapId() : 0;
        node.textContent = '当前：地图 ' + map + '  X ' + Math.round($gamePlayer.x) + '  Y ' + Math.round($gamePlayer.y);
    }

        function fillMaps() {
            var sel = document.getElementById('gtb-map');
            if (!sel || sel.options.length || typeof $dataMapInfos === 'undefined' || !$dataMapInfos) return;
            for (var i = 0; i < $dataMapInfos.length; i++) {
                var info = $dataMapInfos[i];
                if (!info || !info.name) continue;
                var opt = document.createElement('option');
                opt.value = String(info.id);
                opt.textContent = info.id + '：' + info.name;
                sel.appendChild(opt);
            }
        }

    function refresh() {
        if (!panel) return;
        if (typeof $gameParty !== 'undefined' && $gameParty) {
            var g = document.getElementById('gtb-gold');
            if (g && document.activeElement !== g) g.value = $gameParty.gold();
        }
        ['god', 'noclip', 'noEncounter', 'alwaysDash'].forEach(function (k) {
            var box = document.getElementById('gtb-' + k);
            if (box) box.checked = !!live[k];
        });
        fillMaps();
        fillItemOptions();
        fillSkillOptions();
        updateCoord();
        var sp = document.getElementById('gtb-speed');        if (sp) sp.value = String(live.speed);
    }

    function build() {
        var style = el('style', '', [
            '#gtb-panel{position:fixed;right:18px;top:18px;width:300px;z-index:999999;background:rgba(22,26,34,.96);',
            'color:#e9edf5;border:1px solid #3a4a6b;border-radius:12px;font:13px/1.5 "Microsoft YaHei",sans-serif;',
            'box-shadow:0 12px 40px rgba(0,0,0,.45);display:none;overflow:hidden}',
            '#gtb-panel header{padding:9px 12px;background:#1d2636;font-weight:bold;display:flex;justify-content:space-between}',
            '#gtb-panel .gtb-body{padding:10px 12px}',
            '#gtb-panel .gtb-row{display:flex;align-items:center;gap:6px;margin:6px 0;flex-wrap:wrap}',
            '#gtb-panel input[type=number]{width:74px;background:#12161e;color:#e9edf5;border:1px solid #3a4a6b;border-radius:6px;padding:3px 6px}',
            '#gtb-panel select{background:#12161e;color:#e9edf5;border:1px solid #3a4a6b;border-radius:6px;padding:3px 6px}',
            '#gtb-panel button{background:#2a3350;color:#e9edf5;border:1px solid #3a4a6b;border-radius:6px;padding:4px 9px;cursor:pointer}',
            '#gtb-panel button:hover{background:#34406a}',
            '#gtb-panel .gtb-status{color:#8d99ad;font-size:11px;margin-top:6px;min-height:16px}',
            '#gtb-panel label{display:flex;align-items:center;gap:5px}'
        ].join(''));
        document.head.appendChild(style);

        panel = el('div', '', '');
        panel.id = 'gtb-panel';
        window.__gtboxCheatPanelOpen = false;
        panel.innerHTML = [
            '<header><span>GTBox 修改器</span><span style="cursor:pointer" id="gtb-close">✕</span></header>',
            '<div class="gtb-body">',
            '  <div class="gtb-row"><span>金钱</span><input type="number" id="gtb-gold" step="100"><button id="gtb-setgold">设置</button><button id="gtb-addgold">+1000</button></div>',
            '  <div class="gtb-row"><button id="gtb-recover">全员恢复</button><button id="gtb-full">补满 HP/MP</button></div>',
            '  <div class="gtb-row"><span>物品</span><select id="gtb-itemtype"><option value="item">道具</option><option value="weapon">武器</option><option value="armor">防具</option></select>',
            '    <select id="gtb-itemid" style="max-width:150px"></select><input type="number" id="gtb-itemcount" value="1" style="width:48px"><button id="gtb-itemadd">添加</button><span id="gtb-itemhave"></span></div>',
            '  <div class="gtb-row"><span>技能</span><select id="gtb-skillid" style="max-width:150px"></select><button id="gtb-skilladd">全体学习</button></div>',
            '  <div class="gtb-row"><span id="gtb-coord"></span></div>',
            '  <div class="gtb-row"><button id="gtb-battlewin">战斗胜利</button><button id="gtb-battleescape">逃跑</button><span id="gtb-battlestate"></span></div>',
            '  <div class="gtb-row"><label><input type="checkbox" id="gtb-god">无敌</label><label><input type="checkbox" id="gtb-noclip">穿墙</label></div>',
            '  <div class="gtb-row"><label><input type="checkbox" id="gtb-noEncounter">不遇敌</label><label><input type="checkbox" id="gtb-alwaysDash">始终冲刺</label></div>',
            '  <div class="gtb-row"><span>移速</span><select id="gtb-speed"><option value="1">原速</option><option value="2">×2</option><option value="3">×3</option></select>',
            '    <span>开关</span><input type="number" id="gtb-swid" style="width:56px"><button id="gtb-swset">开/关</button>',
            '    <span>变量</span><input type="number" id="gtb-varid" style="width:56px"><input type="number" id="gtb-varval" style="width:56px"><button id="gtb-varset">设置</button></div>',
            '  <div class="gtb-row"><span>传送</span><select id="gtb-map" style="max-width:150px"></select>',
            '    <input type="number" id="gtb-x" placeholder="X" style="width:48px"><input type="number" id="gtb-y" placeholder="Y" style="width:48px"><button id="gtb-tp">传送</button></div>',
            '  <div class="gtb-status" id="gtb-status"></div>',
            '</div>'
        ].join('');
        document.body.appendChild(panel);
        statusEl = document.getElementById('gtb-status');

        document.getElementById('gtb-close').onclick = function () { panel.style.display = 'none'; window.__gtboxCheatPanelOpen = false; };
        document.getElementById('gtb-setgold').onclick = function () {
            var v = num('gtb-gold', 0), d = v - $gameParty.gold();
            if (d > 0) $gameParty.gainGold(d); else if (d < 0) $gameParty.loseGold(-d);
            setStatus('金钱 = ' + $gameParty.gold());
        };
        document.getElementById('gtb-addgold').onclick = function () {
            $gameParty.gainGold(1000);
            var g = document.getElementById('gtb-gold');
            if (g) g.value = $gameParty.gold();
            setStatus('金钱 = ' + $gameParty.gold());
        };
        document.getElementById('gtb-recover').onclick = function () {
            $gameParty.members().forEach(function (a) { a.recoverAll(); });
            setStatus('全员已恢复');
        };
        document.getElementById('gtb-full').onclick = function () {
            $gameParty.members().forEach(function (a) {
                if (a.setHp) a.setHp(a.mhp);
                if (a.setMp) a.setMp(a.mmp);
            });
            setStatus('HP/MP 已补满');
        };

        function refreshHave() {
            var type = document.getElementById('gtb-itemtype').value;
            var id = num('gtb-itemid', 0);
            var node = document.getElementById('gtb-itemhave');
            var list = itemData(type);
            if (!node) return;
            if (!id || !list || !list[id]) { node.textContent = ''; return; }
            node.textContent = '现有 ' + $gameParty.numItems(list[id]);
        }
        document.getElementById('gtb-itemtype').onchange = function () { refreshHave(); fillItemOptions(); };
        document.getElementById('gtb-itemid').onchange = refreshHave;
        document.getElementById('gtb-itemadd').onclick = function () {
            var type = document.getElementById('gtb-itemtype').value;
            var id = num('gtb-itemid', 0), count = num('gtb-itemcount', 1);
            var list = itemData(type);
            if (!id || !list || !list[id]) { setStatus('物品 ID 不存在'); return; }
            $gameParty.gainItem(list[id], count);
            refreshHave();
            setStatus('已添加 ' + list[id].name + ' ×' + count);
        };

        function inBattle() {
            return typeof SceneManager !== 'undefined' && SceneManager._scene &&
                   typeof Scene_Battle !== 'undefined' && SceneManager._scene instanceof Scene_Battle;
        }

        document.getElementById('gtb-battlewin').onclick = function () {
            if (!inBattle()) { setStatus('当前不在战斗中'); return; }
            BattleManager.processVictory();
            setStatus('战斗胜利');
        };
        document.getElementById('gtb-battleescape').onclick = function () {
            if (!inBattle()) { setStatus('当前不在战斗中'); return; }
            BattleManager.processEscape();
            setStatus('已逃跑');
        };

        document.getElementById('gtb-skilladd').onclick = function () {
            var id = num('gtb-skillid', 0);
            if (!id || typeof $dataSkills === 'undefined' || !$dataSkills[id]) { setStatus('技能 ID 不存在'); return; }
            $gameParty.members().forEach(function (a) {
                if (a.learnSkill) a.learnSkill(id);
            });
            setStatus('全体学会：' + $dataSkills[id].name);
        };
        ['god', 'noclip', 'noEncounter', 'alwaysDash'].forEach(function (k) {
            var box = document.getElementById('gtb-' + k);
            box.onchange = function () { live[k] = box.checked; persist(); setStatus(k + ' = ' + box.checked); };
        });
        document.getElementById('gtb-speed').onchange = function (e) {
            persist();
            live.speed = parseFloat(e.target.value) || 1;
            setStatus('移速 ×' + live.speed);
        };
        document.getElementById('gtb-swset').onclick = function () {
            var id = num('gtb-swid', 0);
            if (!id || typeof $gameSwitches === 'undefined') return;
            var v = !$gameSwitches.value(id);
            $gameSwitches.setValue(id, v);
            setStatus('开关 ' + id + ' = ' + v);
        };
        document.getElementById('gtb-varset').onclick = function () {
            var id = num('gtb-varid', 0), v = num('gtb-varval', 0);
            if (!id || typeof $gameVariables === 'undefined') return;
            $gameVariables.setValue(id, v);
            setStatus('变量 ' + id + ' = ' + v);
        };
        document.getElementById('gtb-tp').onclick = function () {
            var m = parseInt(document.getElementById('gtb-map').value, 10) || 0, x = num('gtb-x', 0), y = num('gtb-y', 0);
            if (!m) return;
            $gamePlayer.reserveTransfer(m, x, y, 2, 0);
            panel.style.display = 'none';
            setStatus('已传送到 ' + m + ':' + x + ',' + y);
        };

        panel.addEventListener('keydown', function (e) { e.stopPropagation(); });
        refresh();
    }

    function toggle() {
        if (!panel) return;
        var show = panel.style.display === 'none' || !panel.style.display;
        panel.style.display = show ? 'block' : 'none';
        window.__gtboxCheatPanelOpen = !!show;
        if (show) { refresh(); persist(); }
    }

    function bindKeys() {
        document.addEventListener('keydown', function (e) {
            var tag = (e.target && e.target.tagName) || '';
            if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;
            if (matches(e)) { e.preventDefault(); toggle(); }
        }, true);
    }

    function boot() {
        if (typeof document === 'undefined') return;
        build();
        bindKeys();
        setInterval(function () {
            if (panel && panel.style.display === 'block') updateCoord();
        }, 500);
    }

    if (document.body) boot(); else window.addEventListener('load', boot);
})();
""";
}
