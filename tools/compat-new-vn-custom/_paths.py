import os, json, shutil
root=r"E:\Other\Game\F95Zon"
targets={
 "brokensky": r"VN\[VN] BrokenSky-V0.7.1-win",
 "wife2wench": r"VN\[VN] FromWifetoWench-Ch.9.2-pc",
 "heroine": r"未玩\TheHeroine-0.1.6.5-pc",
 "kagachi": r"VN\[VN] Kagachi-Sama, I Will Comfort You - Remaster",
 "bakin": r"RPG\[RPG.AI汉化] 黄泉归来的索瓦蕾 黄泉下りのソワレ",
 "holedweller": r"未玩\HoleDweller44",
 "wifes": r"未玩\wifes_bedroom_v1.5_win",
 "club": r"玩一半\Club Bifrost",
 "millhaven": r"完结\Millhaven-v0.10.23-windows",
 "ruins": r"RPG\[RPG] The Ruins of Mist and a Lone Swordsman",
 "netoria": r"未玩\Netoria Tactics Revolution Femboy Carwyn Patch 2",
 "rux": r"RPG\[RPG.汉化] 鲁克斯利亚遗迹",
 "hent": r"RPG\[RPG] HeNTeRia Chronicles Chap.1",
}
out={}
for k,rel in targets.items():
    p=os.path.join(root,rel)
    info={"path":p,"exists":os.path.isdir(p)}
    if info["exists"]:
        top=[]
        total=0; n=0
        for dp,dn,fn in os.walk(p):
            for f in fn:
                try: total+=os.path.getsize(os.path.join(dp,f)); n+=1
                except: pass
            if dp==p:
                top=sorted(dn)+sorted([f+" [f]" for f in fn])
            # limit heavy walking for huge? keep
        info.update({"top":top,"files":n,"bytes":total,"MB":round(total/1048576,1)})
    out[k]=info
print(json.dumps(out,ensure_ascii=False,indent=1))
u=shutil.disk_usage(r"E:\\")
print("FREE_GB",round(u.free/2**30,1))
