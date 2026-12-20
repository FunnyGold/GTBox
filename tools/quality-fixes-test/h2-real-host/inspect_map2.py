import json,sys,io,re
sys.stdout=io.TextIOWrapper(sys.stdout.buffer,encoding="utf-8")
base=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\games\H2MvReal\www"
d=json.load(open(base+r"\data\Map001.json",encoding="utf-8-sig"))
ev=[e for e in d["events"] if e and e["id"]==7][0]
print("EV007 keys:",list(ev.keys())); pg=ev["pages"][0]; print("page keys:",list(pg.keys())); print(json.dumps(pg,ensure_ascii=True)[:900])
s=json.load(open(base+r"\data\System.json",encoding="utf-8-sig")); print("startMapId",s.get("startMapId"),"startX",s.get("startX"),"startY",s.get("startY"),"titleBgm",s.get("titleBgm"),"opt msg",s.get("opt",{}).get("messageWidth"))
print("--- events text summary ---")
for e in d["events"]:
    if not e: continue
    txt=[]
    for pg in e["pages"]:
        for c in pg["list"]:
            if c.get("code")==401:
                for p in c.get("parameters",[]):
                    if isinstance(p,str) and p.strip(): txt.append(p.strip())
    print(e["id"],repr(e.get("name")),[(pg.get("trigger")) for pg in e["pages"]]," | ".join(txt)[:110])
print("--- plugins ---")
txt=open(base+r"\js\plugins.js",encoding="utf-8-sig").read()
names=re.findall(r'"name":"([^"]+)"\s*,\s*"status":(\w+)',txt); print(len(names), names[:30])
