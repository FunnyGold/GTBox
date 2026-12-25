import os,re,json,struct,sys; sys.stdout.reconfigure(encoding="utf-8")
jsdir=os.path.join(os.environ["TEMP"],"sun-asar-r110")
proj=r"E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch-win32-x64.zh-CN.gtbproj"
d=json.load(open(proj,encoding="utf-8-sig")); origs=set(s.get("Original","").strip() for s in d["Segments"])
# list HTML entries from asar
ap=r"E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\resources\app.asar"
f=open(ap,"rb"); a,b1,c,dl=struct.unpack("<IIII",f.read(16)); hdr=json.loads(f.read(dl).decode("utf-8")); base=8+b1
htmls=[]
def walk(n,pre=""):
 for k,v in n.get("files",{}).items():
  path=pre+k
  if "files" in v: walk(v,path+"/")
  elif path.startswith("game/") and path.lower().endswith((".html",".htm")): htmls.append((v["size"],path,v["offset"]))
walk(hdr)
print("HTML entries:",len(htmls))
for sz,path,off in sorted(htmls,reverse=True)[:15]:
 f.seek(base+int(off)); txt=f.read(sz).decode("utf-8",errors="replace"); print("HTML",sz,path,"len",len(txt),"tags",txt.count("<"))
# dynamic templates in UI bundles, filter prose-ish static chunks
files=["RanchSystem-DEdHLsp6.js","CombatSystem-GdeOsoqG.js","CampaignStart-CRviVTJi.js","CampaignStorage-DUGaX7aD.js","StoryRunner-Ds7RlYC9.js","storyUI-B5IU0mBt.js","game-DadOw2v6.js","Travel-D_se24Rn.js","partyUI-BfqdOh6s.js","strings-blRHS0X4.js","ContentText-Gi3TUWWp.js","WeatherLook-BVKusSRm.js","evermere-D-C7xdwt.js","Party-C8Jcarbh.js"]
rx=re.compile(r'`((?:\\.|[^`\\])*)`')
def static_chunks(raw):
 return [c for c in re.split(r'\$\{[^{}]*(?:\{[^{}]*\}[^{}]*)*\}',raw)]
rows=[]
for fn in files:
 p=os.path.join(jsdir,fn)
 if not os.path.exists(p): continue
 txt=open(p,encoding="utf-8",errors="replace").read()
 for m in rx.finditer(txt):
  raw=m.group(1)
  if '${' not in raw: continue
  # skip typical code/GLSL
  if sum(raw.count(ch) for ch in '{};=') > max(12,len(raw)*0.08): continue
  chunks=static_chunks(raw); words=sum(len(re.findall(r"[A-Za-z]{2,}",c)) for c in chunks); letters=sum(c.isalpha() for c in raw); 
  if words<2 or letters<8: continue
  # must contain sentence-ish chunk with 2+ words and capitalized or punctuation
  good=[re.sub(r'\s+',' ',c).strip() for c in chunks if len(re.findall(r"[A-Za-z]{2,}",c))>=2]
  if not good: continue
  # skip if all chunks look code-ish
  if any(sym in raw for sym in ('function','=>','const ','let ','return ','.push','Math.')) and words<6: continue
  rows.append((fn,raw,good,m.start()))
print("DYNAMIC prose-ish templates:",len(rows),"uniq raw",len(set(r[1] for r in rows)))
seen=set(); n=0
for fn,raw,good,pos in rows:
 key=raw
 if key in seen: continue
 seen.add(key); n+=1
 if n<=55: print("DYN",fn,repr(raw[:230]))
# short UI templates missing exact project (len 2-5, alpha/colon)
print("--- short templates missing")
seen=set()
for fn in files:
 txt=open(os.path.join(jsdir,fn),encoding="utf-8",errors="replace").read()
 for m in rx.finditer(txt):
  raw=m.group(1); s=re.sub(r'\s+',' ',re.sub(r'\\(.)',r'\1',raw)).strip()
  if not (2<=len(s)<=5) or '${' in raw: continue
  if not re.search(r'[A-Za-z]{2,}',s): continue
  if re.search(r'[{};=<>\\]',s): continue
  if s in origs or ('${' in raw): continue
  if (fn,s) in seen: continue
  seen.add((fn,s))
  if len(seen)<=55: print("SHORT",fn,repr(s))

