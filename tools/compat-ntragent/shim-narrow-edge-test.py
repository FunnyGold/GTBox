# -*- coding: utf-8 -*-
"""真实 Edge Chromium 验证收窄后的 WebViewMvBootSyncShim（只读源码抽取，127.0.0.1 临时 HTTP，隔离 Edge profile）。"""
import html, json, os, re, shutil, socket, subprocess, sys, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(ROOT, '..', '..'))
SRC = os.path.join(REPO, 'src', 'GTBox.Core', 'Runtime', 'MvMzInjector.cs')
EDGE = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
RUN = os.path.join(ROOT, 'runs', 'shim-narrow-edge')

with open(SRC, encoding='utf-8') as f:
    cs = f.read()
m = re.search(r'public const string WebViewMvBootSyncShim = """\r?\n(.*?)\r?\n""";', cs, re.S)
if not m:
    sys.exit('SHIM NOT FOUND')
SHIM = m.group(1)

PAGE = r'''<!doctype html><meta charset="utf-8"><body><pre id="out">PENDING</pre>
<script>
window.__rawArgs=[];
var __origOpen = XMLHttpRequest.prototype.open;
XMLHttpRequest.prototype.open=function(){
  window.__rawArgs.push({args:Array.prototype.slice.call(arguments).map(function(a){return a===undefined?'<undefined>':a;})});
  return __origOpen.apply(this, arguments);
};
</script>
<script>__SHIM__</script>
<script>
(async function(){
  var R=[];
  function check(name,cond,detail){ R.push((cond?'PASS ':'FAIL ')+name+(detail?' :: '+String(detail):'')); }
  function raw(i){ return window.__rawArgs[i] ? window.__rawArgs[i].args : null; }
  function isSync(args){ return !!args && args.length===3 && args[2]===false; }
  function isAsync(args){ return !!args && (args.length===2 || (args.length===3 && (args[2]===true || args[2]==='<undefined>'))); }
  var DataManager={};
  DataManager.loadDataFile=function(name,src,mode){
    var x=new XMLHttpRequest(); var url='data/'+src;
    if(mode==='asyncTrue') x.open('GET',url,true);
    else if(mode==='undefinedArg') x.open('GET',url,undefined);
    else if(mode==='post') x.open('POST',url);
    else if(mode==='fullurl') x.open('GET','http://127.0.0.1:'+location.port+'/data/'+src);
    else if(mode==='parent') x.open('GET','../data/'+src);
    else x.open('GET',url);
    return x;
  };
  function pluginRead(url){ var x=new XMLHttpRequest(); x.open('GET',url); return x; }
  function waitLoad(x,ms){
    return new Promise(function(resolve){
      var timer=setTimeout(function(){ resolve('timeout'); }, ms||3000);
      x.addEventListener('load',function(){ clearTimeout(timer); resolve('load'); });
      x.addEventListener('error',function(){ clearTimeout(timer); resolve('error'); });
      x.addEventListener('timeout',function(){ clearTimeout(timer); resolve('timeout'); });
    });
  }
  var a=DataManager.loadDataFile('$dataSystem','System.json'); var ai=0;
  var aArgs=raw(ai);
  check('a1 realEdge DataManager.loadDataFile栈 两参GET System 首次被同步', isSync(aArgs), JSON.stringify(aArgs));
  var rtThrew=null; try{ a.responseType='json'; }catch(e){ rtThrew=e.name; }
  check('a2 realEdge 同步XHR设responseType=json抛InvalidAccessError', rtThrew==='InvalidAccessError', rtThrew);
  a.send();
  var aTitle=null; try{ aTitle=JSON.parse(a.responseText).gameTitle; }catch(e){}
  check('a3 realEdge 同步send返回即完成 loaded System', a.readyState===4 && a.status===200 && aTitle==='全員寝取2', 'ready='+a.readyState+' status='+a.status+' title='+aTitle);

  var b=pluginRead('data/System.json'); var bi=1; var bArgs=raw(bi);
  check('b1 非loadDataFile栈 两参GET 同URL 保持异步', isAsync(bArgs), JSON.stringify(bArgs));
  var bErr=null; try{ b.responseType='json'; b.timeout=1000; }catch(e){ bErr=e.name+': '+e.message; }
  var bSendBefore4=false; var p=waitLoad(b,3000); b.send(); bSendBefore4=(b.readyState!==4); var br=await p;
  check('b2 非loadDataFile栈 responseType=json/timeout=1000 不抛且正常加载', !bErr && br==='load' && b.response && b.response.gameTitle==='全員寝取2', 'err='+bErr+' evt='+br+' before4='+bSendBefore4);

  var c=DataManager.loadDataFile('$dataActors','Actors.json'); var ci=2; var cArgs=raw(ci);
  var cThrew=false; try{ c.responseType='json'; }catch(e){ cThrew=true; }
  var t0=performance.now(); c.send(); var syncMs=performance.now()-t0; var cTitle=null; try{ cTitle=JSON.parse(c.responseText).ok; }catch(e){}
  check('a4 realEdge DataManager栈 Actors 首次同步（responseType受限且send返回即完成）', isSync(cArgs) && cThrew && c.readyState===4 && cTitle==='Actors.json', 'args='+JSON.stringify(cArgs)+' syncSendMs='+Math.round(syncMs)+' threw='+cThrew+' title='+cTitle);

  var d=DataManager.loadDataFile('$dataActors','Actors.json'); var di=3; var dArgs=raw(di);
  check('c1 同URL第二次DataManager调用保持异步(两参未被改)', isAsync(dArgs), JSON.stringify(dArgs));
  var dErr=null; try{ d.responseType='json'; d.timeout=1000; }catch(e){ dErr=e.name+': '+e.message; }
  var dSendBefore4=false; var dp=waitLoad(d,3000); var dt0=performance.now(); d.send(); var dReturnMs=performance.now()-dt0; dSendBefore4=(d.readyState!==4); var dr=await dp;
  check('c2 第二次同URL responseType=json/timeout=1000 不抛且异步加载', !dErr && dr==='load' && dSendBefore4 && d.response && d.response.ok==='Actors.json', 'err='+dErr+' evt='+dr+' before4='+dSendBefore4+' returnMs='+Math.round(dReturnMs));

  var e=DataManager.loadDataFile('$dataTilesets','Tilesets.json','asyncTrue'); var ei=4; var eArgs=raw(ei); var eErr=null;
  try{ e.responseType='json'; e.timeout=1000; }catch(ex){ eErr=ex.name+': '+ex.message; }
  var ep=waitLoad(e,3000); e.send(); var eBefore4=(e.readyState!==4); var er=await ep;
  check('d1 DataManager栈 显式async=true 不碰且responseType/timeout正常异步', eArgs && eArgs.length===3 && eArgs[2]===true && !eErr && er==='load' && eBefore4 && e.response && e.response.ok==='Tilesets.json', JSON.stringify(eArgs)+' err='+eErr+' evt='+er);

  var f=DataManager.loadDataFile('$dataCommonEvents','CommonEvents.json','undefinedArg'); var fi=5; var fArgs=raw(fi); var fErr=null;
  try{ f.responseType='json'; f.timeout=1000; }catch(ex){ fErr=ex.name+': '+ex.message; }
  var fp=waitLoad(f,3000); f.send(); var fr=await fp;
  // Edge 原生对显式第三参 undefined 的行为对照（不经 shim 修改）：只要求 shim 原样传递三参。
  var ctl=new XMLHttpRequest(); var ctlErr=null; try{ ctl.open('GET','data/CommonEvents.json',undefined); ctl.responseType='json'; ctl.timeout=1000; }catch(ex){ ctlErr=ex.name; }
  var d2ok=fArgs && fArgs.length===3 && fArgs[2]==='<undefined>' && ((ctlErr==='InvalidAccessError' && fErr && fErr.indexOf('InvalidAccessError')===0) || (!ctlErr && !fErr && fr==='load' && f.response && f.response.ok==='CommonEvents.json'));
  check('d2 DataManager栈 三参undefined 原样不碰（与Edge原生行为一致）', d2ok, JSON.stringify(fArgs)+' err='+fErr+' nativeCtlErr='+ctlErr+' evt='+fr);

  var g=DataManager.loadDataFile('$dataSystem','System.json','post'); var gi=7; var gArgs=raw(gi); var gErr=null;
  try{ g.responseType='json'; g.timeout=1000; }catch(ex){ gErr=ex.name+': '+ex.message; }
  check('d3 DataManager栈 POST 不碰且responseType/timeout正常', gArgs && gArgs.length===2 && !gErr, JSON.stringify(gArgs)+' err='+gErr);

  var h=DataManager.loadDataFile('$dataMap','Map001.json'); var hi=8; var hArgs=raw(hi); var hErr=null;
  try{ h.responseType='json'; h.timeout=1000; }catch(ex){ hErr=ex.name+': '+ex.message; }
  var hp=waitLoad(h,3000); h.send(); var hBefore4=(h.readyState!==4); var hr=await hp;
  check('d4 DataManager栈 地图Map001.json 不碰且异步', isAsync(hArgs) && !hErr && hr==='load' && hBefore4 && h.response && h.response.ok==='Map001.json', JSON.stringify(hArgs)+' err='+hErr+' evt='+hr);

  var i1=DataManager.loadDataFile('x','custom.json'); var ii=9; var iArgs=raw(ii);
  check('d5 非启动DB白名单 custom.json 不碰', isAsync(iArgs), JSON.stringify(iArgs));
  var j=DataManager.loadDataFile('x','System.json','fullurl'); var ji=10; var jArgs=raw(ji);
  check('d6 完整URL 不碰', isAsync(jArgs), JSON.stringify(jArgs));
  var k=DataManager.loadDataFile('x','System.json','parent'); var ki=11; var kArgs=raw(ki);
  check('d7 ../data 不碰', isAsync(kArgs), JSON.stringify(kArgs));

  var frameResult=await new Promise(function(resolve){
    var fr=document.createElement('iframe'); fr.src='/frame.html';
    function onMsg(ev){ if(ev.data && ev.data.__frameTest){ window.removeEventListener('message',onMsg); resolve(ev.data); } }
    window.addEventListener('message',onMsg);
    document.body.appendChild(fr);
    setTimeout(function(){ resolve({timeout:true}); },3000);
  });
  check('e1 iframe(top!==window) 不安装不同步', frameResult && frameResult.args && frameResult.args.length===2 && frameResult.args[2]!==false, JSON.stringify(frameResult));

  var pass=R.filter(function(x){return x.indexOf('PASS ')===0;}).length;
  var fail=R.filter(function(x){return x.indexOf('FAIL ')===0;}).length;
  document.getElementById('out').textContent=JSON.stringify({pass:pass,fail:fail,results:R});
})().catch(function(e){ document.getElementById('out').textContent=JSON.stringify({fatal:String(e && e.stack || e)}); });
</script></body>'''

