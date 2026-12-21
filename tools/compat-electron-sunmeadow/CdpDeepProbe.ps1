#requires -Version 5.1
# 只读 CDP 深度探针：Runtime/Log/Page.enable 收集事件 + 多个 Runtime.evaluate 读取 DOM/React/GTBox 状态。
# 由 run-electron-sunmeadow.ps1 在 -DeepProbe 时 dot-source；依赖 ElectronProbe.Cdp2（CdpProbe.cs）。
if (-not ('ElectronProbe.Cdp2' -as [type])) {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
}

function Get-DeepProbe {
    param([int]$Port, [int]$ListenMs = 1800)
    $out = [ordered]@{ at = (Get-Date -Format o); port = $Port; errors = @(); responseIds = @(); events = @(); eventCounts = [ordered]@{}; evaluations = [ordered]@{}; structure = $null; globals = $null; gtboxStatsRaw = $null; gtboxStats = $null; bodyText = $null; htmlSnippet = $null; summary = [ordered]@{} }
    $errs = New-Object System.Collections.ArrayList
    $raw = $null
    try { $raw = (Invoke-WebRequest -Uri "http://127.0.0.1:$Port/json/list" -UseBasicParsing -TimeoutSec 3).Content } catch { [void]$errs.Add("json/list: $($_.Exception.Message)"); $out.errors = @($errs); return $out }
    $targets = @($raw | ConvertFrom-Json)
    $page = $targets | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1
    if (-not $page) { [void]$errs.Add('no page target'); $out.errors = @($errs); return $out }

    $exprStruct = @'
JSON.stringify((function(){
  function rk(el){ try{return Object.keys(el).filter(function(k){return k.indexOf('__react')===0||k.indexOf('__vue')===0||k.indexOf('__ng')===0;});}catch(e){return [];} }
  var all=Array.from(document.querySelectorAll('*'));
  var tagCounts={}; all.forEach(function(e){tagCounts[e.tagName]=(tagCounts[e.tagName]||0)+1;});
  var ids=Array.from(document.querySelectorAll('[id]')).slice(0,80).map(function(e){return {tag:e.tagName,id:e.id,cls:String(e.className||'').slice(0,60),rk:rk(e),kids:e.children.length};});
  var canvases=Array.from(document.querySelectorAll('canvas')).map(function(c,i){var r=c.getBoundingClientRect();return {i:i,id:c.id,cls:String(c.className||'').slice(0,60),w:c.width,h:c.height,rw:Math.round(r.width),rh:Math.round(r.height),parent:c.parentElement?(c.parentElement.tagName+'#'+c.parentElement.id):'',visible:r.width>0&&r.height>0};});
  var tv=[]; var w=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT); var n;
  while(n=w.nextNode()){ var t=n.nodeValue; if(!t||!t.trim())continue; var p=n.parentElement; var r=p?p.getBoundingClientRect():null; var cs=p?getComputedStyle(p):null; var vis=!!(r&&r.width>0&&r.height>0&&cs&&cs.display!=='none'&&cs.visibility!=='hidden'); if(tv.length<260) tv.push({t:t.trim().slice(0,180),p:p?p.tagName:'',cls:p?String(p.className||'').slice(0,50):'',vis:vis,x:r?Math.round(r.left):0,y:r?Math.round(r.top):0}); }
  var scripts=Array.from(document.scripts).map(function(s){return {src:(s.src||'').slice(0,170),type:s.type||'',inline:(s.textContent||'').length};});
  var res=performance.getEntriesByType('resource').map(function(e){return e.name.slice(0,190);}).slice(0,100);
  var sh=all.filter(function(e){return e.shadowRoot;}).map(function(e){return e.tagName+'#'+e.id;});
  var bodyKeys=Object.keys(document.body).filter(function(k){return k.indexOf('__react')===0||k.indexOf('__vue')===0||k.indexOf('__gtb')===0;});
  var rootEl=document.getElementById('root')||document.getElementById('app')||document.getElementById('game');
  return {readyState:document.readyState,title:document.title,url:location.href,viewport:[innerWidth,innerHeight],dpr:devicePixelRatio,totalElements:all.length,tagCounts:tagCounts,ids:ids,canvases:canvases,shadowHosts:sh,scripts:scripts,resources:res,bodyKeys:bodyKeys,reactOnRoot:rootEl?rk(rootEl):[],reactOnBody:rk(document.body),rootId:rootEl?rootEl.id:null,rootTag:rootEl?rootEl.tagName:null,rootChildCount:rootEl?rootEl.children.length:null,rootHtmlLen:rootEl&&rootEl.outerHTML?rootEl.outerHTML.length:0,hasReactGlobal:(typeof window.React!=='undefined')||(typeof window.ReactDOM!=='undefined'),textNodes:tv};
})())
'@
    $exprHtml = @'
