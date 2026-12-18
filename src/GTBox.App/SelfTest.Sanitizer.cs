using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// 译文清洗：把本地小模型抄进译文的格式垃圾剥掉（引号包裹 / no_think 尾巴 /
/// 残缺控制码 / 改坏的占位符），并且"宁可不洗也不丢内容"。
/// </summary>
public static partial class SelfTest
{
    private static void TestTranslationSanitizer()
    {
        // ① 外层引号/方括号
        var (t1, c1) = TranslationSanitizer.Sanitize("[\"开始新游戏\"]");
        Check("译文清洗：剥掉 [\"...\"] 外壳", t1 == "开始新游戏" && c1.Count > 0, $"{t1} / {c1.Count} 处");

        var (t1b, _) = TranslationSanitizer.Sanitize("“开始新游戏”");
        Check("译文清洗：剥掉中文引号外壳", t1b == "开始新游戏", t1b);

        // ② 保留正常的引号台词（内部有引号就不剥）
        var line = "他说「走吧」";
        var (t2, _) = TranslationSanitizer.Sanitize(line);
        Check("译文清洗：正常引号台词不动", t2 == line, t2);

        // ③ /no_think 尾巴
        var (t3, c3) = TranslationSanitizer.Sanitize("开始新游戏 /no_think");
        Check("译文清洗：去掉 /no_think 尾巴", t3 == "开始新游戏" && c3.Count > 0, t3);

        // ④ 残缺控制码
        var (t4, c4) = TranslationSanitizer.Sanitize(@"开始\N[1");
        Check("译文清洗：删掉残缺控制码", t4 == "开始" && c4.Count > 0, t4);

        // 注意：\V[2] 是 RM 的合法控制码（变量替换），必须保留；
        //      只有"没带方括号"的 \V 才是模型抄坏的碎片。
        var (t4b, _) = TranslationSanitizer.Sanitize(@"开始\V");
        Check("译文清洗：删掉裸控制码碎片 \\V", t4b == "开始", t4b);

        var keepCode = @"\V[2]开始";
        var (t4c, c4c) = TranslationSanitizer.Sanitize(keepCode);
        Check("译文清洗：合法控制码 \\V[2] 保留", t4c == keepCode && c4c.Count == 0, t4c);

        // ⑤ 改坏的占位符：能修就修，修不了就删；合法的必须保留
        var (t5, c5) = TranslationSanitizer.Sanitize("英雄守着⟦G初⟧");
        Check("译文清洗：改坏的占位符修成 ⟦G1⟧", t5.Contains("⟦G1⟧") && c5.Count > 0, t5);

        var keep = "英雄守护⟦G1⟧";
        var (t5b, c5b) = TranslationSanitizer.Sanitize(keep);
        Check("译文清洗：合法占位符原样保留", t5b == keep && c5b.Count == 0, t5b);

        // ⑥ 解释性前缀
        var (t6, _) = TranslationSanitizer.Sanitize("译文：开始新游戏");
        Check("译文清洗：去掉「译文：」前缀", t6 == "开始新游戏", t6);

        // ⑦ 安全闸：清成空 → 放弃清洗；清成原文 → 放弃清洗
        // 空壳（[""]）不该被"清成空串"：非空输入必须返回非空结果
        var (t7, _) = TranslationSanitizer.Sanitize("[\"\"]");
        Check("译文清洗：非空输入永不返回空串", t7.Length > 0, t7);

        var (t8, c8) = TranslationSanitizer.Sanitize("\"Start\"", "Start");
        Check("译文清洗：清成原文时放弃清洗", t8 == "\"Start\"" && c8.Any(x => x.Contains("放弃")), t8);

        // ⑧ 引号安全闸：成对引号的台词绝不能被弄坏
        var dialogue = "『我仍然梦见营地，』{n}说。『醒来时，我得确认是你的声音。』";
        var (t9, _) = TranslationSanitizer.Sanitize(dialogue);
        Check("译文清洗：成对引号的台词原样保留", t9 == dialogue, t9[..Math.Min(30, t9.Length)]);

        var quoted = "“总算等到你了，”{n}说，但语气里没有温度。”";
        var (t9b, _) = TranslationSanitizer.Sanitize(quoted);
        Check("译文清洗：引号不配平的台词不会被继续弄坏",
            TranslationSanitizer.IsQuoteBalanced(t9b) || t9b == quoted, t9b[..Math.Min(30, t9b.Length)]);

        // ⑨ 标记/脚本数据不洗（资源定义，剥一个字符就可能坏）
        var markup = "<路径 class=\"火焰\" d=\"M\"]";
        var (t10, _) = TranslationSanitizer.Sanitize(markup);
        Check("译文清洗：标记/脚本串不洗", t10 == markup, t10[..Math.Min(24, t10.Length)]);

        // 注意：要的是**字面量 反斜杠+引号**（游戏里被序列化过的资源串就是这个形态）
        var escaped = "[, 有一封纸质信件：婚礼在三天后, \\\"大家都被邀请了,\\\"]";
        var (t11, _) = TranslationSanitizer.Sanitize(escaped);
        Check("译文清洗：含转义引号的拼接串不洗", t11 == escaped, "保持不变");

        // ⑩ 残留数组碎片（半边）能剥掉
        var (t12, c12) = TranslationSanitizer.Sanitize("[\"开始新游戏\"");
        Check("译文清洗：剥掉半边数组开头碎片",
            t12 == "开始新游戏" || t12 == "\"开始新游戏\"", t12);

        // ⑪ LooksDirty 判得出来、干净串不误报
        Check("译文清洗：LooksDirty 能认出脏串",
            TranslationSanitizer.LooksDirty("[\"x\"]") &&
            TranslationSanitizer.LooksDirty("x /no_think") &&
            TranslationSanitizer.LooksDirty(@"x\N[1"),
            "ok");
        Check("译文清洗：LooksDirty 不误报干净串",
            !TranslationSanitizer.LooksDirty("开始新游戏") &&
            !TranslationSanitizer.LooksDirty("英雄守护⟦G1⟧") &&
            !TranslationSanitizer.LooksDirty("他说「走吧」"),
            "ok");
    }
}
