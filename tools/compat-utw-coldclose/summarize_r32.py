import json, os, shutil
audit = r"H:\File\DeepSeek\gtbox-audit-20261223\evidence"
outdir = r"H:\File\DeepSeek\GTBox\tools\compat-utw-coldclose\evidence"
for tag, key in (("r32warm", "utw_kuro-h18745-r32warm"), ("r32warm2", "utw_kuro-h18745-r32warm2")):
    base = os.path.join(audit, key)
    r = json.load(open(os.path.join(base, "result.json"), encoding="utf-8-sig"))
    c = r.get("close", {}); samples = c.get("samples", [])
    trans=[]; prev=None; utw_count=0
    for s in samples:
        u=[x for x in (s.get("utwProcs") or []) if str(x.get("name","")).lower().startswith("utw_gothic")]
        if u: utw_count+=1
        cur=[(x.get("pid"),x.get("ppid"),x.get("threads"),x.get("cpuSec"),x.get("wsMB"),x.get("responding")) for x in u]
        if cur!=prev:
            trans.append({"ms":s.get("ms"),"mainIsForeground":s.get("mainIsForeground"),"hostProcAlive":s.get("hostProcAlive"),"utw":cur}); prev=cur
    summary={"round":tag,"close":{k:c.get(k) for k in ("action","actionAt","gameGoneMs","actualGameGoneMs","hostGoneMs","mainForegroundMs","returnedToMain","observeMs")},"embeddedAtSec":(r.get("embedded") or {}).get("atSec"),"sampleCount":len(samples),"nonMainFgSamples":sum(1 for s in samples if not s.get("mainIsForeground")),"hostDeadSamples":sum(1 for s in samples if not s.get("hostProcAlive")),"utwOnlySampleCount":utw_count,"utwTransitions":trans,"after":{k:r.get("after",{}).get(k) for k in ("observedAt","appAlive","appPid","oldHostWindowsAlive","hostVisibleTitles","residualGameProcesses","namedGameProcesses")},"afterUtwProcesses":[x for x in (r.get("after",{}).get("utwProcesses") or []) if str(x.get("Name","")).lower().startswith("utw_gothic")],"finally":r.get("finally"),"dirAudit":r.get("dirAudit"),"hLog":open(os.path.join(base,"gtbox-final.log"),encoding="utf-8-sig").read().splitlines()}
    with open(os.path.join(outdir,f"{tag}-summary.json"),"w",encoding="utf-8") as f: json.dump(summary,f,ensure_ascii=False,indent=2)
    shutil.copyfile(os.path.join(base,"gtbox-final.log"),os.path.join(outdir,f"gtbox-{tag}-final.log"))
    shutil.copyfile(os.path.join(base,"timeline.txt"),os.path.join(outdir,f"timeline-{tag}.txt"))
    print(tag, "embeddedAtSec", summary["embeddedAtSec"], "close", summary["close"], "trans", trans[:3], "samples", len(samples), "utwOnly", utw_count, "afterUtw", len(summary["afterUtwProcesses"]), "finally", summary["finally"], "dir", {k:(r.get("dirAudit") or {}).get(k) for k in ("beforeCount","afterCount","changedCount","removedCount")})
    print(" hlog last", summary["hLog"][-2:])