FRAME = r'''<!doctype html><meta charset="utf-8"><script>
window.__rawArgs=[]; var __origOpen=XMLHttpRequest.prototype.open;
XMLHttpRequest.prototype.open=function(){ window.__rawArgs.push(Array.prototype.slice.call(arguments).map(function(a){return a===undefined?'<undefined>':a;})); return __origOpen.apply(this,arguments); };
</script><script>__SHIM__</script><script>
var DataManager={}; DataManager.loadDataFile=function(n,s){ var x=new XMLHttpRequest(); x.open('GET','data/'+s); return x; };
var x=DataManager.loadDataFile('$dataSystem','System.json');
window.parent.postMessage({__frameTest:true,args:window.__rawArgs[0]||null}, '*');
</script>'''


class Handler(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *args):
        pass
    def _send(self, code, body, ctype='application/json; charset=utf-8'):
        data = body.encode('utf-8') if isinstance(body, str) else body
        self.send_response(code)
        self.send_header('Content-Type', ctype)
        self.send_header('Content-Length', str(len(data)))
        self.send_header('Cache-Control', 'no-store')
        self.send_header('Connection', 'close')
        self.end_headers()
        self.wfile.write(data)
    def do_GET(self):
        path = self.path.split('?')[0]
        if path == '/test.html':
            return self._send(200, PAGE.replace('__SHIM__', SHIM), 'text/html; charset=utf-8')
        if path == '/frame.html':
            return self._send(200, FRAME.replace('__SHIM__', SHIM), 'text/html; charset=utf-8')
        if path.startswith('/data/') and path.endswith('.json'):
            name = path[len('/data/'):]
            if name in ('Actors.json', 'Map001.json'):
                time.sleep(0.30)  # 证明异步 send() 立刻返回、同步 send() 阻塞等待
            elif name in ('Tilesets.json', 'CommonEvents.json'):
                time.sleep(0.08)
            body = json.dumps({'gameTitle': '全員寝取2', 'ok': name})
            return self._send(200, body)
        return self._send(404, 'not found', 'text/plain')
    def do_POST(self):
        return self._send(200, '{"ok":"post"}')


