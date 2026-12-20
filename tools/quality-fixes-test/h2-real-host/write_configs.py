import json,os,sys
root=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host"
data=os.path.join(root,"data"); game=os.path.join(root,"games","H2MvReal")
os.makedirs(os.path.join(data,"projects"),exist_ok=True); os.makedirs(os.path.join(data,"logs"),exist_ok=True)
r2=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick-r2\data\settings.json"
s=json.load(open(r2,encoding="utf-8-sig"))
s.update({"RealtimeFallbackEnabled":False,"LocalServerPort":18971,"ProviderId":"openai","Concurrency":1,"BatchOverride":2,"TimeoutSeconds":30,"AutoCoverOnLaunch":False,"UpdateAutoCheck":False,"UpdateFeedUrl":"","UseGlossary":False,"CacheEnabled":False,"ContextScope":"off","LastGameId":"h2-mv-real","LastHostGameId":"h2-mv-real","InstallRuntimePlugin":True,"RetryCount":0,"EmbedAspect":"fit","UsagePromptTokensTotal":0,"UsageCompletionTokensTotal":0,"UsageRequestsTotal":0,"WindowWidth":1500,"WindowHeight":980})
for p in s["Providers"]:
    if p["Id"]=="openai":
        p.update({"Enabled":True,"ApiKey":"sk-local-fake-not-a-secret","BaseUrl":"http://127.0.0.1:18980/v1","Model":"fake-local-model","MaxCharsPerRequest":12000,"RequestsPerSecond":100})
    elif p["Id"]=="echo":
        p["Enabled"]=True
    else:
        p["Enabled"]=False; p["ApiKey"]=""; p["BaseUrl"]="http://127.0.0.1:9/disabled"
json.dump(s,open(os.path.join(data,"settings.json"),"w",encoding="utf-8"),ensure_ascii=False,indent=2)
lib=[{"Id":"h2-mv-real","ExePath":os.path.join(game,"Game.exe"),"RootDir":game,"EngineId":"mv","EngineName":"RPG Maker MV","Title":"H2 Real Host MV Sample","TitleTranslated":"","CoverPath":"","AddedAt":1797740000000,"LastLaunchAt":0,"Notes":"isolated copy from h2-realtime-spike/mv-sample (audio/movies omitted)","Favorite":False,"RunInJapanese":False,"TagIds":[]}]
json.dump(lib,open(os.path.join(data,"library.json"),"w",encoding="utf-8"),ensure_ascii=False,indent=2)
proj={"LastPatchBackupId":None,"GameId":"h2-mv-real","GameTitle":"H2 Real Host MV Sample","EngineId":"mv","SourceLang":"ja","TargetLang":"zh-CN","ProviderId":"openai","CreatedAt":1797740000000,"UpdatedAt":1797740000000,"Revision":1,"Segments":[{"Id":"seed-01","File":"www/data/Map001.json","Locator":"seed-dictionary-hit","Original":"これは既存の訳です。","Translated":"这是已有词典的译文。","Kind":"message","Speaker":"","Excluded":False,"Failed":False,"Error":""}]}
json.dump(proj,open(os.path.join(data,"projects","h2-mv-real.project.json"),"w",encoding="utf-8"),ensure_ascii=False,indent=2)
open(os.path.join(game,"Game.exe"),"wb").write(b"MZ")
print("configs written")
