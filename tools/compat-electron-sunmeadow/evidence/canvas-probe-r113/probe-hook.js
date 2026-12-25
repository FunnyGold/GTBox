(() => {
  if (window.__canvasProbe) return;
  const P = window.__canvasProbe = {
    started: Date.now(), counts: { fillText: 0, strokeText: 0, measureText: 0, getContext: 0, getContext2d: 0, offscreenGetContext: 0 },
    texts: {}, samples: [], measure: {}, measureTotal: 0, contexts: [], errors: [], maxSamples: 1500, maxTexts: 900, maxMeasureTexts: 300, maxContexts: 60
  };
  const addText = (kind, ctx, text, x, y, maxWidth) => {
    const t = String(text);
    if (!t.trim()) return;
    let e = P.texts[t];
    if (!e && Object.keys(P.texts).length < P.maxTexts) { e = P.texts[t] = { count: 0, kinds: {}, fonts: {}, samplePos: null }; }
    if (e) {
      e.count++; e.kinds[kind] = (e.kinds[kind] || 0) + 1;
      const f = String(ctx.font || ''); e.fonts[f] = (e.fonts[f] || 0) + 1;
      if (!e.samplePos) e.samplePos = [Math.round(x), Math.round(y), String(ctx.textAlign || ''), String(ctx.textBaseline || '')];
    }
    if (P.samples.length < P.maxSamples) {
      const c = ctx.canvas || null;
      P.samples.push({ k: kind, t: t.slice(0, 400), x: Math.round(x), y: Math.round(y), maxWidth: (maxWidth === undefined ? null : maxWidth), font: String(ctx.font || ''), align: String(ctx.textAlign || ''), baseline: String(ctx.textBaseline || ''), fill: String(ctx.fillStyle || '').slice(0, 50), canvas: c ? { id: String(c.id || ''), cls: (typeof c.className === 'string' ? c.className : '').slice(0, 80), w: c.width, h: c.height, ds: Object.assign({}, c.dataset || {}) } : null });
    }
  };
  try {
    const proto = CanvasRenderingContext2D.prototype;
    for (const kind of ['fillText', 'strokeText']) {
      const orig = proto[kind];
      if (orig && !orig.__canvasProbeWrapped) {
        const wrapper = function (text, x, y, maxWidth) {
          try { P.counts[kind]++; addText(kind, this, text, x, y, maxWidth); } catch (e) { if (P.errors.length < 30) P.errors.push(kind + ':' + e); }
          return orig.apply(this, arguments);
        };
        wrapper.__canvasProbeWrapped = true; proto[kind] = wrapper;
      }
    }
    const origMeasure = proto.measureText;
    if (origMeasure && !origMeasure.__canvasProbeWrapped) {
      const wrapper = function (text) {
        try { P.counts.measureText++; P.measureTotal++; const t = String(text); if (t.trim()) { let e = P.measure[t]; if (!e && Object.keys(P.measure).length < P.maxMeasureTexts) e = P.measure[t] = { count: 0, sampleFont: null, sampleCanvas: null }; if (e) { e.count++; if (!e.sampleFont) { e.sampleFont = String(this.font || ''); const c = this.canvas || null; e.sampleCanvas = c ? { id: String(c.id || ''), cls: (typeof c.className === 'string' ? c.className : '').slice(0, 80), w: c.width, h: c.height } : null; } } } } catch (e) { if (P.errors.length < 30) P.errors.push('measure:' + e); }
        return origMeasure.apply(this, arguments);
      };
      wrapper.__canvasProbeWrapped = true; proto.measureText = wrapper;
    }
  } catch (e) { P.errors.push('proto2d:' + e); }
  const hookGetContext = (proto, isOffscreen) => {
    try {
      const orig = proto.getContext;
      if (!orig || orig.__canvasProbeWrapped) return;
      const wrapper = function (type) {
        try {
          if (isOffscreen) P.counts.offscreenGetContext++; else P.counts.getContext++;
          if (type === '2d') P.counts.getContext2d++;
          if (P.contexts.length < P.maxContexts) { const c = this; P.contexts.push({ fn: isOffscreen ? 'OffscreenCanvas.getContext' : 'HTMLCanvasElement.getContext', type: String(type), id: String(c.id || ''), cls: (typeof c.className === 'string' ? c.className : '').slice(0, 100), w: c.width, h: c.height, ds: (c.dataset && !isOffscreen) ? Object.assign({}, c.dataset) : null }); }
        } catch (e) {}
        return orig.apply(this, arguments);
      };
      wrapper.__canvasProbeWrapped = true; proto.getContext = wrapper;
    } catch (e) { P.errors.push('getContext:' + e); }
  };
  hookGetContext(HTMLCanvasElement.prototype, false);
  if (typeof OffscreenCanvas !== 'undefined') { hookGetContext(OffscreenCanvas.prototype, true); try { if (typeof OffscreenCanvasRenderingContext2D !== 'undefined') { const p = OffscreenCanvasRenderingContext2D.prototype; for (const kind of ['fillText', 'strokeText']) { const orig = p[kind]; if (orig && !orig.__canvasProbeWrapped) { const wrapper = function (text, x, y, maxWidth) { try { P.counts[kind]++; addText(kind, this, text, x, y, maxWidth); } catch (e) {} return orig.apply(this, arguments); }; wrapper.__canvasProbeWrapped = true; p[kind] = wrapper; } } } } catch (e) { P.errors.push('offscreen2d:' + e); } }
})();