def main():
    try:
        sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    except Exception:
        pass
    if not os.path.isfile(EDGE):
        sys.exit('EDGE NOT FOUND: ' + EDGE)
    if os.path.isdir(RUN):
        shutil.rmtree(RUN)
    os.makedirs(RUN)
    profile = os.path.join(RUN, 'edge-profile')
    srv = ThreadingHTTPServer(('127.0.0.1', 0), Handler)
    port = srv.server_address[1]
    th = threading.Thread(target=srv.serve_forever, daemon=True)
    th.start()
    url = f'http://127.0.0.1:{port}/test.html'
    args = [EDGE, '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-extensions',
            '--disable-background-networking', '--disable-sync', '--disable-component-update', '--disable-features=msEdgeSidebarV2',
            f'--user-data-dir={profile}', '--virtual-time-budget=12000', '--dump-dom', url]
    try:
        cp = subprocess.run(args, capture_output=True, timeout=90, creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
        out = cp.stdout.decode('utf-8', 'replace')
        err = cp.stderr.decode('utf-8', 'replace')
        with open(os.path.join(RUN, 'edge-stdout.html'), 'w', encoding='utf-8') as f:
            f.write(out)
        with open(os.path.join(RUN, 'edge-stderr.txt'), 'w', encoding='utf-8') as f:
            f.write(err)
        m = re.search(r'<pre id="out">(.*?)</pre>', out, re.S)
        if not m:
            print('NO RESULT PRE; stdout head:', out[:800], 'stderr tail:', err[-800:])
            return 2
        txt = html.unescape(m.group(1))
        try:
            data = json.loads(txt)
        except Exception:
            print('RAW RESULT:', txt[:2000])
            return 2
        if 'results' not in data:
            print('FATAL:', txt)
            return 2
        for line in data['results']:
            print(line)
        print(f"SUMMARY pass={data['pass']} fail={data['fail']} edge={EDGE}")
        with open(os.path.join(RUN, 'result.json'), 'w', encoding='utf-8') as f:
            json.dump(data, f, ensure_ascii=False, indent=1)
        return 0 if data['fail'] == 0 else 1
    finally:
        try:
            srv.shutdown()
        except Exception:
            pass
        # 只清理本次隔离 profile 的 msedge 进程（命令行含 RUN 路径才杀）
        try:
            ps = subprocess.run(['powershell.exe', '-NoProfile', '-Command',
                f"Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | Where-Object {{ $_.CommandLine -like '*{RUN}*' }} | ForEach-Object {{ Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }}"],
                capture_output=True, timeout=20, creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
        except Exception:
            pass


if __name__ == '__main__':
    sys.exit(main())
