  rec.arrival = { pos: [+pos.x.toFixed(3), +pos.z.toFixed(3)], routeDone, flags: pos.flags, dialogDetected }; save(); log('arrival', rec.arrival);
  const dialogOpen = x => !!x && /--dialog/.test(x.luRoot || '') && /is-open/.test(x.dlgClass || '');
  const targetInfo = async () => { try { const s = await ev(`JSON.stringify((function(){try{var r=window.__ranch;var t=r&&r.game&&r.game._target;return t?{kind:t.kind,npc:t.npc?t.npc.id:null,it:t.it?t.it.id:null,label:t.it?t.it.label:null}:null}catch(e){return {err:String(e)}})())`); return JSON.parse(s || 'null'); } catch { return null; } };
  const holdToward = async (vx, vz, ms) => { let ok = null, od = -1e9; for (const k of keys) { const dt = k.dx * vx + k.dz * vz; if (dt > od) { od = dt; ok = k; } } if (ok) await hold(ok.code, ok.key, ok.vk, ms); return ok; };
  await sleep(500); d = await getDom();
  let entered = false;
  // ---- Phase 1: real Enter at exit:door_house ----
  if (!dialogDetected && !dialogOpen(d)) {
    await holdToward(0, -1, 180); await sleep(300);
    let dor = await targetInfo(); log('door target after face north:', dor); rec.doorTarget = dor;
    const beforeEnter = await getState();
    const keyList = [['Enter', 'Enter', 13], ['Space', ' ', 32], ['KeyF', 'f', 70]];
    for (const [code, key, vk] of keyList) {
      const tk = await targetInfo();
      if (!tk || tk.kind !== 'exit') { log('target is not exit before key ' + code + ': ' + JSON.stringify(tk)); continue; }
      log('press real ' + code + ' for door target ' + JSON.stringify(tk));
      await tap(code, key, vk, 85); await sleep(300);
      for (let i = 0; i < 12; i++) {
        await sleep(350); d = await getDom();
        if (dialogOpen(d)) { entered = true; log('dialog opened after ' + code); break; }
        const s2 = await getState();
        if (s2.ready && Math.hypot(s2.x - beforeEnter.x, s2.z - beforeEnter.z) > 0.8) { entered = true; log('teleported after ' + code + ' to', s2.x.toFixed(2), s2.z.toFixed(2)); break; }
      }
      if (entered) break;
    }
    rec.enteredHouse = entered; save(); await shot('r10-after-enter');
    for (let i = 0; i < 16; i++) { if (dialogOpen(d)) break; await sleep(450); d = await getDom(); }
  }
  // ---- Phase 2: inside house, auto-meet or walk to present Claire ----
  if (!dialogOpen(d)) {
    await sleep(600);
    const innerRaw = await ev(`JSON.stringify((function(){try{var r=window.__ranch;var g=r.game;var a=[];g.npcs.forEach(function(n){if(n.present)a.push({id:n.id,name:n.name,x:n.position.x,z:n.position.z,ip:n.interactPoint?[n.interactPoint.x,n.interactPoint.z]:null,tr:n.talkRadius,vis:n.sprite?n.sprite.visible:null});});return {p:[g.player.position.x,g.player.position.z],npcs:a,region:g.region,wife:r.wife?r.wife.npc.id:null,helper:r.helper?{mode:r.helper.mode,here:r.helper.here}:null};}catch(e){return {err:String(e)}}})())`);
    let inner = null; try { inner = JSON.parse(innerRaw || 'null'); } catch { }
    log('inside state', inner); rec.insideState = inner;
    if (inner && inner.npcs && inner.npcs.length) {
      const n = inner.npcs.find(x => /claire/i.test((x.id || '') + (x.name || ''))) || inner.npcs[0];
      const nx = n.ip ? n.ip[0] : n.x, nz = n.ip ? n.ip[1] : n.z;
      log('walk to inside NPC', n.id, nx, nz);
      let p = await getState(); let stuckIn = 0;
      for (let i = 1; i <= 70; i++) {
        const dx = nx - p.x, dz = nz - p.z, dist = Math.hypot(dx, dz);
        d = await getDom(); if (dialogOpen(d)) break;
        if (dist <= 1.05) { log('near inside NPC dist=' + dist.toFixed(2)); break; }
        let ok = null, od = -1e9; for (const k of keys) { const dt = k.dx * dx + k.dz * dz; if (dt > od) { od = dt; ok = k; } }
        const spd = Math.hypot(ok.dx, ok.dz) / 300; const ms = Math.round(Math.max(120, Math.min(420, (dist / spd) * 0.72)));
        await hold(ok.code, ok.key, ok.vk, ms); await sleep(180); const np = await getState(); const movedBy = Math.hypot(np.x - p.x, np.z - p.z);
        rec.steps.push({ i: i + 200, inside: true, key: ok.name, ms, pos: [+np.x.toFixed(2), +np.z.toFixed(2)], dist: +Math.hypot(nx - np.x, nz - np.z).toFixed(2), movedBy: +movedBy.toFixed(3) });
        if (movedBy < 0.06) { stuckIn++; if (stuckIn >= 2) { const perp = keys.map(k => ({ k, dot: k.dx * (-dz) + k.dz * dx })).sort((a, b) => b.dot - a.dot)[0].k; await hold(perp.code, perp.key, perp.vk, 220); await sleep(180); stuckIn = 0; const nn = await getState(); if (nn.ready) { p = nn; continue; } } } else stuckIn = 0;
        if (stuckIn > 8) { log('inside stuck'); break; }
        p = np;
      }
      d = await getDom();
      if (!dialogOpen(d)) {
        p = await getState(); await holdToward(nx - p.x, nz - p.z, 200); await sleep(300);
        const tgt = await targetInfo(); log('inside NPC target after face:', tgt); rec.insideTarget = tgt;
        await tap('Space', ' ', 32, 85); await sleep(1100);
        for (let i = 0; i < 14; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); }
        if (!dialogOpen(d)) { await sleep(900); d = await getDom(); if (!dialogOpen(d)) { await tap('Space', ' ', 32, 85); await sleep(1100); for (let i = 0; i < 12; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); } } }
      }
    }
  }
  // ---- Phase 3: dialogue sessions (capture speaker/ask/choices + real click/Space) ----
  if (dialogOpen(d)) {
    await dialogLoop('session1', { clickBudget: 0, maxActions: 50 });
    await sleep(1000); let sa = await getState(); log('after session1 flags', sa.flags, 'pos', sa.x?.toFixed?.(2), sa.z?.toFixed?.(2)); rec.afterSession1 = { flags: sa.flags, pos: [sa.x, sa.z] }; await shot('r10-after-session1');
    if (sa.ready) { pos = sa; }
    if ((sa.flags || []).includes('met-claire')) {
      await sleep(600); await tap('Space', ' ', 32, 85); await sleep(1000);
      for (let i = 0; i < 14; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); }
      if (dialogOpen(d)) { await dialogLoop('session2', { clickBudget: 4, maxActions: 90 }); await sleep(800); } else log('no second dialog after Space');
      d = await getDom();
      if (!dialogOpen(d)) { await sleep(600); await tap('Space', ' ', 32, 85); await sleep(1000); for (let i = 0; i < 10; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); } if (dialogOpen(d)) await dialogLoop('session2-retry', { clickBudget: 4, maxActions: 90 }); }
    }
  } else { rec.errors.push('dialog not opened'); log('NO DIALOG (house door/inside Claire)'); await shot('r10-no-dialog'); }
  rec.finishedAt = new Date().toISOString(); rec.lastState = await getState(); rec.lastDom = await getDom();
  log('done flags', rec.lastState.flags, 'errors', rec.errors.length);
} catch (e) { rec.errors.push(String(e && e.stack || e)); log('FATAL', String(e && e.message || e)); try { rec.lastState = rec.lastState || null; } catch { } }
finally { try { rec.finishedAt = rec.finishedAt || new Date().toISOString(); save(); } catch { } try { ws?.close(); } catch { } }
