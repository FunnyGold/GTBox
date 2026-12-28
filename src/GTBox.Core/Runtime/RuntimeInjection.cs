using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Runtime;

/// <summary>
/// 运行时翻译注入脚本：把词典塞进页面，替换文本节点（保留原始文本，可随时关掉翻译）。
/// 只动 DOM 文本，不碰 class/属性/事件，所以不会像回写那样把控件翻坏。
/// 匹配顺序与 C# 侧 RuntimeDictionary 一致：整条 → 逐句（保留分隔符）→ 中文包含替换。
/// </summary>
public static class RuntimeInjection
{
    /// <summary>生成注入脚本（含归一化词典 + 原始键词典 + M1 动态模板规则）。</summary>
    public static string BuildScript(RuntimeDictionary dict, bool enginePatch = false)
        => BuildScript(dict.ToJson(), dict.ToJsonRaw(), enginePatch, dict.ToJsonTemplates());

    public static string BuildScript(string dictionaryJson, string rawJson = "{}", bool enginePatch = false, string templatesJson = "[]") => $$"""
(() => {
  const raw = {{dictionaryJson}};
  const rawDict = {{rawJson}};
  const rawTemplates = {{(string.IsNullOrWhiteSpace(templatesJson) ? "[]" : templatesJson)}};
  const enginePatch = {{(enginePatch ? "true" : "false")}};

  // —— G7：MV/MZ 运行时字体 fallback ——
  // 主字体保留在最前；中文/生僻/emoji 缺字时回退到系统字体；原字体不变时结果幂等。
  const gtboxCjkFallback = '"Microsoft YaHei", "Noto Sans SC", "SimSun", "Segoe UI Emoji", sans-serif';
  const gtboxGenericFamilies = new Set(['serif','sans-serif','monospace','cursive','fantasy','system-ui','ui-serif','ui-sans-serif','ui-monospace','emoji','math','fangsong']);
  const withCjkFallback = (font) => {
    const s = String(font == null ? '' : font).trim();
    if (!s) return gtboxCjkFallback;
    if (/Microsoft YaHei|Noto Sans SC|GTBoxFallback/i.test(s)) return s;
    const head = [], tail = [];
    for (const rawPart of s.split(',')) {
      const part = rawPart.trim();
      if (!part) continue;
      (gtboxGenericFamilies.has(part.toLowerCase()) ? tail : head).push(part);
    }
    return head.concat(['"Microsoft YaHei"', '"Noto Sans SC"', '"SimSun"', '"Segoe UI Emoji"'], tail.length ? tail : ['sans-serif']).join(', ');
  };
  // —— G7：DOM / Canvas 运行时字体 fallback ——
  // 仅对我们实际翻译过的节点/绘制调用追加回退链；禁用/dispose 时还原，绝不全局覆盖游戏样式。
  const fontFallbackOrig = new WeakMap();
  const fontFallbackTouched = new Set();
  const applyFontFallback = (el) => {
    if (!el || el.nodeType !== 1) return;
    try {
      if (!el.style || typeof getComputedStyle !== 'function') return;
      if (!fontFallbackOrig.has(el)) fontFallbackOrig.set(el, el.style.fontFamily || '');
      const cs = getComputedStyle(el);
      const next = withCjkFallback((cs && cs.fontFamily) || el.style.fontFamily || '');
      if (el.style.fontFamily !== next) el.style.fontFamily = next;
      try { el.setAttribute('data-gtbox-fontfallback', '1'); } catch (e) { }
      fontFallbackTouched.add(el);
      stats.domFontFallbackApplied = (stats.domFontFallbackApplied || 0) + 1;
      stats.fontFallbackInstalled = true;
    } catch (e) { }
  };
  const restoreFontFallback = () => {
    try {
      for (const el of Array.from(fontFallbackTouched)) {
        try {
          if (fontFallbackOrig.has(el)) el.style.fontFamily = fontFallbackOrig.get(el) || '';
          try { el.removeAttribute('data-gtbox-fontfallback'); } catch (e) { }
        } catch (e) { }
        fontFallbackTouched.delete(el);
        fontFallbackOrig.delete(el);
      }
    } catch (e) { }
  };

  // —— P0-3：重新注入不是 already no-op ——
  // 先拆除上一次安装（观察器、定时器、引擎原型补丁），再装新词典/新补丁。
  // 旧版本没有 __gtboxDispose：只在确实存在补丁标记时做最小还原，避免半状态卡死。
  const restoreStaleEngine = () => {
    try {
      const WB = window.Window_Base;
      if (WB && WB.__gtboxPatched) {
        const p = WB.prototype;
        if (p.__gtboxOrigDraw) p.drawText = p.__gtboxOrigDraw;
        if (p.__gtboxOrigEx) p.drawTextEx = p.__gtboxOrigEx;
        if (p.__gtboxOrigStandardFontFace) p.standardFontFace = p.__gtboxOrigStandardFontFace;
        WB.__gtboxPatched = false;
      }
      const GS = window.Game_System;
      if (GS && GS.__gtboxFontPatched) {
        const gp = GS.prototype;
        if (gp.__gtboxOrigMainFontFace) gp.mainFontFace = gp.__gtboxOrigMainFontFace;
        GS.__gtboxFontPatched = false;
      }
      const BM = window.Bitmap;
      if (BM && BM.__gtboxPatched) {
        if (BM.prototype.__gtboxOrigDraw) BM.prototype.drawText = BM.prototype.__gtboxOrigDraw;
        BM.__gtboxPatched = false;
      }
      const WM = window.Window_Message;
      if (WM && WM.__gtboxMsgPatched) {
        if (WM.prototype.__gtboxOrigStartMessage) WM.prototype.startMessage = WM.prototype.__gtboxOrigStartMessage;
        WM.__gtboxMsgPatched = false;
      }
    } catch (e) { }
  };
  if (typeof window.__gtboxDispose === 'function') {
    try { window.__gtboxDispose(); } catch (e) { }
  } else if (window.__gtbox) {
    restoreStaleEngine();
  }
  // M2：旧版本/半状态若遗留 Canvas2D 原型 hook（没有 dispose 可调用），按原型上的 ownership 标记还原。
  // 正常重新注入会先走 __gtboxDispose 恢复并清除标记，这里就什么都不做。
  const restoreStaleCanvas = () => {
    try {
      const restoreProto = (proto) => {
        if (!proto || !proto.__gtboxCanvasPatched) return;
        const state = proto.__gtboxCanvasState;
        if (state && state.originals && state.wrappers) {
          for (const name of ['fillText', 'strokeText', 'measureText']) {
            if (typeof state.originals[name] === 'function' && proto[name] === state.wrappers[name]) proto[name] = state.originals[name];
          }
        }
        try { delete proto.__gtboxCanvasState; delete proto.__gtboxCanvasPatched; } catch (e) { }
        if (proto.__gtboxCanvasPatched) { try { proto.__gtboxCanvasPatched = false; } catch (e) { } }
      };
      if (typeof CanvasRenderingContext2D !== 'undefined' && CanvasRenderingContext2D) restoreProto(CanvasRenderingContext2D.prototype);
      if (typeof OffscreenCanvasRenderingContext2D !== 'undefined' && OffscreenCanvasRenderingContext2D) restoreProto(OffscreenCanvasRenderingContext2D.prototype);
    } catch (e) { }
  };
  restoreStaleCanvas();

  const norm = (s) => {
    if (s == null) return '';
    let t = String(s);
    if (t.normalize) t = t.normalize('NFKC');
    return t.replace(/\s+/g, ' ').trim();
  };
  const dict = Object.create(null);
  for (const k of Object.keys(raw)) {
    const n = norm(k);
    if (n && dict[n] === undefined) dict[n] = raw[k];
  }

  // installed 只有整个脚本装完才置 true；主机以该回执（而不是日志/引擎名）判断注入成功。
  const stats = window.__gtbox = {
    hits: 0, sentenceHits: 0, subHits: 0, attrHits: 0, uiHits: 0, decoratedHits: 0, fragmentHits: 0, fragmentWords: 0, compositeHits: 0, templateHits: 0, templateMisses: 0, looked: 0, misses: 0, enNodes: 0, enHits: 0, enabled: true, nodes: 0, enginePatched: false,
    canvasHits: 0, canvasMisses: 0, canvasCalls: 0, canvasFillHits: 0, canvasStrokeHits: 0, canvasMeasureHits: 0, canvasHookInstalled: false,
    fontFallbackInstalled: false, fontFallbackCalls: 0, domFontFallbackApplied: 0, canvasFontFallbackCalls: 0,
    installed: false, enginePatchRequested: enginePatch, scriptVersion: 'p0-3'
  };
const orig = new WeakMap();
// 我们最近写入的译文值：只有节点当前值仍等于它才归我们所有；外部换成新原文时先释放缓存，绝不拿旧译文覆盖新内容。
const translatedOwned = new WeakMap();
  let domObserver = null;
  let catchTimer = null;
  let domTimer = null;
  let engineTimer = null;
  let engineTries = 0;
  let disposeCanvasHook = null;

  // 拆除入口：清观察器/定时器/引擎补丁并移除全局，供下一次注入或人工停用。
  window.__gtboxDispose = () => {
    try { if (domObserver) domObserver.disconnect(); } catch (e) { }
    try { if (catchTimer !== null) clearInterval(catchTimer); } catch (e) { }
    try { if (domTimer !== null) clearInterval(domTimer); } catch (e) { }
    try { if (engineTimer !== null) clearInterval(engineTimer); } catch (e) { }
    try { if (disposeCanvasHook) disposeCanvasHook(); } catch (e) { }
    domObserver = null; catchTimer = null; domTimer = null; engineTimer = null;
    try { if (typeHost) typeHost.remove(); } catch (e) { }
    typeHost = null; typeBox = null; typeKey = '';
    restoreFontFallback();
    // 先把 DOM 文本/属性还原成原文，新脚本才能用新词典重新翻译（否则旧译文不是词典键，会留在页面上）。
    stats.enabled = false;
    try { if (document.body) { walk(document.body); walkAttrs(document.body); } } catch (e) { }
    restoreStaleEngine();
    stats.enginePatched = false;
    stats.installed = false;
    try {
      delete window.__gtbox;
      delete window.__gtboxStats;
      delete window.__gtboxSetEnabled;
      delete window.__gtboxDict;
      delete window.__gtboxNorm;
      delete window.__gtboxDispose;
    } catch (e) { }
  };

  // —— 引擎自带 UI 标签（SugarCube 等），词典里没有时兜底 ——
  const uiDict = {
    'story': '故事', 'saves': '存档', 'settings': '设置', 'restart': '重新开始', 'share': '分享', 'menu': '菜单',
    'save': '保存', 'load': '读取', 'delete': '删除', 'yes': '是', 'no': '否', 'ok': '确定', 'cancel': '取消',
    'close': '关闭', 'back': '返回', 'next': '下一页', 'previous': '上一页', 'history': '历史', 'jump': '跳转',
    'autosave': '自动存档', 'quick save': '快速存档', 'quick load': '快速读取', 'save to disk': '保存到磁盘',
    'delete all': '全部删除', 'yes, delete': '是，删除', 'volume': '音量', 'mute': '静音', 'autoplay': '自动播放',
    'speed': '速度', 'text speed': '文字速度', 'transition': '转场', 'language': '语言', 'about': '关于',
    'credits': '制作名单', 'new game': '新游戏', 'load game': '读取游戏', 'continue': '继续', 'quit': '退出',
    'exit': '退出', 'apply': '应用', 'reset': '重置', 'default': '默认', 'export': '导出', 'import': '导入',
    'fullscreen': '全屏', 'windowed': '窗口', 'overwrite': '覆盖', 'untitled': '未命名'
  };

  // 大小写/尾部标点不同也能命中（弱匹配）
  const weakDict = Object.create(null);
  for (const k of Object.keys(dict)) {
    const w = k.toLowerCase().replace(/[\s:：!！?？.。,，]+$/, '');
    if (w && weakDict[w] === undefined) weakDict[w] = dict[k];
  }

  // —— 中文键索引（首字 → 键，长键优先），用于"页面把一句话拆成多个节点"时的包含替换 ——
  const hasCjk = (s) => /[\u3400-\u9fff]/.test(s);

  // —— M3：运行时漏译可观测诊断（只在整句/弱/规则/模板/逐句/CJK/片段/装饰全部未命中且像可见英文文案时记录）——
  // 边界：只记录运行时实际走到的 DOM 文本、title/aria-label/placeholder/alt 与 Canvas2D fill/stroke/measure 入参；
  // 隐藏/未渲染节点、图片/WebGL/Canvas 纹理里的文字不在此列；topMisses 是有界样本，不代表游戏全部英文。
  const MAX_MISS_INPUT = 240;      // 超过 240 字符的整段文本不记（避免长文撑爆 stats）
  const MAX_MISS_TEXT = 160;       // 单条样本显示上限
  const MAX_MISS_KEYS = 200;       // 内部去重表上限：满后只累加 missTotal，不再收新样本
  const MAX_TOP_MISSES = 50;       // stats 回执/导出报告最多带出的样本数
  const MAX_MISS_SOURCES = 8;      // 同一文本最多保留的来源数
  const missMap = new Map();       // key=归一化小写原文 -> { text, count, source, sources, firstSeq }
  let missSeq = 0;
  const missCandidate = (raw) => {
    if (typeof raw !== 'string') return null;
    const t = raw.replace(/\s+/g, ' ').trim();
    if (!t || t.length > MAX_MISS_INPUT) return null;
    if (hasCjk(t)) return null;                                      // 已含中文（半译/中文界面）不算英文漏译
    if (!/[A-Za-z]{2,}/.test(t)) return null;                        // 排除纯数字/纯标点/单字母/纯符号
    if (/^(?:https?:\/\/|www\.)\S+$/i.test(t)) return null;          // 纯 URL
    if (/^[^\s@]+@[^\s@]+\.[A-Za-z]{2,}$/.test(t)) return null;      // 纯邮箱
    if (/^[A-Za-z_$][\w$]*(?:\.[A-Za-z_$][\w$]*)+$/.test(t)) return null; // a.b.c 技术路径/键
    if (/^[a-z0-9]+(?:[_-][a-zA-Z0-9]+)+$/.test(t)) return null;     // snake_case / kebab-case 技术键
    if (/^[a-z]+[A-Z][A-Za-z0-9]*$/.test(t)) return null;            // camelCase 技术键
    if (/^[\[{<]/.test(t) && /[\]}>]$/.test(t)) return null;         // JSON/标签样式片段
    return t;
  };
  const recordMiss = (raw, source) => {
    try {
      const t = missCandidate(raw);
      if (t === null) return;
      stats.missTotal = (stats.missTotal || 0) + 1;
      const key = t.toLowerCase(); // 仅大小写不同视为同一条文案，避免样本表被重复条目占满
      const e = missMap.get(key);
      if (e) {
        e.count++;
        if (source && e.sources.indexOf(source) < 0 && e.sources.length < MAX_MISS_SOURCES) e.sources.push(source);
        return;
      }
      if (missMap.size >= MAX_MISS_KEYS) return; // 有界：只累计 missTotal，不无限增长
      const src = source || 'dom-text';
      missMap.set(key, {
        text: t.length > MAX_MISS_TEXT ? t.slice(0, MAX_MISS_TEXT - 1) + '…' : t,
        count: 1, source: src, sources: [src], firstSeq: ++missSeq
      });
    } catch (e) { }
  };
  const topMisses = () => Array.from(missMap.values())
    .sort((a, b) => (b.count - a.count) || (a.firstSeq - b.firstSeq))
    .slice(0, MAX_TOP_MISSES)
    .map((e) => ({ text: e.text, count: e.count, source: e.source, sources: e.sources.slice() }));
  const cjkKeys = Object.create(null);
  for (const k of Object.keys(rawDict)) {
    if (k.length < 2 || k.length > 120) continue;
    if (/\s/.test(k) || !hasCjk(k)) continue;
    (cjkKeys[k[0]] || (cjkKeys[k[0]] = [])).push(k);
  }
  for (const k in cjkKeys) cjkKeys[k].sort((a, b) => b.length - a.length);

  const sentenceParts = (s) => {
    const out = [];
    let start = 0, i = 0;
    while (i < s.length) {
      const c = s[i];
      if (c === '。' || c === '！' || c === '？' || c === '.' || c === '!' || c === '?') {
        let end = i + 1;
        // 句末空白（含源文本里的换行/缩进）归到分隔符：句内换行不再把一句话拆碎，句间换行原样保留。
        while (end < s.length && /\s/.test(s[end])) end++;
        out.push([s.slice(start, i + 1), s.slice(i + 1, end)]);
        start = end; i = end; continue;
      }
      i++;
    }
    if (start < s.length) out.push([s.slice(start), '']);
    return out;
  };

  const bySentences = (t) => {
    const parts = sentenceParts(t);
    if (parts.length <= 1 && !/[\r\n]/.test(t)) return null;
    let out = '', changed = false;
    for (const [p, sep] of parts) {
      const h = dict[norm(p)];
      if (h !== undefined) {
        out += h; changed = true;
        out += /[。！？，、；：）」』]$/.test(h) ? sep.replace(/^[ \t]+/, '') : sep;
      } else if (/[\r\n]/.test(p)) {
        // 无标点/句内换行没命中整句时逐行回退；未命中的换行原样保留。
        let lineOut = '', lineChanged = false;
        for (const seg of p.split(/(\r?\n)/)) {
          const lh = dict[norm(seg)];
          if (lh !== undefined) { lineOut += lh; lineChanged = true; } else lineOut += seg;
        }
        out += lineOut + sep; changed = changed || lineChanged;
      } else { out += p + sep; }
    }
    return changed ? out : null;
  };

  const bySubstring = (t) => {
    if (!hasCjk(t)) return null;
    let out = '', changed = false, i = 0;
    while (i < t.length) {
      const ks = cjkKeys[t[i]];
      let matched = null;
      if (ks) {
        for (const k of ks) {
          if (i + k.length <= t.length && t.startsWith(k, i)) { matched = k; break; }
        }
      }
      if (matched !== null) { out += rawDict[matched]; i += matched.length; changed = true; }
      else { out += t[i]; i++; }
    }
    return changed ? out : null;
  };

  // R110：前导装饰符号（目标箭头/圆点/勾选）不参与词典键，命中后保留符号。
  const LEAD_DECOR = /^[▶▸▹►▻•●○◆◇◦✓✔☑▪▫■□★☆✦➤➜➔→⇒»›]+[ \t\u00a0]*/;
  // R110：HUD/短标签组合兜底专用小表（只在整句/逐句都未命中时按 token 使用；不覆盖正常整句译文）。
  const hudWords = {
    mon: '周一', monday: '星期一', tue: '周二', tuesday: '星期二', wed: '周三', wednesday: '星期三',
    thu: '周四', thursday: '星期四', fri: '周五', friday: '星期五', sat: '周六', saturday: '星期六', sun: '周日', sunday: '星期日',
    spring: '春季', summer: '夏季', autumn: '秋季', fall: '秋季', winter: '冬季',
    feed: '饲料', water: '水量', bag: '背包', journal: '日志', pick: '镐', stash: '储藏'
  };
  const lookupWord = (word) => {
    if (!word || word.length < 2) return null;
    const low = word.toLowerCase();
    if (hudWords[low] !== undefined) return hudWords[low];
    const forms = [word, low, low.charAt(0).toUpperCase() + low.slice(1), low.toUpperCase()];
    for (const f of forms) {
      const k = norm(f);
      if (!k) continue;
      const lk = k.toLowerCase();
      if (dict[k] !== undefined) return dict[k];
      if (weakDict[lk] !== undefined) return weakDict[lk];
      if (uiDict[lk] !== undefined) return uiDict[lk];
    }
    return null;
  };
  // R113/M1：动态模板规则（Original/Translated 用 ⟦n⟧；锚定匹配、捕获值仅查词一次，占位不残留）。
  const escapeTemplateRegex = (s) => String(s).replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const templateRules = [];
  const templateCache = new Map();
  const MAX_TEMPLATE_ATTEMPTS = 300;
  const MAX_TEMPLATE_CAPTURE = 120;
  if (Array.isArray(rawTemplates)) {
    for (const item of rawTemplates) {
      try {
        if (!item || typeof item.original !== 'string' || typeof item.translated !== 'string') continue;
        const orig = norm(item.original);
        const trans = String(item.translated).trim();
        if (!orig || !trans || orig.length > 1200 || trans.length > 1200) continue;
        const oms = Array.from(orig.matchAll(/⟦(\d+)⟧/g));
        if (oms.length < 1 || oms.length > 8) continue;
        const os = new Set();
        let validOrig = true;
        for (const om of oms) {
          const idx = Number(om[1]);
          if (!Number.isInteger(idx) || idx < 0 || idx >= oms.length || os.has(idx)) { validOrig = false; break; }
          os.add(idx);
        }
        if (!validOrig || os.size !== oms.length) continue;
        const tms = Array.from(trans.matchAll(/⟦(\d+)⟧/g));
        if (tms.length !== oms.length) continue;
        const ts = new Set();
        let validTrans = true;
        for (const tm of tms) {
          const idx = Number(tm[1]);
          if (!os.has(idx) || ts.has(idx)) { validTrans = false; break; }
          ts.add(idx);
        }
        if (!validTrans || ts.size !== os.size) continue;
        if (/[⟦⟧]/.test(orig.replace(/⟦(\d+)⟧/g, '')) || /[⟦⟧]/.test(trans.replace(/⟦(\d+)⟧/g, ''))) continue;
        let re = '^';
        let last = 0;
        let groupNo = 1;
        let literalLength = 0;
        const captureGroup = Object.create(null);
        for (let omIdx = 0; omIdx < oms.length; omIdx++) {
          const om = oms[omIdx];
          const literal = orig.slice(last, om.index);
          re += escapeTemplateRegex(literal).replace(/ /g, '\\s+');
          literalLength += literal.replace(/\s+/g, '').length;
          captureGroup[Number(om[1])] = groupNo++;
          // R118b：后紧邻下一占位（中间无任何 literal）时当前占位必须非空，避免相邻⟦1⟧⟦2⟧把 "1" 全给可选尾洞；
          // 最后一个/普通占位仍允许空捕获（HUD 末尾可选 ${u} 为空）。上限≤120 防跨句贪吞。
          const nextPos = omIdx + 1 < oms.length ? oms[omIdx + 1].index : orig.length;
          const nextLiteralLen = nextPos - (om.index + om[0].length);
          const minCapture = (omIdx + 1 < oms.length && nextLiteralLen === 0) ? 1 : 0;
          re += '(.{' + minCapture + ',' + MAX_TEMPLATE_CAPTURE + '}?)';
          last = om.index + om[0].length;
        }
        re += escapeTemplateRegex(orig.slice(last)).replace(/ /g, '\\s+') + '$';
        templateRules.push({ rx: new RegExp(re, 'i'), trans, captureGroup, literalLength, holes: oms.length, origLength: orig.length });
      } catch (e) { }
    }
    templateRules.sort((a, b) => (b.literalLength - a.literalLength) || (a.holes - b.holes) || (b.origLength - a.origLength));
  }
  // R118：有界直接翻译（整句词典→弱词典→结尾标点弱匹配→单词词形→嵌套模板）。
  // 只供捕获回填/保守复合段使用：不调用 translateText，不进入 R110 片段兜底/DOM，不增加 templateHits。
  const MAX_TEMPLATE_DEPTH = 3;
  const templateActive = new Set();
  // R119：模板捕获的“名称 ×数量”列表（例如 Seeds: ⟦0⟧ 捕获 Turnip ×6, Potato ×4）。
  // 形状严格：整体按 ", " 分段，每段必须完全匹配 ^(.+?)\s*×\s*(\d+)$；名称只走直接词典/词形/有界模板，
  // 任一名未命中或未变化则整值放弃（返回 null），不把普通句子/英文逗号句误当列表。
  const translateNameQuantityList = (text, depth) => {
    if (!text || !text.includes('×') || (depth || 0) > MAX_TEMPLATE_DEPTH) return null;
    const pieces = text.includes(', ') ? text.split(', ') : [text];
    const out = [];
    for (const piece of pieces) {
      const m = /^(.+?)\s*×\s*(\d+)$/.exec(piece.trim());
      if (!m) return null;
      const name = m[1].trim();
      if (!name || !/[A-Za-z]{2,}/.test(name)) return null;
      const nh = translateDirectOrTemplate(name, (depth || 0) + 1);
      if (nh === null || nh === name) return null;
      out.push(nh + ' ×' + m[2]);
    }
    return out.length > 0 ? out.join(', ') : null;
  };
  const translateDirectOrTemplate = (text, depth) => {
    if (!text || !text.trim()) return null;
    const sk = norm(text);
    if (!sk) return null;
    if (text.includes('×')) {
      const listHit = translateNameQuantityList(text, depth || 0);
      if (listHit !== null) return listHit;
    }
    const skLow = sk.toLowerCase();
    const titleWords = sk.split(' ').map(w => w ? w.charAt(0).toUpperCase() + w.slice(1).toLowerCase() : w).join(' ');
    const caseForms = [sk, skLow, sk.charAt(0).toUpperCase() + sk.slice(1).toLowerCase(), sk.toUpperCase(), titleWords];
    for (const form of caseForms) {
      const direct = dict[form];
      if (direct !== undefined) return direct;
      const weak = weakDict[form.toLowerCase()];
      if (weak !== undefined) return weak;
    }
    const trimmedWeak = skLow.replace(/[\s:：!！?？.。,，]+$/, '');
    if (trimmedWeak !== skLow && weakDict[trimmedWeak] !== undefined) return weakDict[trimmedWeak];
    const lv = lookupWord(text);
    if (lv !== null) return lv;
    if ((depth || 0) < MAX_TEMPLATE_DEPTH && templateRules.length && sk.length <= 1200) {
      const nested = matchTemplate(sk, (depth || 0) + 1);
      if (nested !== null) return nested;
    }
    return null;
  };
  // 捕获值回填优先：直接整句/弱词典/单词一次，再尝试嵌套模板（深度受限、活动栈防循环、独立缓存）。
  const translateCaptureValue = (val, depth) => {
    if (!val || !/[A-Za-z]{2,}/.test(val) || /[\u3400-\u9fff]/.test(val)) return val;
    const hit = translateDirectOrTemplate(val, depth || 0);
    return hit !== null && hit !== val ? hit : val;
  };
  const matchTemplate = (key, depth = 0) => {
    if (!key || !templateRules.length || depth > MAX_TEMPLATE_DEPTH) return null;
    const cacheKey = depth + '|' + key;
    if (templateCache.has(cacheKey)) return templateCache.get(cacheKey);
    if (templateActive.has(key)) return null;
    let result = null;
    templateActive.add(key);
    try {
      if (key.length <= 1200) {
        let attempts = 0;
        for (const rule of templateRules) {
          if (++attempts > MAX_TEMPLATE_ATTEMPTS) break;
          const m = rule.rx.exec(key);
          if (!m) continue;
          result = rule.trans.replace(/⟦(\d+)⟧/g, (all, d) => {
            const gi = rule.captureGroup[Number(d)];
            if (gi === undefined) return all;
            const val = m[gi];
            if (val === undefined) return all;
            return translateCaptureValue(val, depth);
          });
          break;
        }
      }
    } finally {
      templateActive.delete(key);
    }
    if (templateCache.size >= 500) templateCache.clear();
    templateCache.set(cacheKey, result);
    return result;
  };
  // R118：保守复合分段（仅 ` · `）。整句/模板/逐句/CJK都未命中后、R110片段兜底前调用。
  // 每段只用直接整句/弱词典/单词/有界模板；所有含>=2字母的实质段都必须有译文，纯数字/符号/单字母保持；
  // 至少一段实际变化才采用；任何未知实质段→整段复合放弃（返回null）。保留分隔符样式及外层空白。
  const compositeCache = new Map();
  const MAX_COMPOSITE_SEGMENTS = 8;
  const translateCompositeSegments = (t) => {
    if (!t || t.length > 1200) return null;
    const rawTrim = t.trim();
    if (rawTrim.length < 5 || !/[A-Za-z]{2,}/.test(rawTrim) || !rawTrim.includes(' · ')) return null;
    if (compositeCache.has(rawTrim)) return compositeCache.get(rawTrim);
    let result = null;
    try {
      const parts = rawTrim.split(/(\s+·\s+)/);
      const segCount = (parts.length + 1) / 2;
      if (parts.length >= 3 && parts.length % 2 === 1 && segCount >= 2 && segCount <= MAX_COMPOSITE_SEGMENTS) {
        let ok = true;
        let changed = false;
        for (let i = 0; i < parts.length; i += 2) {
          const seg = parts[i].trim();
          if (!seg) { ok = false; break; }
          // 纯数字/符号/单字母等无需翻译的段保持原样（不参与 unknown 判定）。
          if (!/[A-Za-z]{2,}/.test(seg)) { parts[i] = seg; continue; }
          const hit = translateDirectOrTemplate(seg, 0);
          if (hit === null) { ok = false; break; }
          if (hit !== seg) changed = true;
          parts[i] = hit;
        }
        if (ok && changed) result = parts.join('').trim();
      }
    } catch (e) { result = null; }
    if (compositeCache.size >= 500) compositeCache.clear();
    compositeCache.set(rawTrim, result);
    return result;
  };
  // 只在整句/弱/逐句/中文子串都失败后使用；仅替换有译文的拉丁片段，数字/标点/未知词保持。
  // 保守门槛：非 HUD 结构文本必须所有有效词均命中；带数字/分隔符的 HUD 至少 75% 有效词命中才采用，防止整句乱译。
  const translateFragments = (t) => {
    if (!t || !/[A-Za-z]{2,}/.test(t)) return null;
    if (/[\u3400-\u9fff]/.test(t) && !/[A-Za-z]/.test(t)) return null;
    if (/https?:\/\/|www\.|@[A-Za-z0-9]/i.test(t)) return null;
    let keyLabelHits = 0;
    // HUD/快捷键键帽标签：I: bag / B: journal（保持单字母键名，冒号转全角）
    let work = t.replace(/(^|[\s·•|,;])([A-Za-z])[ \t]*[:：][ \t]*([A-Za-z][A-Za-z'’\-]*)/g, (all, pre, key, word) => {
      const hit = lookupWord(word);
      if (hit === null || hit === word) return all;
      keyLabelHits++;
      return pre + key + '：' + hit;
    });
    const structural = /[\d·•/|:：—–]/.test(t) || keyLabelHits > 0;
    let matched = 0, unmatched = 0;
    work = work.replace(/[A-Za-z]+(?:['’][A-Za-z]+)*/g, (word) => {
      if (word.length < 2) return word;
      const hit = lookupWord(word);
      if (hit !== null && hit !== word) { matched++; return hit; }
      unmatched++;
      return word;
    });
    const significant = matched + unmatched;
    if (matched === 0 && keyLabelHits === 0) return null;
    if (significant > 0) {
      if (structural) {
        if (matched * 4 < significant * 3) return null;
      } else {
        if (unmatched > 0 || significant > 4) return null;
      }
    } else if (keyLabelHits === 0) return null;
    stats.fragmentWords += matched + keyLabelHits;
    return work;
  };
  const translateText = (t) => {
    if (!t || !t.trim()) return null;
    const key = norm(t);
    const hit = dict[key];
    if (hit !== undefined) return t.replace(t.trim(), hit);
    const wk = weakDict[key.toLowerCase()];
    if (wk !== undefined) return t.replace(t.trim(), wk);
    const trimmed = key.toLowerCase().replace(/[\s:：!！?？.。,，]+$/, '');
    if (trimmed !== key.toLowerCase() && weakDict[trimmed] !== undefined) return t.replace(t.trim(), weakDict[trimmed]);
    const ui = uiDict[trimmed] || uiDict[key.toLowerCase().trim()];
    if (ui !== undefined) { stats.uiHits++; return t.replace(t.trim(), ui); }
    // 动态拼接的常见样态（名字是变量，抽不出来）：按模式翻译
    const rules = [
      [/^created by (.+)$/i, (m) => '由 ' + m[1] + ' 制作'],
      [/^made by (.+)$/i, (m) => '由 ' + m[1] + ' 制作'],
      [/^written by (.+)$/i, (m) => '作者：' + m[1]]
    ];
    for (const [rx, fn] of rules) {
      const m = trimmed.match(rx);
      if (m) { stats.uiHits++; return t.replace(t.trim(), fn(m)); }
    }
    // 前导装饰（▶ 目标 / • 列表 / ✓ 完成）：剥离后完整走同一翻译链，命中保留原符号。
    const rawTrim = t.trim();
    const dm = rawTrim.match(LEAD_DECOR);
    if (dm && dm[0].length < rawTrim.length) {
      const prefix = dm[0];
      const core = rawTrim.slice(prefix.length);
      const coreHit = translateText(core);
      if (coreHit !== null) { stats.decoratedHits++; return t.replace(rawTrim, prefix + coreHit); }
    }
    // M1：整句/弱/UI/rules/前导装饰都未命中时，才尝试锚定模板；模板优先于逐句/片段兜底。
    const tplHit = matchTemplate(key);
    if (tplHit !== null) { stats.templateHits++; return t.replace(t.trim(), tplHit); }
    if (templateRules.length) stats.templateMisses++;
    const s = bySentences(t);
    if (s !== null) { stats.sentenceHits++; return s; }
    const sub = bySubstring(t);
    if (sub !== null) { stats.subHits++; return sub; }
    const comp = translateCompositeSegments(t);
    if (comp !== null) { stats.compositeHits++; return t.replace(rawTrim, comp); }
    const frag = translateFragments(t);
    if (frag !== null) { stats.fragmentHits++; return frag; }
    return null;
  };

  // —— M2：通用 Canvas2D fillText/strokeText/measureText 运行时翻译 hook ——
  // 边界：仅 enginePatch === false（Electron/Twine 等）安装。MV/MZ 走 Window_Base/Bitmap/Window_Message 引擎补丁，
  // 不在其 Canvas2D 原型上再叠 hook，避免与引擎补丁重复翻译或回归。只替换传入文本，不碰字体/颜色/对齐/阴影等状态。
  // 已画出的像素无法撤回：__gtboxSetEnabled(false) 仅让后续新调用直通原文；dispose 恢复原型原始函数。
  if (!enginePatch) {
    const CANVAS_METHODS = ['fillText', 'strokeText', 'measureText'];
    const canvasProtos = [];
    try {
      if (typeof CanvasRenderingContext2D !== 'undefined' && CanvasRenderingContext2D && CanvasRenderingContext2D.prototype) canvasProtos.push(CanvasRenderingContext2D.prototype);
      if (typeof OffscreenCanvasRenderingContext2D !== 'undefined' && OffscreenCanvasRenderingContext2D && OffscreenCanvasRenderingContext2D.prototype) canvasProtos.push(OffscreenCanvasRenderingContext2D.prototype);
    } catch (e) { }
    // 高频直通过滤：非字符串/空串/纯数字/纯标点不进入 translateText；含拉丁字母必查，有模板时额外放行"含数字且含普通字符"的候补。
    const canvasMayTranslate = (t) => {
      if (typeof t !== 'string' || !t) return false;
      if (/[A-Za-z]/.test(t)) return true;
      return templateRules.length > 0 && /\d/.test(t) && /[^\d\s.,:;+\-/%°×()]/.test(t);
    };
    const canvasHooks = [];
    for (const proto of canvasProtos) {
      if (!proto || proto.__gtboxCanvasPatched) continue;
      const originals = Object.create(null);
      const wrappers = Object.create(null);
      // 安装时捕获当前原型函数（可能是其他库/插件已有的 wrapper）；包装内只调用捕获值，绝不通过 ctx.fillText 等属性分发。
      for (const name of CANVAS_METHODS) {
        if (typeof proto[name] === 'function') originals[name] = proto[name];
      }
      const translateCanvasArg = (text, name) => {
        if (!canvasMayTranslate(text)) return null;
        let hit = null;
        try { hit = translateText(text); } catch (e) { hit = null; }
        // 译文缺失/为空/与原文相同都不改写入参，也不算替换成功。
        if (typeof hit !== 'string' || hit === '' || hit === text) {
          if (/[A-Za-z]/.test(text)) {
            stats.canvasMisses++;
            recordMiss(text, name === 'fillText' ? 'canvas-fill' : (name === 'strokeText' ? 'canvas-stroke' : 'canvas-measure'));
          }
          return null;
        }
        return hit;
      };
      const countCanvasHit = (name) => {
        // canvasHits 只计实际改变绘制文本的成功替换（fillText/strokeText）；
        // measureText 只参与布局测量、不产生像素，译文测量成功单列 canvasMeasureHits，避免被误读为“Canvas 画出了译文”。
        if (name === 'fillText') { stats.canvasHits++; stats.canvasFillHits++; }
        else if (name === 'strokeText') { stats.canvasHits++; stats.canvasStrokeHits++; }
        else stats.canvasMeasureHits++;
      };
      for (const name of CANVAS_METHODS) {
        const raw = originals[name];
        if (!raw) continue;
        wrappers[name] = function (text) {
          stats.canvasCalls++;
          if (!stats.enabled) return raw.apply(this, arguments);
          const hit = translateCanvasArg(text, name);
          if (hit === null) return raw.apply(this, arguments);
          countCanvasHit(name);
          // 只有真正命中才复制参数并替换首参：x/y/maxWidth 及其余参数原样保留。
          const args = Array.prototype.slice.call(arguments);
          args[0] = hit;
          // G7：译文绘制/测量临时追加 CJK/Emoji fallback，调用后恢复原 ctx.font（仅影响本次调用）。
          let oldFont = null;
          try {
            oldFont = this.font;
            if (oldFont) {
              this.font = withCjkFallback(oldFont);
              stats.canvasFontFallbackCalls = (stats.canvasFontFallbackCalls || 0) + 1;
              stats.fontFallbackInstalled = true;
            }
          } catch (e) { oldFont = null; }
          try { return raw.apply(this, args); }
          finally {
            if (oldFont !== null) { try { this.font = oldFont; } catch (e) { } }
          }
        };
      }
      let installedAny = false;
      for (const name of CANVAS_METHODS) {
        if (!wrappers[name]) continue;
        proto[name] = wrappers[name];
        installedAny = true;
      }
      if (!installedAny) continue;
      const state = { originals, wrappers };
      try {
        Object.defineProperty(proto, '__gtboxCanvasState', { value: state, configurable: true, writable: true, enumerable: false });
        Object.defineProperty(proto, '__gtboxCanvasPatched', { value: true, configurable: true, writable: true, enumerable: false });
      } catch (e) {
        try { proto.__gtboxCanvasState = state; proto.__gtboxCanvasPatched = true; } catch (e2) { }
      }
      canvasHooks.push({ proto, originals, wrappers });
    }
    if (canvasHooks.length) {
      stats.canvasHookInstalled = true;
      disposeCanvasHook = () => {
        for (const h of canvasHooks) {
          const p = h.proto;
          for (const name of CANVAS_METHODS) {
            // 仅当原型上仍是本 hook 的 wrapper 时才还原；另一库后来替换了该函数则不动它。
            if (h.wrappers[name] && p[name] === h.wrappers[name] && typeof h.originals[name] === 'function') {
              try { p[name] = h.originals[name]; } catch (e) { }
            }
          }
          try { delete p.__gtboxCanvasState; delete p.__gtboxCanvasPatched; } catch (e) { }
          if (p.__gtboxCanvasPatched) { try { p.__gtboxCanvasPatched = false; } catch (e) { } }
        }
        canvasHooks.length = 0;
        stats.canvasHookInstalled = false;
        disposeCanvasHook = null;
      };
    }
  }

const applyNode = (n) => {
    // walkInline 写入的节点只有在当前值仍等于上次写入值时才归属 owned（WeakMap 记录写入值）。
    // 外部改写节点后释放归属/orig，按新文本走常规翻译；禁用还原也只在仍是写入值时才还原，不覆盖外部新内容。
    if (inlineOwned.has(n)) {
      if (n.nodeValue === inlineOwned.get(n)) {
        if (n.nodeValue && n.nodeValue.trim()) stats.looked++;
        if (!stats.enabled) { const back = orig.get(n); if (back !== undefined && n.nodeValue !== back) n.nodeValue = back; }
        return;
      }
inlineOwned.delete(n);
orig.delete(n);
}
if (translatedOwned.has(n)) {
const owned = translatedOwned.get(n);
if (n.nodeValue === owned) {
if (!stats.enabled) { const back = orig.get(n); if (back !== undefined && n.nodeValue !== back) n.nodeValue = back; }
return;
}
// 游戏复用同一文本节点写入新文案：解除旧原文归属，按新内容重新翻译。
translatedOwned.delete(n);
orig.delete(n);
}
const t = n.nodeValue;
    if (!t || !t.trim()) return;
    stats.looked++;
    if (orig.has(n)) {

      if (stats.enabled) {

        const hit = translateText(orig.get(n));

        // 关键：值相同就不要赋值。给 nodeValue 赋同样的值也会触发 characterData 变异，

        // MutationObserver 再调 applyNode → 无限循环 → 主线程打满（实测宿主注入后所有脚本超时）。

        if (hit !== null && n.nodeValue !== hit) n.nodeValue = hit;
        if (hit !== null) applyFontFallback(n.parentElement);

      } else {

        const back = orig.get(n);

        if (n.nodeValue !== back) n.nodeValue = back;

      }

      return;

    }
    if (!stats.enabled) return;
    // 只统计用户看得见的文本（隐藏面板不计入覆盖率；position:fixed 的元素 offsetParent 为 null，要用矩形判断）
    let visible = false;
    try {
      const el = n.parentElement;
      if (el) {
        const r = el.getBoundingClientRect();
        const cs = getComputedStyle(el);
        visible = r.width > 0 && r.height > 0 && cs.display !== 'none' && cs.visibility !== 'hidden';
      }
    } catch (e) { visible = true; }
    const isEn = visible && /[A-Za-z]{2,}/.test(t);
    const hit = translateText(t);
    if (hit === null) {
      stats.misses++;
      if (isEn) { stats.enNodes++; recordMiss(t, 'dom-text'); }
      return;
    }
if (isEn) { stats.enNodes++; stats.enHits++; }
orig.set(n, t);
if (n.nodeValue !== hit) n.nodeValue = hit;
translatedOwned.set(n, hit);
applyFontFallback(n.parentElement);
stats.hits++;
};

  // 内联标签拆句兜底：整段 textContent 命中词典且只有 1 个简单内联子元素（如 <b>Patreon</b>）时，
  // 按译文里仍原样出现（或可用锚点自身词典翻译）的片段拆前后文字，只改原文本节点；内联元素本身/事件/链接不动。
  // shortcut: 只支持单层单内联片段且译文保留锚点原文或其词典译文；多链接/复杂改写先跳过，需要时再做跨节点对齐。
  const INLINE_HOSTS = 'div,p,span,li,label,td,th,h1,h2,h3,h4,h5,h6,blockquote,figcaption,small';
  const INLINE_TAGS = /^(?:A|ABBR|B|BDI|BDO|CITE|CODE|EM|I|KBD|MARK|Q|S|SMALL|SPAN|STRONG|SUB|SUP|TIME|U|VAR|BUTTON)$/;
  const inlineOwned = new WeakMap();
  const textNodesOf = (el) => {
    const list = [];
    const tw = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
    let x; while ((x = tw.nextNode())) if (x.nodeValue && x.nodeValue.trim()) list.push(x);
    return list;
  };
  const walkInline = (root) => {
    if (!stats.enabled || !root || root.nodeType !== 1) return;
    const hosts = [];
    if (root.matches && root.matches(INLINE_HOSTS)) hosts.push(root);
    if (root.querySelectorAll) root.querySelectorAll(INLINE_HOSTS).forEach((e) => hosts.push(e));
    for (const el of hosts) {
      try {
        if (!el.childElementCount || el.childElementCount !== 1) continue;
        const only = el.firstElementChild;
        if (!only || !INLINE_TAGS.test(only.tagName) || only.childElementCount > 1) continue;
        if (el.closest('script,style,textarea,noscript,select,option') || el.isContentEditable) continue;
        const full = el.textContent || '';
        if (full.length > 1000) continue;
        const key = norm(full);
        const h = key ? dict[key] : undefined;
        if (h === undefined || !h || h === full.trim()) continue;
        const token = (only.textContent || '').trim();
        if (!token || !full.includes(token)) continue;
        let tokenOut = token;
        let pos = h.indexOf(token);
        if (pos < 0) {
          // 译文把内联词也译了（here→这里）：用锚点自己的词典译文定位，保留内联元素只改其文字。
          const th = dict[norm(token)];
          if (!th) continue;
          tokenOut = th;
          pos = h.indexOf(tokenOut);
          if (pos < 0) continue;
        }
        const before = h.slice(0, pos), after = h.slice(pos + tokenOut.length);
        const inside = new Set(textNodesOf(only));
        let seenAnchor = false;
        const beforeNodes = [], afterNodes = [];
        const all = [];
        const tw = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
        let x; while ((x = tw.nextNode())) { if (x.nodeValue && x.nodeValue.trim()) all.push(x); }
        if (!all.length) continue;
        for (const n of all) {
          if (inside.has(n)) { seenAnchor = true; continue; }
          (seenAnchor ? afterNodes : beforeNodes).push(n);
        }
        if (!beforeNodes.length && !afterNodes.length) continue;
        if (!beforeNodes.length && before.trim()) continue;
        if (!afterNodes.length && after.trim()) continue;
        const setNodes = (list, text) => {
          if (!list.length) return;
          const target = list[list.length - 1];
          for (const n of list) {
            const next = n === target ? text : '';
            inlineOwned.set(n, next);
            if (n.nodeValue === next) continue;
            const firstTime = !orig.has(n);
            if (firstTime) orig.set(n, n.nodeValue);
            n.nodeValue = next;
            applyFontFallback(n.parentElement);
            if (!firstTime) continue;
            stats.hits++;
            try {
              const pel = n.parentElement;
              if (pel) {
                const r = pel.getBoundingClientRect();
                const cs = getComputedStyle(pel);
                if (r.width > 0 && r.height > 0 && cs.display !== 'none' && cs.visibility !== 'hidden' && /[A-Za-z]{2,}/.test(orig.get(n) || '')) { stats.enNodes++; stats.enHits++; }
              }
            } catch (e) { }
          }
        };
        setNodes(beforeNodes, before);
        setNodes(afterNodes, after);
        for (const n of inside) inlineOwned.set(n, n.nodeValue);
        if (tokenOut !== token) setNodes(Array.from(inside), tokenOut);
      } catch (e) { }
    }
  };

  const walk = (root) => {
    if (!root) return;
    if (root.nodeType === 1) walkInline(root);
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    let n; while ((n = walker.nextNode())) applyNode(n);
  };

  // —— 属性文案：title / aria-label / placeholder / alt ——
const attrOrig = new WeakMap();
const attrOwned = new WeakMap();
  const ATTRS = ['title', 'aria-label', 'placeholder', 'alt'];
const applyAttr = (el) => {
if (!el || el.nodeType !== 1) return;
for (const name of ATTRS) {
const current = (el.getAttribute && el.getAttribute(name)) || '';
if (!current.trim()) continue;
let map = attrOrig.get(el);
if (!map) { map = Object.create(null); attrOrig.set(el, map); }
let owned = attrOwned.get(el);
if (!owned) { owned = Object.create(null); attrOwned.set(el, owned); }
// 属性被游戏更新成新文案（既不是我们上次写入值，也不是旧原文）时释放旧缓存，避免反复写回过期译文；
// 首次未命中（owned 未设）后改为可译新值也必须更新 map，否则会一直拿旧未命中原文查词典。
if (map[name] !== current && current !== owned[name]) {
map[name] = current; delete owned[name];
}
if (map[name] === undefined) map[name] = current;
if (!stats.enabled) { if (current !== map[name]) el.setAttribute(name, map[name]); owned[name] = map[name]; continue; }
const v = map[name];
const hit = translateText(v);
const elVis = !!el.offsetParent;
// 属性漏译：元素在运行时可见（offsetParent 或矩形+样式判定）且整条翻译链未命中时才记。
let attrVisible = elVis;
if (!attrVisible) {
  try {
    const r = el.getBoundingClientRect ? el.getBoundingClientRect() : null;
    const cs = r && r.width > 0 && r.height > 0 ? getComputedStyle(el) : null;
    attrVisible = !!(r && r.width > 0 && r.height > 0 && cs && cs.display !== 'none' && cs.visibility !== 'hidden');
  } catch (e) { attrVisible = true; }
}
if (elVis && /[A-Za-z]{2,}/.test(v)) stats.enNodes++;
if (hit !== null) {
if (el.getAttribute(name) !== hit) el.setAttribute(name, hit);
owned[name] = hit;
applyFontFallback(el);
stats.attrHits++; if (elVis && /[A-Za-z]{2,}/.test(v)) stats.enHits++;
} else if (attrVisible) {
  recordMiss(v, 'attr-' + name);
}
    }
  };
  const walkAttrs = (root) => {
    if (!root) return;
    if (root.nodeType === 1) applyAttr(root);
    if (root.querySelectorAll) root.querySelectorAll('[title],[aria-label],[placeholder],[alt]').forEach(applyAttr);
  };

  // —— Luminati 逐字对话只读字幕：`.lu-dialog__text` 每字符一个 span.lu-c（空格是文本节点），逐节点只有 1 字符；
  // 这里按整句 innerText 查词典，不改原 span/类/推进，只在我们自己的 Shadow DOM 覆盖层显示译文，随换句/关闭/开关更新。
  // shortcut: 只覆盖 Luminati 已打开对话框正文 `.lu-dialog__text` 的整句（不做 ask 文本/选项/动态未收录台词），需要时再扩展。
  let typeHost = null, typeBox = null, typeKey = '';
  const ensureTypeOverlay = () => {
    if (typeBox) return typeBox;
    try {
      typeHost = document.createElement('div');
      typeHost.id = '__gtbox_type_overlay';
      typeHost.style.cssText = 'position:fixed;left:0;top:0;width:0;height:0;pointer-events:none;z-index:2147483646;';
      const root = typeHost.attachShadow ? typeHost.attachShadow({ mode: 'open' }) : typeHost;
      typeBox = document.createElement('div');
      typeBox.style.cssText = 'position:fixed;display:none;box-sizing:border-box;pointer-events:none;user-select:none;font-family:"Microsoft YaHei","Noto Sans SC",sans-serif;font-weight:600;font-size:21px;line-height:1.45;color:#ffe9b0;background:rgba(22,16,28,0.97);border:1px solid rgba(201,162,74,0.85);border-radius:4px;padding:3px 10px;text-align:left;white-space:normal;word-break:break-word;text-shadow:0 1px 0 #000;box-shadow:0 2px 8px rgba(0,0,0,0.55);';
      root.appendChild(typeBox);
      (document.documentElement || document.body).appendChild(typeHost);
    } catch (e) { typeBox = null; typeHost = null; }
    return typeBox;
  };
  const hideTypeOverlay = () => {
    typeKey = '';
    try { if (typeBox) typeBox.style.display = 'none'; } catch (e) { }
  };
  const placeTypeOverlay = (box, el) => {
    const r = el.getBoundingClientRect();
    const vw = window.innerWidth || 1280, vh = window.innerHeight || 720;
    box.style.minWidth = Math.max(0, Math.min(Math.round(r.width), vw - 16)) + 'px';
    box.style.minHeight = Math.max(0, Math.round(r.height)) + 'px';
    box.style.left = '0px'; box.style.top = '0px';
    const br = box.getBoundingClientRect();
    let left = Math.round(r.left), top = Math.round(r.top);
    if (left + br.width > vw - 8) left = Math.max(8, vw - 8 - Math.round(br.width));
    if (top + br.height > vh - 8) top = Math.max(8, vh - 8 - Math.round(br.height));
    box.style.left = Math.max(8, left) + 'px';
    box.style.top = Math.max(8, top) + 'px';
  };
  // R119：逐字/多行对话框统一翻译能力。单行仍走 translateText 全链；多行先尝试整段整句/模板/复合，
  // 未中则逐行调用同一 translateText（空行/纯数字符号保留）；所有含拉丁实质行必须真的译出且至少一行变化。
  // 不修改 lu-c spans/推进；结果只写自己的 Shadow DOM overlay。
  const typeOverlayCache = new Map();
  const translateTypewriterWhole = (raw) => {
    const rawTrim = raw.trim();
    const k = norm(rawTrim);
    if (!k) return null;
    const direct = dict[k];
    if (direct !== undefined) return direct;
    const skLow = k.toLowerCase();
    const weak = weakDict[skLow];
    if (weak !== undefined) return weak;
    const trimmedWeak = skLow.replace(/[\s:：!！?？.。,，]+$/, '');
    if (trimmedWeak !== skLow && weakDict[trimmedWeak] !== undefined) return weakDict[trimmedWeak];
    const tpl = matchTemplate(k, 0);
    if (tpl !== null) { stats.templateHits++; return tpl; }
    const comp = translateCompositeSegments(rawTrim);
    if (comp !== null) { stats.compositeHits++; return comp; }
    return null;
  };
  const translateTypewriterRaw = (raw) => {
    if (!raw || !raw.trim()) return null;
    if (typeOverlayCache.has(raw)) return typeOverlayCache.get(raw);
    let out = null;
    try {
      if (!raw.includes('\n')) {
        out = translateText(raw);
      } else {
        const whole = translateTypewriterWhole(raw);
        if (whole !== null) out = whole;
        else {
          const parts = raw.split(/(\r?\n)/);
          let ok = true, changed = false;
          for (let i = 0; i < parts.length; i += 2) {
            const line = parts[i];
            const trimmed = line.trim();
            if (!trimmed) { parts[i] = line; continue; }
            if (!/[A-Za-z]{2,}/.test(trimmed)) { parts[i] = line; continue; }
            const hit = translateText(trimmed);
            if (hit === null || hit.trim() === trimmed) { ok = false; break; }
            parts[i] = hit;
            changed = true;
          }
          if (ok && changed) out = parts.join('');
        }
      }
    } catch (e) { out = null; }
    if (typeOverlayCache.size >= 200) typeOverlayCache.clear();
    typeOverlayCache.set(raw, out);
    return out;
  };
  const updateTypeOverlay = () => {
    try {
      if (!stats.enabled) { if (typeBox) typeBox.style.display = 'none'; return; }
      const el = document.querySelector('#luminati-ui .lu-dialog.is-open .lu-dialog__text');
      if (!el) { hideTypeOverlay(); return; }
      const raw = (el.innerText || el.textContent || '').trim();
      if (!raw) { hideTypeOverlay(); return; }
      const key = raw;
      if (typeKey === key && typeBox && typeBox.style.display !== 'none' && typeBox.textContent) {
        placeTypeOverlay(typeBox, el);
        return;
      }
      const h = translateTypewriterRaw(raw);
      if (h === null || !String(h).trim()) { hideTypeOverlay(); return; }
      const box = ensureTypeOverlay();
      if (!box) return;
      if (typeKey !== key || box.style.display === 'none' || !box.textContent) {
        box.textContent = h;
        box.style.display = 'block';
        placeTypeOverlay(box, el);
        if (typeKey !== key) {
          typeKey = key;
          stats.typewriterHits = (stats.typewriterHits || 0) + 1;
          stats.hits++;
        }
      } else {
        placeTypeOverlay(box, el);
      }
    } catch (e) { }
  };

  // document-start 注入（CDP 的 addScriptToEvaluateOnNewDocument）时 document.body 还是 null，
  // 直接 observe 会抛 TypeError 让整个脚本中断（__gtboxStats 就挂不上了）。
  // 所以 DOM 这部分延后到 body 出现再启动；MV/MZ 的 canvas 本来也不依赖它。
  const startDom = () => {
    walk(document.body);
    walkAttrs(document.body);
    try { updateTypeOverlay(); } catch (e) { }
    domObserver = new MutationObserver((muts) => {
      if (!stats.enabled) return;
for (const m of muts) {
// 引擎直接改写已有文本节点的内容（characterData）：childList 观察不到，要单独处理
if (m.type === 'characterData') { applyNode(m.target); continue; }
if (m.type === 'attributes') { applyAttr(m.target); continue; }
for (const a of m.addedNodes) {
          if (a.nodeType === 1) { walk(a); walkAttrs(a); }
          else if (a.nodeType === 3) applyNode(a);
        }
      }
      try { updateTypeOverlay(); } catch (e) { }
    });
domObserver.observe(document.body, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['title', 'aria-label', 'placeholder', 'alt'] });

    // 兜底补扫：MutationObserver 覆盖不到的情况（比如引擎整块换掉再塞回来）。
    // 有 characterData 观察之后不需要再扫 40 轮全量 DOM（每轮都很贵），降到 8 轮。
    let catchUp = 0;
    catchTimer = setInterval(() => {
      if (!stats.enabled) { clearInterval(catchTimer); return; }
      walk(document.body);
      walkAttrs(document.body);
      try { updateTypeOverlay(); } catch (e) { }
      if (++catchUp > 8) clearInterval(catchTimer);
    }, 1500);
  };
  if (document.body) {
    startDom();
  } else {
    let domTries = 0;
    domTimer = setInterval(() => {
      if (document.body) { clearInterval(domTimer); try { startDom(); } catch (e) { } }
      else if (++domTries > 600) clearInterval(domTimer);   // 最多等 60 秒
    }, 100);
  }
  stats.nodes = document.querySelectorAll('*').length;

  // —— MV/MZ：文字画在 canvas 上，DOM 替换无效，挂引擎的绘制函数 ——
  const trEngine = (t) => {
    if (typeof t !== 'string' || !t) return t;
    const hit = dict[norm(t)];
    if (hit === undefined) return t;
    stats.engineHits = (stats.engineHits || 0) + 1;
    return hit;
  };
  // 真实查看原型上的补丁标记，而不是相信可能过期的 stats.enginePatched。
  const engineHooksPresent = () => {
    const WB = window.Window_Base;
    const BM = window.Bitmap;
    const WM = window.Window_Message;
    const GS = window.Game_System;
    const fontOk = !enginePatch || !GS || !!(GS.__gtboxFontPatched);
    return (!!(WB && WB.__gtboxPatched) || !!(BM && BM.__gtboxPatched) || !!(WM && WM.__gtboxMsgPatched)) && fontOk;
  };
  const patchEngine = () => {
    let touched = false;
    const WB = window.Window_Base;
    if (WB && !WB.__gtboxPatched) {
      const proto = WB.prototype;
      if (typeof proto.drawText === 'function') {
        proto.__gtboxOrigDraw = proto.drawText;
        proto.drawText = function (text, x, y, maxWidth, align) {
          return proto.__gtboxOrigDraw.call(this, stats.enabled ? trEngine(text) : text, x, y, maxWidth, align);
        };
      }
      if (typeof proto.drawTextEx === 'function') {
        proto.__gtboxOrigEx = proto.drawTextEx;
        proto.drawTextEx = function (text, x, y) {
          return proto.__gtboxOrigEx.call(this, stats.enabled ? trEngine(text) : text, x, y);
        };
      }
      if (typeof proto.standardFontFace === 'function' && !proto.__gtboxOrigStandardFontFace) {
        proto.__gtboxOrigStandardFontFace = proto.standardFontFace;
        proto.standardFontFace = function () {
          const base = proto.__gtboxOrigStandardFontFace.call(this);
          if (!stats.enabled) return base;
          stats.fontFallbackCalls = (stats.fontFallbackCalls || 0) + 1;
          return withCjkFallback(base);
        };
        stats.fontFallbackInstalled = true;
      }
      WB.__gtboxPatched = true;
      touched = true;
    }
    // G7：MV/MZ 主字体若缺中文/生僻/emoji 字形，追加系统 fallback；主字体仍排第一。
    const GS = window.Game_System;
    if (GS && GS.prototype && typeof GS.prototype.mainFontFace === 'function' && !GS.__gtboxFontPatched) {
      const gp = GS.prototype;
      gp.__gtboxOrigMainFontFace = gp.mainFontFace;
      gp.mainFontFace = function () {
        const base = gp.__gtboxOrigMainFontFace.call(this);
        if (!stats.enabled) return base;
        stats.fontFallbackCalls = (stats.fontFallbackCalls || 0) + 1;
        return withCjkFallback(base);
      };
      GS.__gtboxFontPatched = true;
      stats.fontFallbackInstalled = true;
      touched = true;
    }
    // MV/MZ 的**消息窗、选项窗**是自己往 Bitmap 上画字（Window_Message.processNormalCharacter
    // → this.contents.drawText），根本不走 Window_Base.drawText。
    // 只挂 Window_Base 会漏掉最关键的对话文本，所以必须再挂 Bitmap 这一层。
    const BM = window.Bitmap;
    if (BM && BM.prototype && typeof BM.prototype.drawText === 'function' && !BM.__gtboxPatched) {
      const bp = BM.prototype;
      bp.__gtboxOrigDraw = bp.drawText;
      bp.drawText = function (text, x, y, maxWidth, align) {
        return bp.__gtboxOrigDraw.call(this, stats.enabled ? trEngine(text) : text, x, y, maxWidth, align);
      };
      BM.__gtboxPatched = true;
      touched = true;
    }
    // MV 默认消息窗是逐字符调用 Bitmap.drawText（MPP_MessageEX 也走逐字/动画字符），整串词典永远匹配不到；
    // 包装 startMessage：原函数完成 _textState 初始化后，把整段已转换文本替换为译文，后续逐字/翻页动画仍由原管线处理。
    const WM = window.Window_Message;
    if (WM && WM.prototype && typeof WM.prototype.startMessage === 'function' && !WM.__gtboxMsgPatched) {
      const origStart = WM.prototype.startMessage;
      WM.prototype.__gtboxOrigStartMessage = origStart;
      WM.prototype.startMessage = function () {
        let rawHit = null;
        try {
          if (stats.enabled && window.$gameMessage && typeof $gameMessage.allText === 'function') {
            const rawText = $gameMessage.allText();
            if (typeof rawText === 'string') {
              let tr = trEngine(rawText);
              if (tr === rawText) {
                const byS = bySentences(rawText);
                if (byS !== null) tr = byS;
              }
              if (tr !== rawText) rawHit = tr;
            }
          }
        } catch (e) { }
        const r = origStart.apply(this, arguments);
        try {
          // 优先匹配原始消息（含 \C[n]/\! 等转义序列，词典从事件参数原样提取），再走原版转义转换与分页计算。
          if (rawHit !== null && this._textState) {
            this._textState.text = this.convertEscapeCharacters(rawHit);
            if (typeof this.newPage === 'function') this.newPage(this._textState);
            stats.messageHits = (stats.messageHits || 0) + 1;
            return r;
          }
          if (stats.enabled && this._textState && typeof this._textState.text === 'string') {
            let translated = trEngine(this._textState.text);
            if (translated === this._textState.text) {
              const byS = bySentences(this._textState.text);
              if (byS !== null) translated = byS;
            }
            if (translated !== this._textState.text) {
              this._textState.text = translated;
              stats.messageHits = (stats.messageHits || 0) + 1;
            }
          }
        } catch (e) { }
        return r;
      };
      WM.__gtboxMsgPatched = true;
      touched = true;
    }
    if (touched) { stats.enginePatched = true; refreshScene(); }
    return engineHooksPresent();
  };

  // 补丁打上时界面早就画好了：把当前场景的窗口重画一遍。
  // 注意：插件多的 MV 工程里逐个 refresh() 可能长时间不返回（实测亨特里亚汉化版会把主线程卡死，
  // 连注入脚本的返回值都拿不到）。所以这里放到 setTimeout 里延后执行，并给 300ms 时间预算。
  const refreshScene = () => {
    // 只刷当前消息窗口：整场景逐个 refresh() 在插件多的工程里会把主线程卡死
    // （实测宿主注入后所有后续脚本调用都超时）。消息窗口才是对话文本所在。
    setTimeout(() => {
      try {
        const sc = window.SceneManager && window.SceneManager._scene;
        if (!sc) return;
        const w = sc._messageWindow || sc._goldWindow || null;
        if (w && typeof w.refresh === 'function') { try { w.refresh(); } catch (e) { } }
        if (w && typeof w.refreshContents === 'function') { try { w.refreshContents(); } catch (e) { } }
        // 标题命令菜单在注入前就已画好；仅刷新消息窗不够，重新注入完成后要把标题命令窗重绘一次显示译文。
        const cw = sc._commandWindow || sc._choiceWindow || null;
        if (cw && typeof cw.refresh === 'function') { try { cw.refresh(); } catch (e) { } }
      } catch (e) { }
    }, 0);
  };
  const unpatchEngine = () => {
    restoreStaleEngine();
    stats.enginePatched = false;
    // 关闭后让当前画面立刻按原文重画：只恢复原型而不重绘，canvas 上会残留译文。
    refreshScene();
  };

  // —— 引擎补丁重试：只在开启且已装好时运行；关闭/卸载即停 ——
  const stopEngineRetry = () => {
    if (engineTimer !== null) { clearInterval(engineTimer); engineTimer = null; }
  };
  const startEngineRetry = () => {
    if (!enginePatch || engineTimer !== null) return;
    engineTries = 0;
    engineTimer = setInterval(() => {
      if (!stats.enabled || !stats.installed) { stopEngineRetry(); return; }
      if (patchEngine()) { stopEngineRetry(); return; }
      if (++engineTries > 240) stopEngineRetry();
    }, 250);
  };
  const ensureEnginePatch = () => {
    if (!enginePatch || !stats.enabled) return false;
    const ok = patchEngine();
    if (!ok && !engineHooksPresent()) startEngineRetry(); else stopEngineRetry();
    return ok || engineHooksPresent();
  };
  if (enginePatch) ensureEnginePatch();

  window.__gtboxSetEnabled = (on) => {
    if (!stats.installed) return false;
    stats.enabled = !!on;
    if (document.body) { walk(document.body); walkAttrs(document.body); }
    try { updateTypeOverlay(); } catch (e) { }
    if (stats.enabled) {
      // 审计 High：关闭时 unpatchEngine 会把 enginePatched 置 false；
      // 再开启必须重新挂 Window_Base/Bitmap/Window_Message，而不是只在 enginePatched==true 时才调用。
      if (enginePatch) {
        if (!engineHooksPresent()) ensureEnginePatch();
        else refreshScene();
      }
    } else {
      restoreFontFallback();
      stopEngineRetry();
      unpatchEngine();
    }
    return stats.enabled;
  };
  window.__gtboxStats = () => JSON.stringify({
    installed: stats.installed === true,
    enabled: stats.enabled,
    enginePatchRequested: enginePatch,
    scriptVersion: 'p0-3',
    hits: stats.hits, sentenceHits: stats.sentenceHits, subHits: stats.subHits, attrHits: stats.attrHits,
    enNodes: stats.enNodes, enHits: stats.enHits, uiHits: stats.uiHits,
    decoratedHits: stats.decoratedHits || 0, fragmentHits: stats.fragmentHits || 0,
    compositeHits: stats.compositeHits || 0,
    templateHits: stats.templateHits || 0, templateMisses: stats.templateMisses || 0,
    looked: stats.looked, misses: stats.misses,
    // M3：运行时未命中总量与有界去重样本（按次数降序、同次数先见在前；缺省旧字段解析为 0/空）
    missTotal: stats.missTotal || 0,
    topMisses: topMisses(),
    nodes: document.querySelectorAll('*').length,
    enginePatched: engineHooksPresent(),
    // 分别暴露两层补丁，便于确认"对话文本（Bitmap）"是否真的挂上了，而不只是菜单（Window_Base）
    windowBasePatched: !!(window.Window_Base && window.Window_Base.__gtboxPatched),
    bitmapPatched: !!(window.Bitmap && window.Bitmap.__gtboxPatched),
    messageWrapped: !!(window.Window_Message && window.Window_Message.__gtboxMsgPatched),
    messageHits: stats.messageHits || 0,
    engineHits: stats.engineHits || 0,
    // G7：MV/MZ 运行时字体 fallback 是否已挂到 Game_System.mainFontFace / Window_Base.standardFontFace
    fontFallbackInstalled: stats.fontFallbackInstalled === true,
    fontFallbackCalls: stats.fontFallbackCalls || 0,
    domFontFallbackApplied: stats.domFontFallbackApplied || 0,
    canvasFontFallbackCalls: stats.canvasFontFallbackCalls || 0,
    // M2：仅 enginePatch=false 安装的 Canvas2D 原型 hook 状态与计数（canvasHits=fillText/strokeText 实际绘制替换次数；measureText 的译文测量单列 canvasMeasureHits）
    canvasHookInstalled: stats.canvasHookInstalled === true,
    canvasHits: stats.canvasHits || 0,
    canvasMisses: stats.canvasMisses || 0,
    canvasCalls: stats.canvasCalls || 0,
    canvasFillHits: stats.canvasFillHits || 0,
    canvasStrokeHits: stats.canvasStrokeHits || 0,
    canvasMeasureHits: stats.canvasMeasureHits || 0,
    typewriterHits: stats.typewriterHits || 0,
    typewriterOverlay: !!(typeBox && typeBox.style.display !== 'none' && typeBox.textContent),
    // 作弊面板是否已随注入挂上（MV/MZ 才有；面板本身默认不显示，热键呼出）
    cheatInstalled: !!window.__gtboxCheatInstalled,
    cheatPanelOpened: !!(window.__gtboxCheatPanelOpen)
  });
  window.__gtboxDict = dict;
  window.__gtboxNorm = norm;
  stats.installed = true;
  return 'ok';
})()
""";
}

