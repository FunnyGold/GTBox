import os, sys, subprocess, time, json
root=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host"
exe=sys.argv[1] if len(sys.argv)>1 else r"E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe"
env=os.environ.copy()
env["GTBOX_DATA_DIR"]=os.path.join(root,"data")
env["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"]="--remote-debugging-port=19222 --remote-allow-origins=*"
log=open(os.path.join(root,"logs","gtbox-stdout.log"),"a",encoding="utf-8")
p=subprocess.Popen([exe], cwd=os.path.dirname(exe), env=env, stdout=log, stderr=log, creationflags=subprocess.DETACHED_PROCESS|subprocess.CREATE_NEW_PROCESS_GROUP|subprocess.CREATE_NO_WINDOW)
open(os.path.join(root,"logs","gtbox.pid"),"w").write(str(p.pid))
print("launched pid",p.pid,"exe",exe,"envArgs=",env["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"])
