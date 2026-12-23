import json, os, shutil
audit = r"H:\File\DeepSeek\gtbox-audit-20261223\evidence"
outdir = r"H:\File\DeepSeek\GTBox\tools\compat-utw-coldclose\evidence"
for tag, key in (("r31zein", "utw_zein-h18745-r31zein"), ("r31zein2", "utw_zein-h18745-r31zein2")):
    base = os.path.join(audit, key)
    r = json.load(open(os.path.join(base, "result.json"), encoding="utf-8-sig"))
    c = r.get("close", {})
    samples = c.get("samples", [])
    trans = []
    prev = None
    utw_count = 0
    for s in samples:
        u = [x for x in (s.get("utwProcs") or []) if str(x.get("name", "")).lower().startswith("utw_gothic")]
        if u: utw_count += 1
        cur = [(x.get("pid"), x.get("ppid"), x.get("threads"), x.get("cpuSec"), x.get("wsMB"), x.get("responding"), x.get("path")) for x in u]
        if cur != prev:
            trans.append({"ms": s.get("ms"), "mainIsForeground": s.get("mainIsForeground"), "hostProcAlive": s.get("hostProcAlive"), "utw": [dict(zip(["pid","ppid","threads","cpuSec","wsMB","responding","path"], row)) for row in cur]})
            prev = cur
    summary = {
        "round": tag,
        "close": {k: c.get(k) for k in ("action","actionAt","gameGoneMs","actualGameGoneMs","hostGoneMs","mainForegroundMs","returnedToMain","observeMs")},
        "embedded": r.get("embedded"),
        "sampleCount": len(samples),
        "nonMainFgSamples": sum(1 for s in samples if not s.get("mainIsForeground")),
        "hostDeadSamples": sum(1 for s in samples if not s.get("hostProcAlive")),
        "utwOnlySampleCount": utw_count,
        "utwTransitions": trans,
        "after": {k: r.get("after", {}).get(k) for k in ("observedAt","appAlive","appPid","appPath","oldHostWindowsAlive","hostVisibleTitles","residualGameProcesses","namedGameProcesses")},
        "afterUtwProcesses": [x for x in (r.get("after", {}).get("utwProcesses") or []) if str(x.get("Name","")).lower().startswith("utw_gothic")],
        "finally": r.get("finally"),
        "dirAudit": r.get("dirAudit"),
        "hLog": open(os.path.join(base, "gtbox-final.log"), encoding="utf-8-sig").read().splitlines(),
    }
    with open(os.path.join(outdir, f"{tag}-summary.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)
    shutil.copyfile(os.path.join(base, "gtbox-final.log"), os.path.join(outdir, f"gtbox-{tag}-final.log"))
    shutil.copyfile(os.path.join(base, "timeline.txt"), os.path.join(outdir, f"timeline-{tag}.txt"))
    print(tag, "close", summary["close"], "transitions", trans[:6], "samples", len(samples), "nonMainFg", summary["nonMainFgSamples"], "hostDead", summary["hostDeadSamples"])
    print(" afterUtw", summary["afterUtwProcesses"], "finally", summary["finally"], "dirAudit", {k: (r.get("dirAudit") or {}).get(k) for k in ("beforeCount","afterCount","changedCount","removedCount")})
    print(" hLog lines", len(summary["hLog"]), "first3", summary["hLog"][:3], "last3", summary["hLog"][-3:])