/// <summary>注入脚本一次调用的返回类别；只有 Ok/Reinstalled 才可能算成功，最终仍以 __gtboxStats 回执为准。</summary>
public enum RuntimeInjectionReplyKind
{
    Unknown,
    Ok,
    Reinstalled,
    Already,
    Timeout,
    Error
}

/// <summary>M3：单条运行时漏译样本（同一文本仅大小写不同视为一条；source 为首见来源，Sources 保留全部来源）。</summary>
public sealed record MissDiagnostic(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("source")] string Source)
{
    [JsonPropertyName("sources")]
    public IReadOnlyList<string> Sources { get; init; } = string.IsNullOrEmpty(Source) ? Array.Empty<string>() : new[] { Source };
}

/// <summary>P0-3：window.__gtboxStats() 的真实注入回执（解析后），主机 UI 能力以此为准，不按引擎名硬编码。</summary>
public sealed class RuntimeInjectionStats
{
    public string Raw { get; init; } = "";
    public string ScriptVersion { get; init; } = "";
    public bool Installed { get; init; }
    public bool Enabled { get; init; }
    public bool EnginePatchRequested { get; init; }
    public bool EnginePatched { get; init; }
    public bool WindowBasePatched { get; init; }
    public bool BitmapPatched { get; init; }
    public bool MessageWrapped { get; init; }
    public bool CheatInstalled { get; init; }
    public bool CheatPanelOpened { get; init; }
    public int Hits { get; init; }
    public int SentenceHits { get; init; }
    public int SubHits { get; init; }
    public int AttrHits { get; init; }
    public int EnNodes { get; init; }
    public int EnHits { get; init; }
    public int UiHits { get; init; }
    public int TemplateHits { get; init; }
    public int TemplateMisses { get; init; }
    public int Looked { get; init; }
    public int Misses { get; init; }
    public int Nodes { get; init; }
    public int MessageHits { get; init; }
    public int EngineHits { get; init; }
    public bool CanvasHookInstalled { get; init; }
    public bool FontFallbackInstalled { get; init; }
    public int FontFallbackCalls { get; init; }
    public int DomFontFallbackApplied { get; init; }
    public int CanvasFontFallbackCalls { get; init; }
    public int CanvasHits { get; init; }
    public int CanvasMisses { get; init; }
    public int CanvasCalls { get; init; }
    public int CanvasFillHits { get; init; }
    public int CanvasStrokeHits { get; init; }
    public int CanvasMeasureHits { get; init; }
    /// <summary>M3：运行时漏译事件总次数（仅可见英文文案；表满后仍累计）。旧回执缺字段时为 0。</summary>
    [JsonPropertyName("missTotal")]
    public long MissTotal { get; init; }
    /// <summary>M3：去重漏译样本 ≤50 条（按次数降序、同次数先见在前）。旧回执缺字段时为空数组。</summary>
    [JsonPropertyName("topMisses")]
    public IReadOnlyList<MissDiagnostic> TopMisses { get; init; } = Array.Empty<MissDiagnostic>();
}

