/* engine_adapter.js —— 两种被测“引擎”：
 *  A) real-mv：在 headless Edge 里加载仓库外隔离副本的真实 rpg_windows.js（RPG Maker MV 1.6.2 base），
 *     直接使用真实 Window_Message / Window_Base 原型方法（startMessage/newPage/updateMessage/
 *     processCharacter/convertEscapeCharacters/processEscapeCharacter 等）；
 *     只把窗口的 canvas/窗口管理部分替换成记录型 stub（contents.drawText 记录到 _drawn，
 *     contents.clear 清空，textWidth 使用确定性近似字宽）。不加载 plugins/*.js。
 *  B) stub：不依赖样本的极简 MV 语义模拟器，额外用于验证控制码清洗和快速回归。
 * 两者最终都挂到 window.Window_Message/Wait/Base；RuntimeInjection.BuildScript 与 H2 桥对它们一视同仁。
 */
(function () {
  'use strict';

  function measureWidth(text, fontSize) {
    let w = 0;
    for (const ch of Array.from(String(text))) {
      const cp = ch.codePointAt(0);
      if (cp >= 0x2e80) w += fontSize;                 // CJK / 全角
      else if (ch === ' ') w += fontSize * 0.3;
      else if (/[A-Z]/.test(ch)) w += fontSize * 0.64;
      else if (/[a-z0-9]/.test(ch)) w += fontSize * 0.52;
      else w += fontSize * 0.36;
    }
    return w;
  }
  window.__h2MeasureWidth = measureWidth;

  function loadScript(src) {
    return new Promise((resolve, reject) => {
      const s = document.createElement('script');
      s.src = src;
      s.onload = () => resolve(src);
      s.onerror = () => reject(new Error('load failed: ' + src));
      document.head.appendChild(s);
    });
  }
  window.__h2LoadScript = loadScript;

  function installGlobals() {
    window.$gameVariables = { value: (n) => 'VALUE' + n };
    window.$gameActors = { actor: (n) => ({ name: () => 'Alice' }) };
    window.$gameParty = { members: () => [{ name: () => 'Bob' }] };
    window.TextManager = { currencyUnit: 'G' };
    window.Input = { isRepeated: () => false, isTriggered: () => false, isPressed: () => false };
    window.TouchInput = { isRepeated: () => false, isPressed: () => false };
    window.ColorManager = { textColor: () => '#ffffff' };
  }

  function setMessage(text) {
    window.$gameMessage = {
      _text: text,
      allText() { return this._text; },
      clear() { this._text = ''; },
      hasText() { return !!this._text; },
      isChoice() { return false; },
      isNumberInput() { return false; },
      isItemChoice() { return false; },
      scrollMode() { return false; },
      faceName() { return ''; },
      faceIndex() { return 0; },
      choiceCancelType() { return -1; },
      choices() { return []; }
    };
  }
  window.__h2SetMessage = setMessage;

  // 构造一个“假窗口实例”，原型是真实 Window_Message.prototype（因此会命中真实补丁与 H2 包装）
  function createWindow() {
    const win = Object.create(window.Window_Message.prototype);
    win._drawn = '';
    win._clears = 0;
    win._clearedHistory = [];
    win._waitCount = 0;
    win.openness = 0;
    win._open = false;
    win.pause = false;
    win.contents = {
      width: 560, height: 140, fontSize: 28, fontFace: '', textColor: '#ffffff', paintOpacity: 255,
      clear() { win._clears++; win._drawn = ''; },
      drawText(ch, x, y, w, align) { win._drawn += ch; return w; },
      measureTextWidth(t) { return measureWidth(t, this.fontSize); }
    };
    win.textWidth = (t) => measureWidth(t, win.contents.fontSize);
    win.resetFontSettings = () => { win.contents.fontSize = 28; win.contents.textColor = '#ffffff'; };
    win.loadMessageFace = () => { };
    win.newLineX = () => 0;
    win.calcTextHeight = () => 28 * 1.4;
    win.updatePlacement = () => { };
    win.updateBackground = () => { };
    win.open = () => { win._open = true; win.openness = 255; };
    win.close = () => { win._open = false; win.openness = 0; };
    win.isOpen = () => win._open;
    win.isClosing = () => false;
    win.startPause = () => { win.pause = true; win._waitCount = 10; };
    win.startWait = (n) => { win._waitCount = n; };
    win.startInput = () => false;
    win.textColor = () => '#ffffff';
    win._goldWindow = { open() { }, close() { } };
    return win;
  }
  window.__h2CreateWindow = createWindow;

  // ---------------- A) real-mv ----------------
  async function setupRealMv() {
    installGlobals();
    if (!window.__H2_BOOT__.mvAvailable) throw new Error('real MV sample not available (pass --mv-js)');
    await loadScript('/rpg_windows.js');
    if (typeof window.Window_Message !== 'function' || typeof window.Window_Base !== 'function') {
      throw new Error('rpg_windows.js 已加载但 Window_Message/Window_Base 不存在');
    }
    // RuntimeInjection.patchEngine 还要求 Bitmap.prototype.drawText；用记录型 stub 承接（本次对话路径不依赖它）
    window.Bitmap = window.Bitmap || function BitmapStub() { };
    if (!window.Bitmap.prototype.drawText) window.Bitmap.prototype.drawText = function () { };
    // 覆盖真实 textColor() 对 windowskin 位图的依赖，其余方法保持真实
    window.Window_Base.prototype.textColor = function () { return '#ffffff'; };
    return { engine: 'real-mv', rpgWindowsVersion: '1.6.2', source: '/rpg_windows.js (isolated copy)' };
  }

  // ---------------- B) stub（不依赖样本） ----------------
  async function setupStub() {
    installGlobals();
    function Window_BaseStub() { }
    Window_BaseStub.prototype.drawText = function (text) { if (this.contents) this.contents.drawText(text, 0, 0, 0, 'left'); };
    Window_BaseStub.prototype.drawTextEx = function (text) { if (this.contents) this.contents.drawText(text, 0, 0, 0, 'left'); };
    function Window_MessageStub() { }
    Window_MessageStub.prototype.convertEscapeCharacters = function (text) {
      text = String(text).replace(/\\/g, '\x1b');
      text = text.replace(/\x1b\x1b/g, '\\');
      text = text.replace(/\x1bN\[(\d+)\]/gi, () => 'Alice');
      text = text.replace(/\x1bV\[(\d+)\]/gi, (_, n) => 'VALUE' + n);
      return text;
    };
    Window_MessageStub.prototype.newPage = function (textState) {
      if (this.contents) this.contents.clear();
      textState.x = 0; textState.y = 0;
    };
    Window_MessageStub.prototype.startMessage = function () {
      this._textState = { index: 0, x: 0, y: 0 };
      this._textState.text = this.convertEscapeCharacters(window.$gameMessage.allText());
      this.newPage(this._textState);
      this._open = true; this.openness = 255;
    };
    // 模拟 MV 的逐帧绘制：普通字符逐个 drawText；ESC 控制码连同参数/单字符整体吞掉
    Window_MessageStub.prototype.updateMessage = function () {
      const ts = this._textState;
      if (!ts) return false;
      let guard = 0;
      while (ts.index < ts.text.length && guard++ < 1) {
        const c = ts.text[ts.index];
        if (c === '\x1b') {
          ts.index++;
          const rest = ts.text.slice(ts.index);
          const m = /^[A-Za-z]+/.exec(rest);
          if (m) {
            ts.index += m[0].length;
            const p = /^\[\d+\]/.exec(ts.text.slice(ts.index));
            if (p) ts.index += p[0].length;
          } else { ts.index++; }
          continue;
        }
        if (c === '\n' || c === '\f') { ts.index++; continue; }
        this.contents.drawText(c, 0, 0, 0, 'left');
        ts.index++;
        break;
      }
      if (ts.index >= ts.text.length) {
        this._textState = null;
        if (this.onTypingDone) this.onTypingDone();
      }
      return true;
    };
    window.Window_Base = Window_BaseStub;
    window.Window_Message = Window_MessageStub;
    window.Bitmap = function BitmapStub() { };
    window.Bitmap.prototype.drawText = function () { };
    return { engine: 'stub', rpgWindowsVersion: 'h2-mini-mv-sim', source: 'inline stub' };
  }

  window.__h2SetupEngine = async function (engine) {
    if (engine === 'real-mv') return setupRealMv();
    return setupStub();
  };
})();
