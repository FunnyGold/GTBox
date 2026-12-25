import json,re,os,unicodedata,collections
p=r"E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch-win32-x64.zh-CN.gtbproj"
d=json.load(open(p,encoding="utf-8-sig")); segs=d["Segments"]
def norm(s): return re.sub(r"\s+"," ",unicodedata.normalize("NFKC",s or "")).strip()
g=collections.defaultdict(list)
for s in segs:
 if s.get("Original") and s.get("Translated") and s["Original"].strip()!=s["Translated"].strip(): g[norm(s["Original"])].append(s)
conf={k:v for k,v in g.items() if len(set(x["Translated"] for x in v))>1}
print("segments",len(segs),"uniqueNormOriginals",len(g),"conflictNormKeys",len(conf),"maxvariants",max((len(set(x['Translated'] for x in v)) for v in conf.values()),default=0))
for k,v in list(conf.items())[:18]:
 print("CONFLICT",repr(k[:90]),"n=",len(v),"variants=",len(set(x['Translated'] for x in v)))
 for x in v[:6]: print("   ",x.get("Kind"),repr(x.get("File","")[-45:]),repr(x.get("Translated","")[:80]))
# raw exact duplicates conflicting
gr=collections.defaultdict(list)
for s in segs:
 if s.get("Original") and s.get("Translated"): gr[s["Original"].strip()].append(s)
cr={k:v for k,v in gr.items() if len(set(x["Translated"] for x in v))>1}
print("rawExactConflict",len(cr))
# Excluded/failed
print("Excluded",sum(bool(s.get("Excluded")) for s in segs),"sameTrans",sum((s.get("Original") or "").strip()==(s.get("Translated") or "").strip() for s in segs))
# all template literals in extracted JS, classify missing
jsdir=os.path.join(os.environ["TEMP"],"sun-asar-r110")
tplrx=re.compile(r'`((?:\\.|[^`\\])*)`')
def unesc(s): return re.sub(r'\\(.)',r'\1',s)
known=set(norm(s["Original"]) for s in segs)
tot=[]; rows=[]
for fn in sorted(os.listdir(jsdir)):
 if not fn.endswith(".js"): continue
 txt=open(os.path.join(jsdir,fn),encoding="utf-8",errors="replace").read()
 for m in tplrx.finditer(txt):
  raw=m.group(1); s=re.sub(r"\s+"," ",unesc(raw)).strip()
  if len(s)<4: continue
  dyn='${' in raw or '.repeat(' in raw
  # literal text letters words
  if not re.search(r'[A-Za-z]{3,}',s): continue
  rows.append((fn,s,dyn,len(raw),m.start()))
print("all templates letters>=3:",len(rows),"dyn",sum(r[2] for r in rows))
miss=[r for r in rows if norm(r[1]) not in known]
print("template raw normalized not exact known",len(miss),"dyn among miss",sum(r[2] for r in miss))
for r in sorted(miss,key=lambda x:-x[3])[:35]: print("MISS tpl",r[0], "dyn" if r[2] else "static", repr(r[1][:160]))
# per-file missing dynamics for key bundles
for fn in ["RanchSystem-DEdHLsp6.js","CombatSystem-GdeOsoqG.js","CampaignStart-CRviVTJi.js","CampaignStorage-DUGaX7aD.js","StoryRunner-Ds7RlYC9.js","storyUI-B5IU0mBt.js","game-DadOw2v6.js","Travel-D_se24Rn.js","partyUI-BfqdOh6s.js","strings-blRHS0X4.js","ContentText-Gi3TUWWp.js"]:
 rr=[r for r in rows if r[0]==fn]; mm=[r for r in miss if r[0]==fn]; print("FILE",fn,"tpl",len(rr),"dynamic",sum(r[2] for r in rr),"miss",len(mm),"missdyn",sum(r[2] for r in mm))