/// <summary>
/// P0-3 注入回执解析：WebView2 的 ExecuteScriptAsync 会把 JS 字符串再包一层 JSON 引号/转义，
/// 这里统一解包并解析，供宿主判定成功/失败、能力显示与翻译开关回滚共用。
/// </summary>
public static class RuntimeInjectionReceipt
{
    /// <summary>解开 WebView2 返回值的多层 JSON 字符串包装，得到脚本实际返回的文本。</summary>
    public static string Unwrap(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        for (var i = 0; i < 3 && text.Length >= 2 && text[0] == '"' && text[^1] == '"'; i++)
        {
            try
            {
                var inner = JsonSerializer.Deserialize<string>(text);
                if (inner is null) break;
                text = inner.Trim();
            }
            catch (JsonException) { break; }
        }
        return text;
    }

    /// <summary>分类注入脚本返回值。already 表示页面里已有旧安装、脚本没有真正重装，绝不能当成功。</summary>
    public static RuntimeInjectionReplyKind ClassifyReply(string? raw)
    {
        var text = Unwrap(raw);
        if (text.Length == 0) return RuntimeInjectionReplyKind.Unknown;
        if (text == "ok") return RuntimeInjectionReplyKind.Ok;
        if (text == "reinstalled") return RuntimeInjectionReplyKind.Reinstalled;
        if (text == "already") return RuntimeInjectionReplyKind.Already;
        if (text == "timeout") return RuntimeInjectionReplyKind.Timeout;
        var probe = text + "\n" + (raw ?? string.Empty);
        if (probe.Contains("exceptionDetails", StringComparison.Ordinal) ||
            probe.Contains("\"isError\":true", StringComparison.Ordinal) ||
            probe.Contains("\"isError\": true", StringComparison.Ordinal) ||
            text.StartsWith("err:", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            return RuntimeInjectionReplyKind.Error;
        return RuntimeInjectionReplyKind.Unknown;
    }

    /// <summary>把脚本返回类别转成给用户/日志看的真实原因。</summary>
    public static string DescribeReply(RuntimeInjectionReplyKind kind) => kind switch
    {
        RuntimeInjectionReplyKind.Ok => "ok",
        RuntimeInjectionReplyKind.Reinstalled => "reinstalled",
        RuntimeInjectionReplyKind.Already => "页面报告 already（旧注入仍在，未真正重装；请重新加载页面）",
        RuntimeInjectionReplyKind.Timeout => "注入脚本执行超时（页面主线程可能被卡住）",
        RuntimeInjectionReplyKind.Error => "注入脚本返回错误",
        _ => "注入脚本返回了无法识别的结果"
    };

    /// <summary>解析 window.__gtboxStats() 的返回（兼容单层 JSON 对象或二次 JSON 字符串）。</summary>
    public static bool TryParseStats(string? raw, out RuntimeInjectionStats stats, out string error)
    {
        stats = new RuntimeInjectionStats();
        error = string.Empty;
        var text = Unwrap(raw);
        if (string.IsNullOrWhiteSpace(text) || text == "null" || text == "undefined" || text == "''")
        {
            error = "页面没有返回注入状态（__gtboxStats 不存在或尚未完成注入）";
            return false;
        }
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "注入状态不是 JSON 对象";
                return false;
            }
            bool Flag(string name)
            {
                if (!root.TryGetProperty(name, out var v)) return false;
                return v.ValueKind == JsonValueKind.True ||
                       (v.ValueKind == JsonValueKind.String &&
                        string.Equals(v.GetString(), "true", StringComparison.OrdinalIgnoreCase));
            }
            int Number(string name)
            {
                if (!root.TryGetProperty(name, out var v)) return 0;
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
                if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s)) return s;
                return 0;
            }
            long Number64(string name)
            {
                if (!root.TryGetProperty(name, out var v)) return 0;
                if (v.ValueKind == JsonValueKind.Number)
                {
                    if (v.TryGetInt64(out var n)) return n;
                    if (v.TryGetDouble(out var d) && d > 0 && d < long.MaxValue) return (long)d;
                    return 0;
                }
                if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out var s)) return s;
                return 0;
            }
            string Text(string name) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                    ? (v.GetString() ?? string.Empty)
                    : string.Empty;
            // M3：topMisses 只取数组前 50 条；每条要求对象 + 非空 text；字段缺失/类型不对一律跳过而不是抛异常。
            var misses = new List<MissDiagnostic>();
            if (root.TryGetProperty("topMisses", out var topEl) && topEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in topEl.EnumerateArray())
                {
                    if (misses.Count >= 50) break;
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string Str(JsonElement obj, string name)
                    {
                        if (!obj.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) return string.Empty;
                        return v.GetString() ?? string.Empty;
                    }
                    var missText = Str(item, "text").Trim();
                    if (missText.Length == 0) continue;
                    if (missText.Length > 160) missText = missText[..160];
                    var source = Str(item, "source").Trim();
                    if (source.Length > 40) source = source[..40];
                    var count = 0;
                    if (item.TryGetProperty("count", out var cv))
                    {
                        if (cv.ValueKind == JsonValueKind.Number && cv.TryGetInt32(out var cn)) count = cn;
                        else if (cv.ValueKind == JsonValueKind.String && int.TryParse(cv.GetString(), out var cs)) count = cs;
                    }
                    if (count < 1) count = 1;
                    var sources = new List<string>();
                    if (item.TryGetProperty("sources", out var sv) && sv.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var s in sv.EnumerateArray())
                        {
                            if (sources.Count >= 8) break;
                            if (s.ValueKind != JsonValueKind.String) continue;
                            var sName = (s.GetString() ?? string.Empty).Trim();
                            if (sName.Length == 0 || sName.Length > 40 || sources.Contains(sName)) continue;
                            sources.Add(sName);
                        }
                    }
                    if (source.Length == 0 && sources.Count > 0) source = sources[0];
                    if (sources.Count == 0 && source.Length > 0) sources.Add(source);
                    misses.Add(new MissDiagnostic(missText, count, source) { Sources = sources });
                }
            }
            stats = new RuntimeInjectionStats
            {
                Raw = text,
                ScriptVersion = Text("scriptVersion"),
                Installed = Flag("installed"),
                Enabled = Flag("enabled"),
                EnginePatchRequested = Flag("enginePatchRequested"),
                EnginePatched = Flag("enginePatched"),
                WindowBasePatched = Flag("windowBasePatched"),
                BitmapPatched = Flag("bitmapPatched"),
                MessageWrapped = Flag("messageWrapped"),
                CheatInstalled = Flag("cheatInstalled"),
                CheatPanelOpened = Flag("cheatPanelOpened"),
                Hits = Number("hits"),
                SentenceHits = Number("sentenceHits"),
                SubHits = Number("subHits"),
                AttrHits = Number("attrHits"),
                EnNodes = Number("enNodes"),
                EnHits = Number("enHits"),
                UiHits = Number("uiHits"),
                TemplateHits = Number("templateHits"),
                TemplateMisses = Number("templateMisses"),
                Looked = Number("looked"),
                Misses = Number("misses"),
                Nodes = Number("nodes"),
                MessageHits = Number("messageHits"),
                EngineHits = Number("engineHits"),
                FontFallbackInstalled = Flag("fontFallbackInstalled"),
                FontFallbackCalls = Number("fontFallbackCalls"),
                DomFontFallbackApplied = Number("domFontFallbackApplied"),
                CanvasFontFallbackCalls = Number("canvasFontFallbackCalls"),
                CanvasHookInstalled = Flag("canvasHookInstalled"),
                CanvasHits = Number("canvasHits"),
                CanvasMisses = Number("canvasMisses"),
                CanvasCalls = Number("canvasCalls"),
                CanvasFillHits = Number("canvasFillHits"),
                CanvasStrokeHits = Number("canvasStrokeHits"),
                CanvasMeasureHits = Number("canvasMeasureHits"),
                MissTotal = Math.Max(0, Number64("missTotal")),
                TopMisses = misses
            };
            return true;
        }
        catch (JsonException ex)
        {
            error = "注入状态 JSON 解析失败：" + ex.Message;
            return false;
        }
    }
}
