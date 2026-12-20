import json,sys,io
sys.stdout=io.TextIOWrapper(sys.stdout.buffer,encoding="utf-8")
base=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\games\H2MvReal\www\data"
for mid in (2,3,4,5):
    d=json.load(open(base+f"\\Map{mid:03d}.json",encoding="utf-8-sig"))
    print("MAP",mid,"keys",len(d.get("events",[])),"tileset",d.get("tilesetId"),"note",repr(d.get("note",""))[:80])
    for e in d.get("events",[]):
        if e:
            txt=[]
            for pg in e["pages"]:
                for c in pg["list"]:
                    if c.get("code")==401: txt+= [p for p in c.get("parameters",[]) if isinstance(p,str)]
            print("  event",e["id"],e.get("name"),"xy",e.get("x"),e.get("y"),"triggers",[p.get("trigger") for p in e["pages"]],"txt", (" | ".join(txt))[:100])
