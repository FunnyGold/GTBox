import os, json, re
root=r"E:\Other\Game\F95Zon"
out={}
for k,rel in [("brokensky",r"VN\[VN] BrokenSky-V0.7.1-win"),("wife2wench",r"VN\[VN] FromWifetoWench-Ch.9.2-pc"),("heroine",r"未玩\TheHeroine-0.1.6.5-pc")]:
    p=os.path.join(root,rel); g=os.path.join(p,"game"); r={}
    rpy=[]; rpyc=[]; others=[]
    for dp,dn,fn in os.walk(g):
        for f in fn:
            relp=os.path.relpath(os.path.join(dp,f),g)
            if f.endswith(".rpy"): rpy.append(relp)
            elif f.endswith(".rpyc"): rpyc.append(relp)
            else: others.append(relp)
    r["rpy"]=sorted(rpy); r["rpyc_count"]=len(rpyc); r["rpyc_dirs"]=sorted(set(os.path.dirname(x) for x in rpyc)); r["non_script_files"]=sorted(others)[:30]
    sizes=[]
    for x in sorted(rpy):
        t=open(os.path.join(g,x),encoding="utf-8",errors="replace").read()
        for pat in [r"gui\.init\([^\n]*",r"config\.screen_width\s*=\s*\d+",r"config\.screen_height\s*=\s*\d+",r"define config\.name\s*=\s*[^\n]*",r"build\.name\s*=\s*[^\n]*"]:
            for mm in re.findall(pat,t)[:2]: sizes.append(x+": "+mm[:140])
    r["hits"]=sizes[:25]
    # tl dirs
    tl=os.path.join(g,"tl"); r["tl_dirs"]=sorted(os.listdir(tl))[:10] if os.path.isdir(tl) else []
    out[k]=r
print(json.dumps(out,ensure_ascii=False,indent=1))
