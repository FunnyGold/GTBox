(function(){'use strict';
var RELEASE_BASE='https://apk.mtool.app/releases';
var WORK_DIR='.mtupd';
var ZIP_ROOT='MTool/Tool/';
var MAX_ATTEMPT_PER_CRC=0x2;
var DOWNLOAD_CONNECTIONS=0x4;
var DOWNLOAD_CHUNK_SIZE=0x8*0x400*0x400;
var CORE_APPLY_BAT='mtoolCoreApply.bat';
var NOTE_NAME='UPDATE-FAILED-README.txt';
function nodeRequire(name){
return require(name);
}function fsMod(){
return nodeRequire('fs');
}function pathMod(){
return nodeRequire('path');
}function hasSupportKey(){try{
return fsMod()['existsSync']('www/supportKey');
}catch(e){
return![];
}}function manualTipText(){var paid=hasSupportKey();
return'主体版本已更新，需要重新下载完整客户端。\x0a'+'解压后直接「覆盖」到当前目录即可\x20——\x20不要删除旧目录，也不要解压到新文件夹。\x0a'+(paid?'安装包内不含\x20配置\x20/\x20授权\x20文件，覆盖不会丢失\x20配置\x20/\x20游戏库\x20/\x20存档备份\x20/\x20付费状态。\x0a你已是付费版：用官网的公开包覆盖同样不影响付费状态，也可以从你付费的平台获取你的私人下载地址。\x0a':'安装包内不含配置文件，覆盖不会丢失\x20配置\x20/\x20游戏库\x20/\x20存档备份。\x0a')+'https://mtool.app\x0a\x0a'+'The\x20main\x20runtime\x20has\x20been\x20updated.\x20A\x20full\x20client\x20re-download\x20is\x20required.\x0a'+'Extract\x20it\x20directly\x20OVER\x20your\x20current\x20folder\x20—\x20do\x20not\x20delete\x20the\x20old\x20folder,\x20and\x20do\x20not\x20extract\x20into\x20a\x20new\x20one.\x0a'+(paid?'The\x20package\x20contains\x20no\x20config\x20or\x20activation\x20files,\x20so\x20overwriting\x20keeps\x20your\x20settings,\x20game\x20library,\x20save\x20backups\x20and\x20paid\x20status.\x0aYou\x20are\x20on\x20a\x20paid\x20build:\x20overwriting\x20with\x20the\x20public\x20package\x20from\x20the\x20site\x20will\x20not\x20affect\x20your\x20paid\x20status.\x20You\x20can\x20also\x20get\x20your\x20private\x20download\x20link\x20from\x20the\x20platform\x20you\x20paid\x20on.\x0a':'The\x20package\x20contains\x20no\x20config\x20files,\x20so\x20overwriting\x20keeps\x20your\x20settings,\x20game\x20library\x20and\x20save\x20backups.\x0a')+'https://mtool.app';
}var tipStatusEl=null;
function paintTip(msg,onRetry){try{document['open']();
document['write']('<!DOCTYPE\x20html><html><head><meta\x20charset=\x22utf-8\x22><meta\x20name=\x22viewport\x22\x20content=\x22width=device-width,initial-scale=1\x22><title>Notice</title><style>html,body{
margin:0;
padding:0;
height:100%;
background:#111;
color:#eee;
font:16px/1.6\x20sans-serif}body{
display:flex;
align-items:center;
justify-content:center;
padding:24px;
box-sizing:border-box;
text-align:center}.tip-wrap{
max-width:640px}.tip-msg{
white-space:pre-wrap;
word-break:break-word;
margin-bottom:20px}.tip-status{
min-height:1.6em;
margin-bottom:16px;
color:#9aa0a8;
font-size:14px}button{
appearance:none;
border:0;
border-radius:6px;
padding:10px\x2028px;
margin:0\x206px;
font:16px/1.4\x20sans-serif;
background:#3a7afe;
color:#fff;
cursor:pointer}button:active{
opacity:.85}button:disabled{
opacity:.5;
cursor:default}button.secondary{
background:rgba(180,188,200,.16);
color:#b8bdc4}</style></head><body></body></html>');
document['close']();
var wrap=document['createElement']('div');
wrap['className']='tip-wrap';
var tip=document['createElement']('div');
tip['className']='tip-msg';
tip['textContent']=msg;
wrap['appendChild'](tip);
var status=document['createElement']('div');
status['className']='tip-status';
wrap['appendChild'](status);
tipStatusEl=status;
if(onRetry){var retryBtn=document['createElement']('button');
retryBtn['type']='button';
retryBtn['textContent']='重试\x20/\x20Retry';
retryBtn['onclick']=function(){
retryBtn['disabled']=!![];
onRetry();
};
wrap['appendChild'](retryBtn);
}var btn=document['createElement']('button');
btn['type']='button';
btn['className']=onRetry?'secondary':'';
btn['textContent']='关闭\x20/\x20Close';
btn['onclick']=function(){try{
window['close']();
}catch(e){
}try{
nodeRequire('nw.gui')['Window']['get']()['close'](!![]);
}catch(e){
}};
wrap['appendChild'](btn);
document['body']['appendChild'](wrap);
}catch(e){
}}function showTip(msg){paintTip(msg);
try{
alert(msg);
}catch(e){
}}var ui={'ok':![],'init':function(){try{this['title']=document['getElementById']('PLaunchTitle');
this['hint']=document['getElementById']('PLaunchHint');
this['status']=document['getElementById']('PLaunchStatus');
this['slot']=document['getElementById']('makeReqsCnt_MTOOL');
this['button']=document['getElementById']('PLaunchClicktoExit');
this['ok']=!!(this['title']&&this['status']);
}catch(e){
this['ok']=![];
}return this['ok'];
},'begin':function(onManual){if(!this['ok']){
return;
}this['title']['textContent']='正在更新主体\x20/\x20Updating\x20core';
if(this['hint']){this['hint']['textContent']='更新完成后会自动重启，请不要关闭窗口。\x0aThe\x20app\x20will\x20restart\x20automatically.\x20Please\x20do\x20not\x20close\x20this\x20window.';
this['hint']['style']['whiteSpace']='pre-line';
}if(this['button']&&onManual){
this['button']['textContent']='若无法完成点我\x20/\x20Click\x20if\x20this\x20does\x20not\x20finish';
this['button']['onclick']=onManual;
}},'say':function(text){if(tipStatusEl){
tipStatusEl['textContent']=text;
return;
}if(!this['ok']){
return;
}if(this['slot']){
this['slot']['textContent']=text;
}else{
this['status']['textContent']=text;
}}};
var crcTable=null;
function crc32Update(crc,buf){if(!crcTable){crcTable=new Int32Array(0x100);
for(var n=0x0;
n<0x100;
n++){var c=n;
for(var k=0x0;
k<0x8;
k++){
c=c&0x1?0xedb88320^c>>>0x1:c>>>0x1;
}crcTable[n]=c;
}}var v=crc^-0x1;
for(var i=0x0;
i<buf['length'];
i++){
v=v>>>0x8^crcTable[(v^buf[i])&0xff];
}return(v^-0x1)>>>0x0;
}function crc32OfFile(filePath){var fs=fsMod();
var fd=fs['openSync'](filePath,'r');
try{var buf=Buffer['allocUnsafe'](0x1<<0x14);
var crc=0x0;
for(;;
){var n=fs['readSync'](fd,buf,0x0,buf['length'],null);
if(n<=0x0){
break;
}crc=crc32Update(crc,buf['subarray'](0x0,n));
}return crc;
}finally{
fs['closeSync'](fd);
}}function fetchWithStallTimeout(url,options,stallMs){options=options||{
};
var controller=new AbortController();
var timer=null;
function arm(){if(timer!==null){
clearTimeout(timer);
}timer=setTimeout(function(){
controller['abort']();
},stallMs||0x7530);
}arm();
options['signal']=controller['signal'];
options['cache']='no-store';
return fetch(url,options)['then'](function(response){return{'response':response,'rearm':arm,'done':function(){if(timer!==null){
clearTimeout(timer);
}}};
},function(e){if(timer!==null){
clearTimeout(timer);
}throw e;
});
}async function httpJson(url){var held=await fetchWithStallTimeout(url,{
});
try{var text=await held['response']['text']();
return{
'status':held['response']['status'],'body':text};
}finally{
held['done']();
}}async function httpSize(url){try{var held=await fetchWithStallTimeout(url,{
'method':'HEAD'});
held['done']();
if(held['response']['status']!==0xc8){
return-0x1;
}var len=parseInt(held['response']['headers']['get']('content-length'),0xa);
return isFinite(len)?len:-0x1;
}catch(e){
return-0x1;
}}function partsStatePath(destPath){
return destPath+'.parts.json';
}function chunkByteLength(index,chunkSize,totalSize){
var begin=index*chunkSize;
return Math['min'](begin+chunkSize,totalSize)-begin;
}function readPartsState(destPath,url,totalSize,chunkCount,chunkSize){try{var saved=JSON['parse'](fsMod()['readFileSync'](partsStatePath(destPath))['toString']());
if(saved&&saved['url']===url&&saved['size']===totalSize&&saved['chunkSize']===chunkSize&&Object['prototype']['toString']['call'](saved['done'])==='[object\x20Array]'&&saved['done']['length']===chunkCount){
return saved;
}}catch(e){
}var done=[];
for(var i=0x0;
i<chunkCount;
i++){
done['push'](0x0);
}return{
'url':url,'size':totalSize,'chunkSize':chunkSize,'done':done};
}function writePartsState(destPath,state){try{
fsMod()['writeFileSync'](partsStatePath(destPath),JSON['stringify'](state));
}catch(e){
}}function writeAt(fd,buf,position){return new Promise(function(resolve,reject){fsMod()['write'](fd,buf,0x0,buf['length'],position,function(err,written){if(err){
reject(err);
return;
}if(written!==buf['length']){
reject(new Error('short\x20write\x20at\x20'+position));
return;
}resolve();
});
});
}async function downloadChunk(url,fd,index,begin,endInclusive,onBytes){var held=await fetchWithStallTimeout(url,{'headers':{
'Range':'bytes='+begin+'-'+endInclusive}});
try{var response=held['response'];
if(response['status']!==0xce){
var err=new Error('range\x20not\x20honored:\x20http\x20'+response['status']);
err['noRange']=!![];
throw err;
}if(!response['body']||!response['body']['getReader']){
throw new Error('fetch\x20stream\x20unavailable');
}var reader=response['body']['getReader']();
var pos=begin;
for(;;
){var step=await reader['read']();
if(step['done']){
break;
}held['rearm']();
var buf=Buffer['from'](step['value']['buffer'],step['value']['byteOffset'],step['value']['byteLength']);
await writeAt(fd,buf,pos);
pos+=buf['length'];
onBytes(buf['length']);
}if(pos-0x1!==endInclusive){
throw new Error('chunk\x20'+index+'\x20truncated:\x20got\x20'+(pos-begin)+'\x20expected\x20'+(endInclusive-begin+0x1));
}}finally{
held['done']();
}}async function downloadParallel(url,destPath,totalSize,onProgress){var fs=fsMod();
var chunkSize=DOWNLOAD_CHUNK_SIZE;
var chunkCount=Math['ceil'](totalSize/chunkSize);
var state=readPartsState(destPath,url,totalSize,chunkCount,chunkSize);
if(!fs['existsSync'](destPath)||fs['statSync'](destPath)['size']!==totalSize){var fdInit=fs['openSync'](destPath,'w');
try{
fs['ftruncateSync'](fdInit,totalSize);
}finally{
fs['closeSync'](fdInit);
}for(var z=0x0;
z<state['done']['length'];
z++){
state['done'][z]=0x0;
}writePartsState(destPath,state);
}var doneBytes=0x0;
for(var i=0x0;
i<chunkCount;
i++){if(state['done'][i]){
doneBytes+=chunkByteLength(i,chunkSize,totalSize);
}}var fd=fs['openSync'](destPath,'r+');
var nextChunk=0x0;
var failure=null;
var lastTick=0x0;
function report(){var now=Date['now']();
if(now-lastTick>0xc8){
lastTick=now;
onProgress(Math['min'](doneBytes,totalSize),totalSize);
}}async function worker(){for(;;
){if(failure){
return;
}var index=-0x1;
while(nextChunk<chunkCount){var candidate=nextChunk++;
if(!state['done'][candidate]){
index=candidate;
break;
}}if(index<0x0){
return;
}var begin=index*chunkSize;
var endInclusive=begin+chunkByteLength(index,chunkSize,totalSize)-0x1;
var attempt=0x0;
for(;;
){attempt++;
var bytesBefore=doneBytes;
try{await downloadChunk(url,fd,index,begin,endInclusive,function(n){
doneBytes+=n;
report();
});
state['done'][index]=0x1;
writePartsState(destPath,state);
break;
}catch(e){doneBytes=bytesBefore;
if(e&&e['noRange']){
failure=e;
return;
}if(attempt>=0x3){
failure=e;
return;
}await new Promise(function(r){
setTimeout(r,0x320*attempt);
});
}}}}try{var running=[];
var connections=Math['min'](DOWNLOAD_CONNECTIONS,chunkCount);
for(var w=0x0;
w<connections;
w++){
running['push'](worker());
}await Promise['all'](running);
}finally{
fs['closeSync'](fd);
}if(failure){
throw failure;
}for(var c=0x0;
c<chunkCount;
c++){if(!state['done'][c]){
throw new Error('chunk\x20'+c+'\x20missing\x20after\x20download');
}}onProgress(totalSize,totalSize);
var finalSize=fs['statSync'](destPath)['size'];
if(finalSize!==totalSize){
throw new Error('download\x20size\x20mismatch:\x20'+finalSize+'\x20!=\x20'+totalSize);
}try{
fs['unlinkSync'](partsStatePath(destPath));
}catch(e){
}}async function downloadSequential(url,destPath,totalSize,onProgress){var fs=fsMod();
var done=0x0;
if(fs['existsSync'](destPath)){var stat=fs['statSync'](destPath);
if(stat['size']===totalSize){
return;
}if(stat['size']<totalSize){
done=stat['size'];
}else{
fs['unlinkSync'](destPath);
}}var headers={
};
if(done>0x0){
headers['Range']='bytes='+done+'-'+(totalSize-0x1);
}var held=await fetchWithStallTimeout(url,{
'headers':headers});
var response=held['response'];
if(done>0x0&&response['status']!==0xce){held['done']();
try{
fs['unlinkSync'](destPath);
}catch(e){
}done=0x0;
held=await fetchWithStallTimeout(url,{
});
response=held['response'];
}if(response['status']!==0xc8&&response['status']!==0xce){
held['done']();
throw new Error('download\x20http\x20'+response['status']);
}if(!response['body']||!response['body']['getReader']){
held['done']();
throw new Error('fetch\x20stream\x20unavailable');
}var out=fs['createWriteStream'](destPath,done>0x0?{
'flags':'a'}:{
'flags':'w'});
var writeError=null;
out['on']('error',function(e){
writeError=e;
});
var reader=response['body']['getReader']();
var lastTick=0x0;
try{for(;;
){var step=await reader['read']();
if(writeError){
throw writeError;
}if(step['done']){
break;
}held['rearm']();
var chunk=Buffer['from'](step['value']['buffer'],step['value']['byteOffset'],step['value']['byteLength']);
done+=chunk['length'];
if(!out['write'](chunk)){await new Promise(function(resolve,reject){function cleanup(){
out['removeListener']('drain',onDrain);
out['removeListener']('error',onError);
}function onDrain(){
cleanup();
resolve();
}function onError(e){
cleanup();
reject(e);
}out['once']('drain',onDrain);
out['once']('error',onError);
});
}var now=Date['now']();
if(now-lastTick>0xc8){
lastTick=now;
onProgress(done,totalSize);
}}}finally{held['done']();
await new Promise(function(resolve){
out['end'](resolve);
});
}if(writeError){
throw writeError;
}onProgress(done,totalSize);
var finalSize=fs['statSync'](destPath)['size'];
if(finalSize!==totalSize){
throw new Error('download\x20size\x20mismatch:\x20'+finalSize+'\x20!=\x20'+totalSize);
}}async function downloadResumable(url,destPath,totalSize,onProgress){var fs=fsMod();
if(fs['existsSync'](destPath)&&fs['statSync'](destPath)['size']===totalSize&&!fs['existsSync'](partsStatePath(destPath))){
onProgress(totalSize,totalSize);
return;
}if(totalSize>DOWNLOAD_CHUNK_SIZE){try{
await downloadParallel(url,destPath,totalSize,onProgress);
return;
}catch(e){if(!(e&&e['noRange'])){
throw e;
}try{
fs['unlinkSync'](destPath);
}catch(e2){
}try{
fs['unlinkSync'](partsStatePath(destPath));
}catch(e2){
}}}await downloadSequential(url,destPath,totalSize,onProgress);
}function readZipEntries(zipPath){var fs=fsMod();
var size=fs['statSync'](zipPath)['size'];
var fd=fs['openSync'](zipPath,'r');
try{var tailLen=Math['min'](size,0x10400);
var tail=Buffer['allocUnsafe'](tailLen);
fs['readSync'](fd,tail,0x0,tailLen,size-tailLen);
var eocd=-0x1;
for(var i=tail['length']-0x16;
i>=0x0;
i--){if(tail['readUInt32LE'](i)===0x6054b50){
eocd=i;
break;
}}if(eocd<0x0){
throw new Error('zip\x20EOCD\x20not\x20found');
}var count=tail['readUInt16LE'](eocd+0xa);
var cdSize=tail['readUInt32LE'](eocd+0xc);
var cdOffset=tail['readUInt32LE'](eocd+0x10);
if(count===0xffff||cdOffset===0xffffffff||cdSize===0xffffffff){
throw new Error('zip64\x20not\x20supported');
}var cd=Buffer['allocUnsafe'](cdSize);
fs['readSync'](fd,cd,0x0,cdSize,cdOffset);
var entries=[];
var p=0x0;
while(p+0x2e<=cd['length']&&cd['readUInt32LE'](p)===0x2014b50){var nameLen=cd['readUInt16LE'](p+0x1c);
var extraLen=cd['readUInt16LE'](p+0x1e);
var commentLen=cd['readUInt16LE'](p+0x20);
entries['push']({'name':cd['subarray'](p+0x2e,p+0x2e+nameLen)['toString']('utf8'),'method':cd['readUInt16LE'](p+0xa),'crc32':cd['readUInt32LE'](p+0x10)>>>0x0,'compressedSize':cd['readUInt32LE'](p+0x14),'size':cd['readUInt32LE'](p+0x18),'localHeaderOffset':cd['readUInt32LE'](p+0x2a)});
p+=0x2e+nameLen+extraLen+commentLen;
}if(entries['length']!==count){
throw new Error('zip\x20central\x20directory\x20mismatch:\x20'+entries['length']+'\x20!=\x20'+count);
}return entries;
}finally{
fs['closeSync'](fd);
}}function zipEntryDataStart(zipPath,entry){var fs=fsMod();
var fd=fs['openSync'](zipPath,'r');
try{var head=Buffer['allocUnsafe'](0x1e);
fs['readSync'](fd,head,0x0,0x1e,entry['localHeaderOffset']);
if(head['readUInt32LE'](0x0)!==0x4034b50){
throw new Error('bad\x20local\x20header\x20for\x20'+entry['name']);
}return entry['localHeaderOffset']+0x1e+head['readUInt16LE'](0x1a)+head['readUInt16LE'](0x1c);
}finally{
fs['closeSync'](fd);
}}function mkdirPSync(dirPath){try{fsMod()['mkdirSync'](dirPath,{
'recursive':!![]});
}catch(e){if(e&&e['code']!=='EEXIST'){
throw e;
}}}function extractEntry(zipPath,entry,destPath){var fs=fsMod();
mkdirPSync(pathMod()['dirname'](destPath));
if(entry['method']!==0x0&&entry['method']!==0x8){
return Promise['reject'](new Error('unsupported\x20zip\x20method\x20'+entry['method']+'\x20for\x20'+entry['name']));
}if(entry['compressedSize']===0x0){if(entry['size']!==0x0){
return Promise['reject'](new Error('empty\x20payload\x20for\x20non-empty\x20entry\x20'+entry['name']));
}fs['writeFileSync'](destPath,Buffer['alloc'](0x0));
return Promise['resolve']();
}var dataStart=zipEntryDataStart(zipPath,entry);
var crc=0x0;
var written=0x0;
return new Promise(function(resolve,reject){var source=fs['createReadStream'](zipPath,{
'start':dataStart,'end':dataStart+entry['compressedSize']-0x1});
var crcTap=new(nodeRequire('stream'))['Transform']({'transform':function(chunk,enc,cb){
crc=crc32Update(crc,chunk);
written+=chunk['length'];
cb(null,chunk);
}});
var out=fs['createWriteStream'](destPath);
source['on']('error',reject);
crcTap['on']('error',reject);
out['on']('error',reject);
out['on']('finish',function(){if(written!==entry['size']){
reject(new Error('size\x20mismatch\x20on\x20'+entry['name']+':\x20'+written+'\x20!=\x20'+entry['size']));
return;
}if(crc!==entry['crc32']){
reject(new Error('crc\x20mismatch\x20on\x20'+entry['name']));
return;
}resolve();
});
if(entry['method']===0x8){
var inflate=nodeRequire('zlib')['createInflateRaw']();
inflate['on']('error',reject);
source['pipe'](inflate)['pipe'](crcTap)['pipe'](out);
}else{
source['pipe'](crcTap)['pipe'](out);
}});
}function pendingDeletePath(){
return WORK_DIR+'/pendingDelete.json';
}function readPendingDelete(){try{
var raw=fsMod()['readFileSync'](pendingDeletePath())['toString']();
var list=JSON['parse'](raw);
return Array['isArray'](list)?list:[];
}catch(e){
return[];
}}function writePendingDelete(list){var fs=fsMod();
if(!list['length']){try{
fs['unlinkSync'](pendingDeletePath());
}catch(e){
}try{
fs['rmdirSync'](WORK_DIR);
}catch(e){
}return;
}mkdirPSync(WORK_DIR);
fs['writeFileSync'](pendingDeletePath(),JSON['stringify'](list,null,0x4));
}function sweepPendingDelete(){var list=readPendingDelete();
if(!list['length']){
return;
}var fs=fsMod();
var rest=[];
for(var i=0x0;
i<list['length'];
i++){try{if(fs['existsSync'](list[i])){
fs['unlinkSync'](list[i]);
}}catch(e){
rest['push'](list[i]);
}}writePendingDelete(rest);
}function attemptStatePath(){
return WORK_DIR+'/attempt.json';
}function readAttempt(){try{return JSON['parse'](fsMod()['readFileSync'](attemptStatePath())['toString']())||{
};
}catch(e){return{
};
}}function bumpAttempt(crc){var state=readAttempt();
if(state['crc']!==crc){state={
'crc':crc,'count':0x0};
}state['count']=(state['count']||0x0)+0x1;
state['ts']=Date['now']();
mkdirPSync(WORK_DIR);
fsMod()['writeFileSync'](attemptStatePath(),JSON['stringify'](state,null,0x4));
return state['count'];
}function clearAttempt(){var fs=fsMod();
try{
fs['unlinkSync'](attemptStatePath());
}catch(e){
}try{
fs['rmdirSync'](WORK_DIR);
}catch(e){
}}function cleanupWorkDir(){var fs=fsMod();
try{
fs['unlinkSync'](attemptStatePath());
}catch(e){
}try{
fs['unlinkSync'](WORK_DIR+'/applying');
}catch(e){
}try{
fs['unlinkSync'](WORK_DIR+'/'+NOTE_NAME);
}catch(e){
}try{fs['rmSync'](WORK_DIR+'/stage',{
'recursive':!![],'force':!![]});
}catch(e){
}try{fs['rmSync'](WORK_DIR+'/bak',{
'recursive':!![],'force':!![]});
}catch(e){
}try{var names=fs['readdirSync'](WORK_DIR);
for(var i=0x0;
i<names['length'];
i++){if(names[i]['slice'](0x0,0x4)==='pkg_'){try{
fs['unlinkSync'](WORK_DIR+'/'+names[i]);
}catch(e){
}}}}catch(e){
}try{
fs['unlinkSync'](NOTE_NAME);
}catch(e){
}if(!readPendingDelete()['length']){try{fs['rmSync'](WORK_DIR,{
'recursive':!![],'force':!![]});
}catch(e){
}}}function randomizeStagedPackageName(stagedPkgPath){try{var fs=fsMod();
if(!fs['existsSync'](stagedPkgPath)){
return;
}var pkg=JSON['parse'](fs['readFileSync'](stagedPkgPath)['toString']());
pkg['name']='MToolClient_'+Date['now']()+Math['floor'](Math['random']()*0x3b9aca00);
fs['writeFileSync'](stagedPkgPath,JSON['stringify'](pkg,null,0x4));
}catch(e){
}}async function resolveTarget(){var fs=fsMod();
var localCrc='';
try{
localCrc=fs['readFileSync']('updateCRC')['toString']()['trim']();
}catch(e){
}if(/^[0-9A-Fa-f]{
8}$/['test'](localCrc)){var url=RELEASE_BASE+'/MTool_'+localCrc+'.zip';
var size=await httpSize(url);
if(size>0x0){return{
'crc':localCrc,'url':url,'size':size};
}}var latest=await httpJson(RELEASE_BASE+'/latest.json');
if(latest['status']!==0xc8){
throw new Error('latest.json\x20http\x20'+latest['status']);
}var info=JSON['parse'](latest['body']);
var name='MTool_'+info['crc']+'.zip';
var file=null;
for(var i=0x0;
i<(info['files']||[])['length'];
i++){if(info['files'][i]['name']===name){
file=info['files'][i];
}}if(!file){
throw new Error('latest.json\x20has\x20no\x20'+name);
}return{
'crc':info['crc'],'url':RELEASE_BASE+file['path']['replace'](/^\/releases/,''),'size':file['size']};
}function humanMB(n){
return(n/0x100000)['toFixed'](0x1)+'\x20MB';
}async function runCoreUpdate(manual){var fs=fsMod();
mkdirPSync(WORK_DIR);
fs['writeFileSync'](WORK_DIR+'/.probe','');
fs['unlinkSync'](WORK_DIR+'/.probe');
ui['say']('检查版本\x20/\x20checking');
var target=await resolveTarget();
var attempt=bumpAttempt(target['crc']);
if(!manual&&attempt>MAX_ATTEMPT_PER_CRC){
throw new Error('已自动尝试\x20'+(attempt-0x1)+'\x20次仍未成功，可点重试再试一次'+'\x20/\x20already\x20tried\x20automatically\x20'+(attempt-0x1)+'\x20times');
}var zipPath=WORK_DIR+'/pkg_'+target['crc']+'.zip';
var lastErr=null;
for(var tryIdx=0x1;
tryIdx<=0x3;
tryIdx++){try{await downloadResumable(target['url'],zipPath,target['size'],function(done,total){
ui['say'](humanMB(done)+'\x20/\x20'+humanMB(total)+'\x20\x20('+Math['floor'](done*0x64/total)+'%)');
});
lastErr=null;
break;
}catch(e){lastErr=e;
ui['say']('下载中断,\x20重试\x20/\x20retrying\x20'+tryIdx+'/3');
await new Promise(function(r){
setTimeout(r,0x5dc*tryIdx);
});
}}if(lastErr){
throw lastErr;
}ui['say']('读取安装包\x20/\x20reading\x20package');
var entries=readZipEntries(zipPath);
var stageDir=WORK_DIR+'/stage';
try{fs['rmSync'](stageDir,{
'recursive':!![],'force':!![]});
}catch(e){
}mkdirPSync(stageDir);
var plan=[];
var checked=0x0;
for(var i=0x0;
i<entries['length'];
i++){var entry=entries[i];
if(entry['name']['slice'](0x0,ZIP_ROOT['length'])!==ZIP_ROOT){
continue;
}var rel=entry['name']['slice'](ZIP_ROOT['length']);
if(!rel||rel['charAt'](rel['length']-0x1)==='/'){
continue;
}if(rel['indexOf']('..')>=0x0){
continue;
}checked++;
if(checked%0xc8===0x0){
ui['say']('比对文件\x20/\x20comparing\x20'+checked);
}var same=![];
try{if(fs['existsSync'](rel)&&fs['statSync'](rel)['size']===entry['size']){
same=crc32OfFile(rel)===entry['crc32'];
}}catch(e){
same=![];
}if(same){
continue;
}plan['push']({
'entry':entry,'rel':rel,'staged':stageDir+'/'+rel});
}if(!plan['length']){
throw new Error('安装包与本地文件一致，没有需要替换的文件\x20/\x20nothing\x20to\x20update,\x20package\x20matches\x20local\x20files');
}for(var j=0x0;
j<plan['length'];
j++){
ui['say']('解压\x20/\x20extracting\x20'+(j+0x1)+'\x20/\x20'+plan['length']);
await extractEntry(zipPath,plan[j]['entry'],plan[j]['staged']);
}ui['say']('准备写入\x20/\x20preparing');
for(var d=0x0;
d<plan['length'];
d++){var dir=pathMod()['dirname'](plan[d]['rel']);
if(dir&&dir!=='.'){
mkdirPSync(dir);
}}randomizeStagedPackageName(stageDir+'/package.json');
fs['writeFileSync'](WORK_DIR+'/applying',JSON['stringify']({
'crc':target['crc'],'count':plan['length']},null,0x4));
var pending=readPendingDelete();
for(var p2=0x0;
p2<plan['length'];
p2++){
pending['push'](plan[p2]['rel']+'.old');
}writePendingDelete(pending);
writeFailedNote();
var batName=writeApplyBat(plan);
ui['say']('即将重启并替换文件\x20/\x20restarting\x20to\x20apply');
await new Promise(function(r){
setTimeout(r,0x258);
});
restartApp(batName);
}var BAT_HEAD='@echo\x20off\x0d\x0asetlocal\x20disabledelayedexpansion\x0d\x0achcp\x2065001\x20>nul\x0d\x0a';
function batLaunchTarget(){try{var base=pathMod()['parse'](process['execPath'])['base'];
if(fsMod()['existsSync'](base)){
return'%~dp0'+batPath(base);
}}catch(e){
}return batPath(process['execPath']);
}function writeFailedNote(){try{fsMod()['writeFileSync'](WORK_DIR+'/'+NOTE_NAME,'\ufeff'+'自动替换主体文件失败，已还原为更新前的版本。\x0d\x0a'+'请按下面的说明手动覆盖更新。\x0d\x0a\x0d\x0a'+'Replacing\x20the\x20core\x20files\x20automatically\x20failed;
\x20the\x20previous\x20version\x20has\x20been\x20restored.\x0d\x0a'+'Please\x20update\x20manually\x20as\x20described\x20below.\x0d\x0a\x0d\x0a'+manualTipText()['replace'](/\n/g,'\x0d\x0a'));
}catch(e){
}}function batPath(rel){
return rel['replace'](/\//g,'\x5c')['replace'](/%/g,'%%');
}function writeApplyBat(plan){var W=batPath(WORK_DIR);
var L=[];
L['push']('cd\x20/d\x20\x22%~dp0\x22');
L['push']('rem\x20本体运行时这些文件可能被占用(部分连改名都不被允许),\x20所以等进程退出后再动.');
L['push']('ping\x20-n\x204\x20127.0.0.1\x20>nul');
L['push']('set\x20\x22FAILED=\x22');
var i;
for(i=0x0;
i<plan['length'];
i++){
L['push']('set\x20\x22F='+batPath(plan[i]['rel'])+'\x22');
L['push']('call\x20:place');
}L['push']('if\x20defined\x20FAILED\x20goto\x20rollback');
L['push']('del\x20/q\x20\x22'+W+'\x5capplying\x22\x20>nul\x202>&1');
L['push']('goto\x20launch');
L['push']('');
L['push'](':rollback');
L['push']('rem\x20只要有一个没放成功就整组还原:\x20宁可停在更新前的版本,\x20也不要留下混合状态.');
for(i=0x0;
i<plan['length'];
i++){
L['push']('set\x20\x22F='+batPath(plan[i]['rel'])+'\x22');
L['push']('call\x20:restore');
}L['push']('if\x20exist\x20\x22'+W+'\x5c'+NOTE_NAME+'\x22\x20copy\x20/y\x20\x22'+W+'\x5c'+NOTE_NAME+'\x22\x20\x22'+NOTE_NAME+'\x22\x20>nul\x202>&1');
L['push']('start\x20\x22\x22\x20\x22'+NOTE_NAME+'\x22');
L['push']('goto\x20launch');
L['push']('');
L['push'](':launch');
L['push']('start\x20\x22\x22\x20\x22'+batLaunchTarget()+'\x22');
L['push']('exit\x20/b');
L['push']('');
L['push'](':place');
L['push']('if\x20defined\x20FAILED\x20exit\x20/b');
L['push']('set\x20\x22S='+W+'\x5cstage\x5c%F%\x22');
L['push']('if\x20not\x20exist\x20\x22%S%\x22\x20goto\x20placefail');
L['push']('set\x20TRY=0');
L['push'](':placebak');
L['push']('if\x20not\x20exist\x20\x22%F%\x22\x20goto\x20placemove');
L['push']('move\x20/y\x20\x22%F%\x22\x20\x22%F%.old\x22\x20>nul\x202>&1');
L['push']('if\x20not\x20errorlevel\x201\x20goto\x20placemove');
L['push']('set\x20/a\x20TRY=TRY+1');
L['push']('if\x20%TRY%\x20geq\x2015\x20goto\x20placefail');
L['push']('ping\x20-n\x202\x20127.0.0.1\x20>nul');
L['push']('goto\x20placebak');
L['push'](':placemove');
L['push']('move\x20/y\x20\x22%S%\x22\x20\x22%F%\x22\x20>nul\x202>&1');
L['push']('if\x20not\x20errorlevel\x201\x20exit\x20/b');
L['push']('if\x20exist\x20\x22%F%.old\x22\x20move\x20/y\x20\x22%F%.old\x22\x20\x22%F%\x22\x20>nul\x202>&1');
L['push'](':placefail');
L['push']('set\x20\x22FAILED=%F%\x22');
L['push']('exit\x20/b');
L['push']('');
L['push'](':restore');
L['push']('if\x20exist\x20\x22%F%.old\x22\x20move\x20/y\x20\x22%F%.old\x22\x20\x22%F%\x22\x20>nul\x202>&1');
L['push']('exit\x20/b');
fsMod()['writeFileSync'](CORE_APPLY_BAT,BAT_HEAD+L['join']('\x0d\x0a')+'\x0d\x0a');
return CORE_APPLY_BAT;
}function restartApp(batPath){var fs=fsMod();
if(!batPath){batPath='restartBat.bat';
fs['writeFileSync'](batPath,BAT_HEAD+'cd\x20/d\x20\x22%~dp0\x22\x0d\x0aping\x20-n\x202\x20127.0.0.1\x20>nul\x0d\x0astart\x20\x22\x22\x20\x22'+batLaunchTarget()+'\x22\x0d\x0aexit\x0d\x0a');
}var child=nodeRequire('child_process')['spawn'](batPath,{
'detached':!![],'stdio':'ignore','windowsHide':!![]});
child['unref']();
try{
nw['App']['quit']();
return;
}catch(e){
}try{
nodeRequire('nw.gui')['App']['quit']();
return;
}catch(e){
}try{
nodeRequire('nw.gui')['Window']['get']()['close'](!![]);
}catch(e){
}}var updateRunning=![];
function showUpdateFailure(reason){var head=reason?'自动更新失败：'+reason+'\x0aAutomatic\x20update\x20failed.\x0a\x0a':'';
paintTip(head+manualTipText(),function(){
attemptUpdate(!![]);
});
if(reason){try{
alert(reason);
}catch(e){
}}}async function attemptUpdate(manual){if(updateRunning){
return;
}updateRunning=!![];
try{
ui['say']('开始更新\x20/\x20starting');
await runCoreUpdate(manual);
}catch(e){try{
console['error']('core\x20update\x20failed',e);
}catch(e2){
}var reason=e&&e['message']?e['message']:String(e);
if(e&&e['code']==='ENOSPC'){
reason='磁盘空间不足\x20/\x20not\x20enough\x20disk\x20space';
}showUpdateFailure(reason);
}finally{
updateRunning=![];
}}async function handleCoreOutdated(){var dirty=![];
try{
dirty=fsMod()['existsSync'](WORK_DIR+'/applying');
}catch(e){
}if(dirty){
showUpdateFailure('上次自动更新没有完成\x20/\x20the\x20last\x20update\x20did\x20not\x20finish');
return;
}if(ui['init']()){ui['begin'](function(){
showUpdateFailure(null);
});
}else{
paintTip('正在更新主体，请不要关闭窗口。\x0aUpdating\x20the\x20core,\x20please\x20do\x20not\x20close\x20this\x20window.',null);
}await attemptUpdate(![]);
}window['mtoolCoreRepair']=function(){if(updateRunning){
return;
}paintTip('正在在线修复\x20MTool，完成后会自动重启，请不要关闭窗口。\x0aRepairing\x20MTool\x20online.\x20The\x20app\x20will\x20restart\x20automatically,\x20please\x20do\x20not\x20close\x20this\x20window.',null);
attemptUpdate(!![]);
};
if(typeof globalThis!=='undefined'&&globalThis['__MTOOL_LOADER_TEST__']){globalThis['__MTOOL_LOADER_TEST__']={'crc32Update':crc32Update,'crc32OfFile':crc32OfFile,'readZipEntries':readZipEntries,'zipEntryDataStart':zipEntryDataStart,'extractEntry':extractEntry,'readPendingDelete':readPendingDelete,'writePendingDelete':writePendingDelete,'sweepPendingDelete':sweepPendingDelete,'resolveTarget':resolveTarget,'manualTipText':manualTipText,'readAttempt':readAttempt,'bumpAttempt':bumpAttempt,'clearAttempt':clearAttempt,'maxAttemptPerCrc':MAX_ATTEMPT_PER_CRC,'httpSize':httpSize,'httpJson':httpJson,'downloadResumable':downloadResumable,'downloadParallel':downloadParallel,'downloadSequential':downloadSequential,'partsStatePath':partsStatePath,'chunkByteLength':chunkByteLength,'readPartsState':readPartsState,'downloadChunkSize':DOWNLOAD_CHUNK_SIZE,'downloadConnections':DOWNLOAD_CONNECTIONS,'runCoreUpdate':runCoreUpdate,'writeApplyBat':writeApplyBat,'batPath':batPath,'batLaunchTarget':batLaunchTarget,'randomizeStagedPackageName':randomizeStagedPackageName,'writeFailedNote':writeFailedNote,'cleanupWorkDir':cleanupWorkDir,'coreApplyBatName':CORE_APPLY_BAT,'noteName':NOTE_NAME,'attemptUpdate':attemptUpdate,'showUpdateFailure':showUpdateFailure,'uiSay':function(t){
ui['say'](t);
},'isUpdateRunning':function(){
return updateRunning;
},'setUpdateRunning':function(v){
updateRunning=v;
}};
}window['onload']=async function(){try{try{
sweepPendingDelete();
}catch(e){
}var appTipMsg='请到\x20https://mtool.app\x20下载新版\x20MTool\x20重新安装.\x0aPlease\x20download\x20the\x20new\x20MTool\x20from\x20https://mtool.app\x20and\x20reinstall.';
if(TextEncoder['prototype']['ExportBytecodeToArrayBuffer']){
return showTip(appTipMsg);
}if(window['MToolExt']){window['isNodeServerBack']=!![];
try{var apkVerText=await(await fetch('mtoolApkVerNew'))['text']();
if(apkVerText*0x1<0x19){
throw new Error('Version\x20err');
}}catch(e){
paintTip(appTipMsg);
alert('openUrlOutSide:https://trs.mtool.app/release.php');
}fetch('loader.bin.ff')['then'](async function(res){
new MToolExt()['ExecuteBytecodeArrayBuffer'](await res['arrayBuffer']());
});
return;
}var nwBinPath='www/loader.bin.'+process['versions']['nw'];
if(!fsMod()['existsSync'](nwBinPath)){
return await handleCoreOutdated();
}if(process['versions']['nw']==='0.67.1'||process['versions']['nw']==='0.52.0'){
return await handleCoreOutdated();
}try{
cleanupWorkDir();
}catch(e){
}try{
nodeRequire('nw.gui')['Window']['get']()['evalNWBin'](null,fsMod()['readFileSync'](nwBinPath));
}catch(binErr){
return await handleCoreOutdated();
}}catch(e){var msg='请到\x20https://mtool.app\x20下载新版\x20MTool，解压后覆盖到当前目录（不要删除旧目录）。\x0aPlease\x20download\x20the\x20new\x20MTool\x20from\x20https://mtool.app\x20and\x20extract\x20it\x20over\x20your\x20current\x20folder\x20(do\x20not\x20delete\x20the\x20old\x20folder).';
try{
paintTip(msg);
}catch(e2){
}try{
alert(msg);
}catch(e2){
}}};
}());