(function(){ var el=document.getElementById('root')||document.getElementById('app')||document.getElementById('game')||document.body; var h=el.outerHTML||''; return h.slice(0,7000); })()
'@
    $exprGlobals = @'
JSON.stringify({gtbox:typeof window.__gtbox,gtboxStats:typeof window.__gtboxStats,gtboxSetEnabled:typeof window.__gtboxSetEnabled,gtboxDict:typeof window.__gtboxDict,gtboxDictKeys:window.__gtboxDict?Object.keys(window.__gtboxDict).length:null,gtboxNorm:typeof window.__gtboxNorm,gtboxDispose:typeof window.__gtboxDispose,gtboxInstalled:!!(window.__gtbox&&window.__gtbox.installed),gtboxKeys:Object.keys(window).filter(function(k){return k.toLowerCase().indexOf('gtbox')>=0;}),reactGlobals:Object.keys(window).filter(function(k){return /^(React|ReactDOM|__REACT|PIXI|Phaser|PIXI|game|__game)/.test(k);}).slice(0,40)})
'@
    $exprStats = "typeof window.__gtboxStats==='function' ? window.__gtboxStats() : 'NO_GTBOX_STATS'"
    $exprBody = "document.body ? document.body.innerText.slice(0,5000) : ''"

    $msgs = New-Object System.Collections.ArrayList
    [void]$msgs.Add('{"id":1,"method":"Runtime.enable"}')
    [void]$msgs.Add('{"id":2,"method":"Log.enable"}')
    [void]$msgs.Add('{"id":3,"method":"Page.enable"}')
    function Add-EvalMsg([int]$Id, [string]$Expr) {
        $q = ConvertTo-Json -InputObject $Expr -Compress
        [void]$msgs.Add('{"id":' + $Id + ',"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}')
    }
    Add-EvalMsg 10 $exprStruct
    Add-EvalMsg 11 $exprHtml
    Add-EvalMsg 12 $exprGlobals
    Add-EvalMsg 13 $exprStats
    Add-EvalMsg 14 $exprBody

    try { $allRaw = [ElectronProbe.Cdp2]::Exchange([string]$page.webSocketDebuggerUrl, [string[]]$msgs.ToArray(), $ListenMs) } catch { [void]$errs.Add("Exchange: $($_.Exception.Message)"); $out.errors = @($errs); return $out }
    $eventCounts = @{}
    $events = New-Object System.Collections.ArrayList
    $respIds = New-Object System.Collections.ArrayList
    $evals = @{}
    foreach ($line in ($allRaw -split "`n")) {
        $line = $line.Trim(); if (-not $line) { continue }
        try { $node = $line | ConvertFrom-Json } catch { continue }
        if ($node.PSObject.Properties.Name -contains 'id') {
            [void]$respIds.Add([int]$node.id)
            if ($node.PSObject.Properties.Name -contains 'error') { [void]$errs.Add("CDP error id=$($node.id): $($node.error.message)") }
            elseif ([int]$node.id -ge 10) {
                if ($node.result.PSObject.Properties.Name -contains 'exceptionDetails') { [void]$errs.Add("eval exception id=$($node.id): $($node.result.exceptionDetails.text)") }
                if ($node.result.PSObject.Properties.Name -contains 'result' -and $node.result.result.PSObject.Properties.Name -contains 'value') { $evals[[int]$node.id] = [string]$node.result.result.value }
            }
            continue
        }
        if ($node.PSObject.Properties.Name -contains 'method') {
            $m = [string]$node.method
            if (-not $eventCounts.ContainsKey($m)) { $eventCounts[$m] = 0 }; $eventCounts[$m]++
            if ($m -eq 'Runtime.consoleAPICalled') {
                $argsText = @(); foreach ($a in $node.params.args) { if ($a.PSObject.Properties.Name -contains 'value') { $argsText += [string]$a.value } elseif ($a.PSObject.Properties.Name -contains 'description') { $argsText += [string]$a.description } else { $argsText += [string]$a.type } }
                [void]$events.Add([ordered]@{ method = $m; type = $node.params.type; text = ($argsText -join ' ') })
            } elseif ($m -eq 'Runtime.exceptionThrown') {
                $d = $node.params.exceptionDetails
                [void]$events.Add([ordered]@{ method = $m; text = [string]$d.text; url = [string]$d.url; line = $d.lineNumber; col = $d.columnNumber; description = [string]$d.exception.description })
            } elseif ($m -eq 'Log.entryAdded') {
                $en = $node.params.entry
                [void]$events.Add([ordered]@{ method = $m; level = $en.level; source = $en.source; text = $en.text; url = $en.url })
            } elseif ($m -eq 'Inspector.targetCrashed' -or $m -eq 'Runtime.executionContextDestroyed') {
                [void]$events.Add([ordered]@{ method = $m; text = ($node.params | ConvertTo-Json -Depth 3 -Compress) })
            }
        }
    }
    $out.eventCounts = $eventCounts; $out.events = @($events); $out.responseIds = @($respIds); $out.errors = @($errs)
    foreach ($k in $evals.Keys) { $out.evaluations[[string]$k] = $evals[$k] }
    if ($evals.ContainsKey(10)) { try { $out.structure = $evals[10] | ConvertFrom-Json } catch { [void]$errs.Add("structure parse: $($_.Exception.Message)") } }
    if ($evals.ContainsKey(11)) { $out.htmlSnippet = $evals[11] }
    if ($evals.ContainsKey(12)) { try { $out.globals = $evals[12] | ConvertFrom-Json } catch { [void]$errs.Add("globals parse: $($_.Exception.Message)") } }
    if ($evals.ContainsKey(13)) { $out.gtboxStatsRaw = $evals[13]; try { $out.gtboxStats = $evals[13] | ConvertFrom-Json } catch { } }
    if ($evals.ContainsKey(14)) { $out.bodyText = $evals[14] }
    $s = [ordered]@{}
    if ($out.structure) {
        $s.totalElements = $out.structure.totalElements
        $s.textNodeCountCaptured = @($out.structure.textNodes).Count
        $s.visibleTextNodes = @($out.structure.textNodes | Where-Object { $_.vis }).Count
        $s.markedTextNodes = @($out.structure.textNodes | Where-Object { $_.t -match 'GT测试|GT翻译|【测试】' } | ForEach-Object { $_.t })
        $s.canvases = @($out.structure.canvases).Count
        $s.visibleCanvases = @($out.structure.canvases | Where-Object { $_.visible }).Count
        $s.hasReact = ($out.structure.hasReactGlobal -or @($out.structure.reactOnRoot).Count -gt 0 -or @($out.structure.reactOnBody).Count -gt 0)
        $s.reactOnRoot = $out.structure.reactOnRoot; $s.reactOnBody = $out.structure.reactOnBody; $s.bodyKeys = $out.structure.bodyKeys
        $s.roots = @($out.structure.ids | Where-Object { $_.id -match 'root|app|game' } | Select-Object -First 12)
        $s.scripts = @($out.structure.scripts)
        $s.resources = @($out.structure.resources)
    }
    if ($out.globals) { $s.gtboxKeys = $out.globals.gtboxKeys; $s.gtboxInstalled = $out.globals.gtboxInstalled; $s.gtboxDictKeys = $out.globals.gtboxDictKeys; $s.gtboxStatsType = $out.globals.gtboxStats }
    if ($out.gtboxStats) { $s.stats = $out.gtboxStats }
    $s.consoleEventCount = @($events | Where-Object { $_.method -eq 'Runtime.consoleAPICalled' }).Count
    $s.exceptionEventCount = @($events | Where-Object { $_.method -eq 'Runtime.exceptionThrown' }).Count
    $s.logEventCount = @($events | Where-Object { $_.method -eq 'Log.entryAdded' }).Count
    $s.markedInBodyText = ($out.bodyText -match 'GT测试|GT翻译|【测试】')
    $out.summary = $s
    $out.errors = @($errs)
    return $out
}
