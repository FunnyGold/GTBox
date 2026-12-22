  // ---- walk farm → east stairs(14,12-13) → raised terrace → house front (10,10.2) ----
  // farm.json: house terrace h4 (z4..11, x3..19); stairs '^' at x13..15,z12..13, only ramp from ground h2; direct north at x10 blocked by cliff.
  const waypoints = [
    { x: 11.80, z: 14.00, name: 'south-of-lamppost' },
    { x: 14.00, z: 14.15, name: 'stairs-foot' },
    { x: 14.00, z: 11.40, name: 'terrace-top' },
    { x: 10.00, z: 10.20, name: 'house-door-front' }
  ];
  let pos = await getState(); let dialogDetected = false; let stepNo = 0; let routeDone = false;
  outerWalk:
  for (let wi = 0; wi < waypoints.length; wi++) {
    const wp = waypoints[wi]; let localStuck = 0; let reached = false;
    log('route →', wi, wp.name, wp.x, wp.z, 'from', pos.x.toFixed(2), pos.z.toFixed(2));
    for (let s = 1; s <= 50; s++) {
      stepNo++;
      const dx = wp.x - pos.x, dz = wp.z - pos.z, dist = Math.hypot(dx, dz);
      const dd = await getDom();
      if (dd && /--dialog/.test(dd.luRoot || '') && /is-open/.test(dd.dlgClass || '')) { dialogDetected = true; log('dialog auto-opened during walk step', stepNo, 'pos', pos.x.toFixed(2), pos.z.toFixed(2)); break outerWalk; }
      if (dist < 0.28) { reached = true; log('waypoint reached', wi, wp.name, 'pos', pos.x.toFixed(2), pos.z.toFixed(2)); break; }
      let best = null, bestDot = -1e9; for (const k of keys) { const dot = k.dx * dx + k.dz * dz; if (dot > bestDot) { bestDot = dot; best = k; } }
      const spd = Math.hypot(best.dx, best.dz) / 300; if (spd < 0.0002) throw new Error('invalid calibration speed');
      const ms = Math.round(Math.max(110, Math.min(420, (dist / spd) * 0.72)));
      await hold(best.code, best.key, best.vk, ms); await sleep(170);
      const np = await getState(); if (!np.ready) break;
      const movedBy = Math.hypot(np.x - pos.x, np.z - pos.z);
      const st = { i: stepNo, wp: wi, wpName: wp.name, at: new Date().toISOString(), key: best.name, ms, from: [+pos.x.toFixed(3), +pos.z.toFixed(3)], to: [+np.x.toFixed(3), +np.z.toFixed(3)], distBefore: +dist.toFixed(3), movedBy: +movedBy.toFixed(3) };
      rec.steps.push(st);
      if (stepNo % 3 === 0 || movedBy < 0.06) log('walk', stepNo, 'wp' + wi + ':' + wp.name, best.name, ms + 'ms', 'pos', np.x.toFixed(2), np.z.toFixed(2), 'dist', Math.hypot(wp.x - np.x, wp.z - np.z).toFixed(2), 'moved', movedBy.toFixed(2));
      if (movedBy < 0.06) {
        localStuck++;
        if (localStuck >= 2) {
          const perp = keys.map(k => ({ k, dot: k.dx * (-dz) + k.dz * dx })).sort((a, b) => b.dot - a.dot)[0].k;
          log('stuck at ' + wp.name + '; perpendicular nudge ' + perp.name);
          await hold(perp.code, perp.key, perp.vk, 200); await sleep(180); localStuck = 0;
          const nn = await getState(); if (nn.ready) pos = nn;
          if (localStuck > 6) break;
        }
      } else localStuck = 0;
      pos = np; if (stepNo % 5 === 0) save();
    }
    if (wi === waypoints.length - 1 && reached) routeDone = true;
    if (wi === waypoints.length - 1 && !reached) log('door-front waypoint not reached; pos', pos.x.toFixed(2), pos.z.toFixed(2));
  }
  rec.route = { routeDone, pos: [+pos.x.toFixed(3), +pos.z.toFixed(3)], dialogDetected, waypoints }; save(); log('route end', rec.route);
