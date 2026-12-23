# -*- coding: utf-8 -*-
"""R38 E2E 隔离夹具准备：仅修改外部 data-B-fixture 副本；绝不动模板/真实H数据。
生成60段/4文件/48已译+12空译的裁剪副本项目（源自Ashfall真实项目的前60条干净文本，改File为4个安全相对文件用于测试分片）。
"""
import os, sys, json, re, shutil, time
if len(sys.argv) < 2:
    raise SystemExit('usage: make_fixture.py <data-B-fixture>')
data = os.path.abspath(sys.argv[1])
assert os.path.isdir(data)
GID = '6491e4d96d1e22c555b4f48249b057c3'
proj_path = os.path.join(data, 'projects', GID + '.project.json')
tpl_proj = r'H:\File\DeepSeek\gtbox-library-test\data-wiring-visual\projects\6491e4d96d1e22c555b4f48249b057c3.project.json'
d = json.load(open(tpl_proj, encoding='utf-8-sig'))
segs = d['Segments']
def clean(s):
    o = s.get('Original',''); t = s.get('Translated','')
    if not o.strip() or not t.strip(): return False
    if len(o) > 120 or len(t) > 120: return False
    if any(c in o+t for c in '{}<>[]\r\n\t'): return False
    if o.strip() != o or t.strip() != t: return False
    return True
good = [s for s in segs if clean(s)]
assert len(good) >= 60, len(good)
sel = good[:60]
files = ['chapter01.txt','chapter02.txt','chapter03.txt','chapter04.txt']
out_segs = []
translated_meta = []
for fi in range(4):
    chapter = sel[fi*15:(fi+1)*15]  # 15 rows per file: first 12 translated, last 3 untranslated
    for j, s in enumerate(chapter):
        ns = {k: s.get(k) for k in ('Id','Speaker','Kind')}
        ns.update({'File': files[fi], 'Locator': s.get('Locator',''), 'Original': s.get('Original',''), 'Translated': s.get('Translated','') if j < 12 else '', 'Excluded': False, 'Failed': False, 'Error': ''})
        out_segs.append(ns)
        if j < 12: translated_meta.append({'id': ns['Id'], 'file': files[fi], 'original': ns['Original'], 'translated': ns['Translated']})
now = int(time.time()*1000)
d['GameId'] = GID; d['SourceLang'] = 'ja'; d['TargetLang'] = 'zh-CN'; d['UpdatedAt'] = now
# preserve original key order as much as possible
d['Segments'] = out_segs
d['LastPatchBackupId'] = None
os.makedirs(os.path.dirname(proj_path), exist_ok=True)
open(proj_path, 'w', encoding='utf-8').write(json.dumps(d, ensure_ascii=False))
# extra glossary entry used to verify assetpack import re-adds it
gpath = os.path.join(data, 'glossary.json')
gl = json.load(open(gpath, encoding='utf-8-sig'))
extra_source = '龙焰'; extra_target = '龙之焰'
gl = [x for x in gl if x.get('Source') != extra_source]
gl.append({'Source': extra_source, 'Target': extra_target, 'CaseSensitive': False, 'Enabled': True, 'GameId': '', 'History': [], 'Hits': 0, 'LastHitAt': 0, 'Aliases': '', 'Category': '', 'Note': 'R38 E2E fixture', 'Locked': False, 'Origin': ''})
open(gpath, 'w', encoding='utf-8').write(json.dumps(gl, ensure_ascii=False, indent=2))
# settings: isolated, no auto update, page1 fixture selected
sp = os.path.join(data, 'settings.json')
st = json.load(open(sp, encoding='utf-8-sig'))
st['LastGameId'] = GID; st['LastHostGameId'] = GID; st['UpdateAutoCheck'] = False; st['UpdateFeedUrl'] = 'http://127.0.0.1:9/r38-e2e-fixture-disabled.json'; st['WindowWidth'] = 1280; st['WindowHeight'] = 860
st['ExportWithGlossary'] = True; st['ExportOnlyUntranslated'] = False; st['GlossaryImportAddOnly'] = False; st['GlossaryImportScope'] = 'all'
open(sp, 'w', encoding='utf-8').write(json.dumps(st, ensure_ascii=False, indent=2))
# clear TM store / stats cache in this isolated copy if any
for fn in ('translation-memory.json', 'project-stats-cache.json'):
    p = os.path.join(data, fn)
    if os.path.exists(p): os.remove(p)
info = {'gameId': GID, 'gameTitle': d.get('GameTitle'), 'engine': d.get('EngineId'), 'sourceLang': d.get('SourceLang'), 'targetLang': d.get('TargetLang'), 'files': files, 'segments': out_segs, 'translatedMeta': translated_meta, 'translatedCount': sum(1 for s in out_segs if s['Translated']), 'emptyCount': sum(1 for s in out_segs if not s['Translated']), 'extraGlossary': {'source': extra_source, 'target': extra_target}, 'dataDir': data, 'generatedAt': time.strftime('%Y-%m-%d %H:%M:%S')}
outdir = os.path.join(os.path.dirname(data), 'fixture-meta'); os.makedirs(outdir, exist_ok=True)
open(os.path.join(outdir, 'fixture-info.json'), 'w', encoding='utf-8').write(json.dumps(info, ensure_ascii=False, indent=2))
print(json.dumps({k: info[k] for k in ('gameId','gameTitle','translatedCount','emptyCount','files','extraGlossary')}, ensure_ascii=False))
print('first translated IDs:', [x['id'] for x in translated_meta[:5]])
