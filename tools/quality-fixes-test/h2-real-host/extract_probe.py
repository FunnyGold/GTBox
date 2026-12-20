import json
root=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\logs\probe.jsonl"
repo=r"E:\Downloads\DeepSeek\GTBox\tools\quality-fixes-test\h2-real-host\evidence\probe-key-events.jsonl"
keep=["trigger","trigger-error","msg","msg-end","oldtoken-send","oldtoken-result","window-error","unhandled-rejection","console-error"]
snaps=[]; evs=[]
for line in open(root,encoding="utf-8"):
    try: j=json.loads(line)
    except Exception: continue
    if j["ev"] in keep: evs.append(j)
    elif j["ev"]=="snap": snaps.append(j)
out=[]
# 每种状态只保留代表性快照（首尾 + 状态变化点）
prev=None; last=None
for i,s in enumerate(snaps):
    d=s["d"]; sig=(d.get("scene"),d.get("gt"),d.get("h2"),d.get("wrapped"),d.get("tokHash"),d.get("receipt",{}).get("wrapped") if d.get("receipt") else None)
    if sig!=prev:
        if last is not None and last is not s: out.append(("snapsym",last))
        out.append(("snapsym",s)); prev=sig
    last=s
out.append(("snapsym",last))
res=[]; used=set()
for idx,e in enumerate(evs): res.append((idx,e))
# 合并按时间排序：all kept events + transition snapshots
allrows=[(e["at"],0,e) for e in evs]+[(s["at"],1,s) for tag,s in out]
allrows.sort(key=lambda x:x[0])
with open(repo,"w",encoding="utf-8") as f:
    for at,kind,e in allrows: f.write(json.dumps(e,ensure_ascii=False)+"\n")
print("snaps total",len(snaps),"state-symbol snaps",len(out),"kept non-snap",len(evs),"written",len(allrows))
print("key msg reports:")
for e in evs:
    if e["ev"] in ("msg",) : print(e["at"],e["d"].get("n"),e["d"].get("dt"),repr(e["d"].get("text"))[:60],e["d"].get("requestsSent"),e["d"].get("responsesOk"),e["d"].get("restarts"),e["d"].get("applied"))
