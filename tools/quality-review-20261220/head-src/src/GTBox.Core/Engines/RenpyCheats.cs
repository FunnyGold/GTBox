using System.IO;
using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Ren'Py 作弊：往 <c>game\gtbox_cheats.rpy</c> 放一个脚本（Ren'Py 启动时会自动加载 game 下所有 .rpy）。
/// 面板 F8 呼出，开控制台（Shift+O）后可直接改 store 变量 —— 不需要 DLL 注入。
///
/// 与 RGSS 那条同一思路：**改的是脚本文件**，所以装/卸后要重启游戏才生效；
/// 卸载 = 删掉这一个文件，不改动游戏原有内容。
/// </summary>
public static class RenpyCheats
{
    public const string FileName = "gtbox_cheats.rpy";

    public static bool Supports(GameEntry g) => string.Equals(g.EngineId, "renpy", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ren'Py 的脚本目录：&lt;游戏&gt;\game（有的打包版本在根目录同名 game 下）。</summary>
    public static string? GameDir(GameEntry g)
    {
        foreach (var root in new[] { g.RootDir, Path.GetDirectoryName(g.ExePath) ?? "" })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var dir = Path.Combine(root, "game");
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    public static string? ScriptPath(GameEntry g)
    {
        var dir = GameDir(g);
        return dir is null ? null : Path.Combine(dir, FileName);
    }

    public static bool IsInstalled(GameEntry g)
    {
        var p = ScriptPath(g);
        return p is not null && File.Exists(p);
    }

    public static (bool ok, string message) Install(GameEntry g)
    {
        var dir = GameDir(g);
        if (dir is null) return (false, "这个目录里没找到 Ren'Py 的 game 文件夹");
        var path = Path.Combine(dir, FileName);
        try
        {
            File.WriteAllText(path, Script, new UTF8Encoding(false));
            return (true, "已写入 " + path + "（重启游戏后按 F8 呼出面板）");
        }
        catch (Exception ex) { return (false, "写入失败：" + ex.Message); }
    }

    public static (bool ok, string message) Uninstall(GameEntry g)
    {
        var path = ScriptPath(g);
        if (path is null) return (false, "没找到 game 文件夹");
        try
        {
            var removed = new List<string>();
            // 关键：Ren'Py 启动时会把 .rpy 编译成 .rpyc。只删 .rpy 的话，.rpyc 还在，
            // 下次启动 Ren'Py 仍然会加载它 —— 作弊等于没卸掉。所以两个都要删。
            foreach (var p in new[] { path, Path.ChangeExtension(path, ".rpyc") })
            {
                if (!File.Exists(p)) continue;
                File.Delete(p);
                removed.Add(Path.GetFileName(p));
            }
            return (true, removed.Count == 0 ? "本来就没装" : "已删除 " + string.Join("、", removed));
        }
        catch (Exception ex) { return (false, "删除失败：" + ex.Message); }
    }

    /// <summary>
    /// 面板内容：F8 开关 + 快进开关 + store 变量只读浏览（方便找到要改的变量名）
    /// + 打开 Ren'Py 控制台（Shift+O，然后在里面直接写 store.变量 = 值）。
    /// 只使用 Ren'Py 稳定 API，尽量降低把游戏弄崩的风险。
    /// </summary>
    private const string Script = """
# GTBox 作弊面板（单机自用）。卸载方法：删掉这个文件即可，不改动游戏原有脚本。
init -1000 python:
    config.console = True

default gtbox_var_name = ""
default gtbox_var_value = ""

init python:
    config.keymap['toggle_gtbox_cheats'] = ['K_F8']
    config.underlay.append(renpy.Keymap(toggle_gtbox_cheats=ToggleScreen("gtbox_cheats")))

init python:
    def _gtbox_simple_vars(limit=400):
        # 列出 store 里的基础类型变量，用来找要改哪个变量名
        out = []
        try:
            for k, v in vars(store).items():
                if k.startswith('_') or k.startswith('gtbox_'):
                    continue
                if isinstance(v, bool) or isinstance(v, str):
                    out.append((k, repr(v)[:40]))
                elif isinstance(v, (int, float)):
                    out.append((k, repr(v)))
                if len(out) >= limit:
                    break
        except Exception:
            pass
        out.sort()
        return out

    def _gtbox_apply_var():
        # 把 store 里**已有**的变量按原类型改写；名字不存在就不动，避免手滑新建变量
        name = (getattr(store, 'gtbox_var_name', '') or '').strip()
        raw = (getattr(store, 'gtbox_var_value', '') or '').strip()
        if not name:
            return 'empty'
        if not hasattr(store, name):
            return 'no-such-var'
        cur = getattr(store, name)
        try:
            if isinstance(cur, bool):
                v = raw.lower() in ('1', 'true', 'yes', 'on')
            elif isinstance(cur, int):
                v = int(float(raw))
            elif isinstance(cur, float):
                v = float(raw)
            else:
                v = raw
            setattr(store, name, v)
            return 'ok'
        except Exception:
            return 'convert-failed'

    def _gtbox_selftest():
        # 环境变量 GTBOX_CHEAT_SELFTEST 触发：验证"改写真的生效"，结果写进存档目录 json
        try:
            import os, json
            if not os.environ.get('GTBOX_CHEAT_SELFTEST'):
                return
            store.gtbox_selftest_var = 7
            store.gtbox_var_name = 'gtbox_selftest_var'
            store.gtbox_var_value = '42'
            r = _gtbox_apply_var()
            ok = (getattr(store, 'gtbox_selftest_var', None) == 42)
            out = os.path.join(config.savedir, 'gtbox_cheat_selftest.json')
            with open(out, 'w', encoding='utf-8') as f:
                json.dump({'ok': ok, 'result': r,
                           'value': getattr(store, 'gtbox_selftest_var', None)}, f)
        except Exception:
            pass

init 999 python:
    _gtbox_selftest()

screen gtbox_cheats():
    zorder 200
    frame:
        align (0.5, 0.02)
        padding (18, 14)
        vbox:
            spacing 8
            text "GTBox 作弊面板" size 22 bold True
            hbox:
                spacing 10
                textbutton "快进 ON" action SetField(config, "skipping", "fast")
                textbutton "快进 OFF" action SetField(config, "skipping", None)
                textbutton "关闭 (F8)" action Hide("gtbox_cheats")
            hbox:
                spacing 6
                text "变量" size 16
                input value VariableInputValue("gtbox_var_name") length 40
                text "值" size 16
                input value VariableInputValue("gtbox_var_value") length 24
                textbutton "写入" action Function(_gtbox_apply_var)
            text "只能改 store 里已存在的变量（按原类型转换）；名字写错不会新建" size 16
            text "控制台：Shift + O 打开，也可在里面写 store.变量名 = 值" size 16
            text "下面是 store 变量（只读，用来查名字）" size 16
            viewport:
                scrollbars "vertical"
                mousewheel True
                xsize 620
                ysize 300
                vbox:
                    spacing 2
                    for _gtbox_k, _gtbox_v in _gtbox_simple_vars():
                        text "[_gtbox_k] = [_gtbox_v]" size 15
""";
}
