import json,os,copy,shutil
root=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host"
data=os.path.join(root,"data")
lib=json.load(open(os.path.join(data,"library.json"),encoding="utf-8-sig"))
a=[g for g in lib if g["Id"]=="h2-mv-real"][0]
b=copy.deepcopy(a); b["Id"]="h2-mv-real-b"; b["Title"]="H2 Real Host MV Sample B"; b["Notes"]="second host same isolated copy, id h2-mv-real-b"
lib=[a,b] if not any(g.get("Id")=="h2-mv-real-b" for g in lib) else lib
json.dump(lib,open(os.path.join(data,"library.json"),"w",encoding="utf-8"),ensure_ascii=False,indent=2)
p=json.load(open(os.path.join(data,"projects","h2-mv-real.project.json"),encoding="utf-8-sig"))
p["GameId"]="h2-mv-real-b"; p["GameTitle"]="H2 Real Host MV Sample B"
json.dump(p,open(os.path.join(data,"projects","h2-mv-real-b.project.json"),"w",encoding="utf-8"),ensure_ascii=False,indent=2)
print("library ids:",[g["Id"] for g in lib]); print("projects:",os.listdir(os.path.join(data,"projects")))
