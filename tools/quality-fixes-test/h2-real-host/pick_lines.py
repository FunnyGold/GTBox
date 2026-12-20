import json,sys,io
sys.stdout=io.TextIOWrapper(sys.stdout.buffer,encoding="utf-8")
p=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\games\H2MvReal\www\data\Map001.json"
d=json.load(open(p,encoding="utf-8-sig"))
found=[]
for ev in d.get("events",[]):
    if not ev: continue
    for pg in ev.get("pages",[]):
        for cmd in pg.get("list",[]):
            if cmd.get("code")==401:
                for par in cmd.get("parameters",[]):
                    if isinstance(par,str) and len(par)>=10 and any("\u3040"<=c<="\u30ff" for c in par):
                        found.append(par)
print(len(found))
for s in found[:12]: print(repr(s))
print(json.load(open(r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\games\H2MvReal\www\package.json",encoding="utf-8-sig")))
