# -*- coding: utf-8 -*-
"""R38 transfer E2E 文件/状态校验（只读外部审计文件；不接触真实库）。"""
import os, sys, json, csv, io, zipfile, hashlib, time
audit = r'H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e'
repo = r'H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\e2e-r38'
def sha(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for b in iter(lambda: f.read(1 << 20), b''): h.update(b)
    return h.hexdigest()
def check(cid, ok, detail): return {'id': cid, 'ok': bool(ok), 'detail': detail}
out = [] ; data = {}
# ---------- A full exports ----------
full = os.path.join(audit, 'exports', 'full')
A = [] ; D = {}
p = os.path.join(full, 'Ashfall_full.csv'); raw = open(p, 'rb').read(); rows = list(csv.reader(io.StringIO(raw.decode('utf-8-sig'))))
A += [check('A_csv_file_nonempty', os.path.getsize(p) > 0, f'{os.path.getsize(p)} bytes'), check('A_csv_utf8_bom', raw[:3] == b'\xef\xbb\xbf', str(raw[:3])), check('A_csv_header', rows[0] == ['id','原文','译文','文件','定位','类型'], str(rows[0])), check('A_csv_rows', len(rows)-1 == 16838, f'dataRows={len(rows)-1}'), check('A_csv_all_6cols', all(len(r)==6 for r in rows[1:]), 'consistent'), check('A_csv_firstrow', rows[1][0] == 'tw-pg-1-0' and rows[1][1] == "Barber's Corner" and rows[1][2] == '理发店', str(rows[1][:3]))]
D['csv'] = {'bytes': os.path.getsize(p), 'rows': len(rows)-1, 'header': rows[0], 'first': rows[1][:3], 'sha256': sha(p)}
p = os.path.join(full, 'Ashfall_full.jsonl'); lines = open(p, encoding='utf-8-sig').read().splitlines(); meta = json.loads(lines[0]); items = [json.loads(x) for x in lines[1:] if x.strip()]
A += [check('A_jsonl_lines', len(items) == 16838, f'lines={len(lines)} items={len(items)}'), check('A_jsonl_meta', 'GTBox_Meta_DO_NOT_REMOVE' in meta and meta['GTBox_Meta_DO_NOT_REMOVE'].get('format') == 'jsonl' and meta['GTBox_Meta_DO_NOT_REMOVE'].get('count') == 16838, str(meta['GTBox_Meta_DO_NOT_REMOVE'])[:160]), check('A_jsonl_item_keys', all(set(x.keys()) >= {'id','src','dst','file','loc','kind'} for x in items), str(list(items[0].keys())))]
D['jsonl'] = {'bytes': os.path.getsize(p), 'items': len(items), 'meta': meta['GTBox_Meta_DO_NOT_REMOVE'], 'sha256': sha(p)}
p = os.path.join(full, 'Ashfall_full.json'); d = json.loads(open(p, encoding='utf-8-sig').read()); mk = 'GTBox_Meta_DO_NOT_REMOVE'; nonmeta = {k: v for k, v in d.items() if k != mk}
A += [check('A_json_meta', mk in d and d[mk].get('tool') == 'GTBox' and d[mk].get('version') == 2 and d[mk].get('count') == 16838, str(d.get(mk))[:160]), check('A_json_entries', len(nonmeta) == 16838 and nonmeta.get("Barber's Corner") == '理发店', f'entries={len(nonmeta)} sample={nonmeta.get("Barber\'s Corner")}')]
D['json'] = {'bytes': os.path.getsize(p), 'entries': len(nonmeta), 'meta': d[mk], 'sha256': sha(p)}
p = os.path.join(full, 'Ashfall_full.gtbpack'); z = zipfile.ZipFile(p); names = z.namelist(); m = json.loads(z.read('manifest.json').decode('utf-8-sig')); gl = json.loads(z.read('glossary.json').decode('utf-8-sig')); tm = z.read('tm.jsonl').decode('utf-8-sig').splitlines(); tmj = [json.loads(x) for x in tm if x.strip()]
# manifest files sha/size checks
mfok = True; mfdet = []
for f in m.get('files', []):
    rawf = z.read(f['path']); mfok = mfok and len(rawf) == f.get('size') and hashlib.sha256(rawf).hexdigest() == f.get('sha256'); mfdet.append(f"{f['path']}:size={len(rawf)} shaOK={hashlib.sha256(rawf).hexdigest()==f.get('sha256')}")
A += [check('A_assetpack_entries', set(names) == {'manifest.json','glossary.json','tm.jsonl'} and z.testzip() is None, str(names)), check('A_assetpack_manifest', m.get('format') == 'gtbox-asset-pack' and m.get('formatVersion') == 1 and m.get('glossaryCount') == 2 and m.get('tmCount') == 16838, str({k:m.get(k) for k in ['format','formatVersion','glossaryCount','tmCount','gameTitle']})), check('A_assetpack_files_valid', mfok, '; '.join(mfdet)), check('A_assetpack_glossary', isinstance(gl, list) and len(gl) == 2 and gl[0].get('source') == '勇者', f'glossary={len(gl)}'), check('A_assetpack_tm', len(tmj) == 16838 and all(x.get('original') and x.get('translated') for x in tmj), f'tm={len(tmj)} first={tmj[0].get("original")}')]
D['assetpack'] = {'bytes': os.path.getsize(p), 'manifest': m, 'entries': names, 'glossary': len(gl), 'tm': len(tmj), 'sha256': sha(p)}
p = os.path.join(full, 'Ashfall_full.gtboxpatch'); z = zipfile.ZipFile(p); names = z.namelist(); m = json.loads(z.read('manifest.json').decode('utf-8-sig')); tr = [json.loads(x) for x in z.read('translations.jsonl').decode('utf-8-sig').splitlines() if x.strip()]
mfok = True; mfdet = []
for f in m.get('files', []):
    rawf = z.read(f['path']); mfok = mfok and len(rawf) == f.get('size') and hashlib.sha256(rawf).hexdigest() == f.get('sha256'); mfdet.append(f"{f['path']}:size={len(rawf)} shaOK={hashlib.sha256(rawf).hexdigest()==f.get('sha256')}")
A += [check('A_gamepatch_entries', set(names) == {'manifest.json','translations.jsonl'} and z.testzip() is None, str(names)), check('A_gamepatch_manifest', m.get('format') == 'gtbox-patch' and m.get('formatVersion') == 1 and m.get('entryCount') == 16808, str({k:m.get(k) for k in ['format','formatVersion','entryCount','gameTitle','engine','sourceLang','targetLang']})), check('A_gamepatch_files_valid', mfok, '; '.join(mfdet)), check('A_gamepatch_rows_nonempty_translated', len(tr) == 16808 and all(str(x.get('translated','')).strip() for x in tr), f'rows={len(tr)} first={tr[0].get("original")}->{tr[0].get("translated")}')]
D['gamepatch'] = {'bytes': os.path.getsize(p), 'manifest': m, 'rows': len(tr), 'sha256': sha(p)}
# split full
sp = os.path.join(full, 'split-parent'); sd = [os.path.join(sp, x) for x in os.listdir(sp) if os.path.isdir(os.path.join(sp, x)) and '_分片_' in x]
sd = sorted(sd, key=os.path.getmtime)[-1]; idx = list(csv.reader(io.StringIO(open(os.path.join(sd, '_index.csv'), encoding='utf-8-sig').read()))); recs = []
for r in idx[1:]:
    if len(r) >= 3:
        shard = os.path.join(sd, r[2]); sr = list(csv.reader(io.StringIO(open(shard, encoding='utf-8-sig').read()))); recs.append({'source': r[0], 'count': int(r[1]), 'export': r[2], 'actualRows': len(sr)-1, 'header': sr[0], 'bytes': os.path.getsize(shard), 'exists': os.path.exists(shard)})
A += [check('A_split_index', idx[0] == ['源文件','条数','导出文件'], str(idx[0])), check('A_split_shards', len(recs) == 1 and recs[0]['count'] == 16838 and recs[0]['actualRows'] == 16838 and recs[0]['exists'] and recs[0]['header'] == ['id','原文','译文','文件','定位','类型'], str(recs))]
D['split'] = {'dir': sd, 'dirs': os.listdir(sd), 'indexHeader': idx[0], 'shards': recs}
data['A_full_exports'] = D; out += A
# ---------- fixture exports structural sanity ----------
fx = os.path.join(audit, 'exports', 'fixture'); z = zipfile.ZipFile(os.path.join(fx, 'Ashfall_full.gtbpack')); m = json.loads(z.read('manifest.json')); gl = json.loads(z.read('glossary.json')); tm = [json.loads(x) for x in z.read('tm.jsonl').decode('utf-8-sig').splitlines() if x.strip()]
zs = zipfile.ZipFile(os.path.join(fx, 'Ashfall_full.gtboxpatch')); pm = json.loads(zs.read('manifest.json')); ptr = [json.loads(x) for x in zs.read('translations.jsonl').decode('utf-8-sig').splitlines() if x.strip()]
fxsum = json.load(open(os.path.join(repo, 'evidence', 'fixture-export', 'export-summary.json'), encoding='utf-8-sig'))
B0 = [check('fixture_export_all_six_pass', len(fxsum['results']) == 6 and all(x['verdict'] == 'PASS' for x in fxsum['results']), ','.join(x['key']+'='+x['verdict'] for x in fxsum['results'])), check('fixture_assetpack_manifest', m.get('format') == 'gtbox-asset-pack' and m.get('formatVersion') == 1 and m.get('glossaryCount') == 3 and m.get('tmCount') == 48, str({k:m.get(k) for k in ['format','glossaryCount','tmCount']})), check('fixture_assetpack_glossary_extra', any(x.get('source') == '龙焰' and x.get('target') == '龙之焰' for x in gl), str([(x.get('source'),x.get('target')) for x in gl])), check('fixture_assetpack_tm48', len(tm) == 48 and all(x.get('translated') for x in tm), f'tm={len(tm)}'), check('fixture_gamepatch_48', pm.get('format') == 'gtbox-patch' and pm.get('entryCount') == 48 and len(ptr) == 48 and all(x.get('translated') for x in ptr), f'entryCount={pm.get("entryCount")} rows={len(ptr)}')]
out += B0; data['fixture_exports'] = {'assetpack_glossary': [(x.get('source'),x.get('target')) for x in gl], 'tm_count': len(tm), 'patch_rows': len(ptr)}
# ---------- B1 summary + current isolated data state ----------
b1 = json.load(open(os.path.join(audit, 'evidence-import-b1', 'import-b1-summary.json'), encoding='utf-8-sig'))
resB1 = {r['case']: r for r in b1['results']}; B1 = []
for c in ['csv','jsonl','json','splitWhole','splitSingle','corruptZip','unknownZip','assetpack']:
    r = resB1.get(c); B1.append(check('B1_'+c+'_pass', r is not None and r['verdict'] == 'PASS' and all(x['ok'] for x in r.get('checks', [])), (r['verdict'] + ' :: ' + '; '.join(x['id']+'='+str(x['ok']) for x in r.get('checks', []))) if r else 'missing'))
out += B1
plan = json.load(open(os.path.join(audit, 'inputs', 'import-plan.json'), encoding='utf-8')); proj = json.load(open(plan['paths']['project'], encoding='utf-8-sig')); segs = {s['Id']: s for s in proj['Segments']}; gl = json.load(open(plan['paths']['glossary'], encoding='utf-8-sig')); tm_exists = os.path.exists(plan['paths']['tm']); tm = json.load(open(plan['paths']['tm'], encoding='utf-8-sig')) if tm_exists else None
# final project state reflects last full export incl split imports and then clear8 (if done); only reliable unchanged expectations: wholeA marker (chapter02 not single), single_ok (chapter03), single_no absent
whole_a = plan['marks']['whole_a']; single_ok = plan['marks']['single_ok']; single_no = plan['marks']['single_no']
Bstate = [check('tm_store_created_nonempty', tm_exists and (os.path.getsize(plan['paths']['tm']) > 0) and ((isinstance(tm, dict) and len(tm.get('items', tm.get('Entries', []))) >= 48) if isinstance(tm, dict) else len(tm) >= 48), f'exists={tm_exists} bytes={(os.path.getsize(plan["paths"]["tm"]) if tm_exists else 0)} type={type(tm).__name__} keys={list(tm.keys())[:8] if isinstance(tm,dict) else len(tm)}'), check('glossary_extra_readded', any(x.get('Source') == plan['extraGlossary']['source'] and x.get('Target') == plan['extraGlossary']['target'] for x in gl), f'sources={[x.get("Source") for x in gl]}'), check('project_wholeA_marker_persisted_after_later_imports', segs[whole_a['id']]['Translated'] == whole_a['new'], f'{segs[whole_a["id"]]["Translated"]}'), check('project_single_ok_marker_persisted', segs[single_ok['id']]['Translated'] == single_ok['new'], f'{segs[single_ok["id"]]["Translated"]}'), check('project_single_other_shard_not_imported', segs[single_no['id']]['Translated'] == single_no['old'] and segs[single_no['id']]['Translated'] != single_no['new'], f'{segs[single_no["id"]]["Translated"]}')]
out += Bstate; data['B1'] = {'summary_cases': {k: {'verdict': v['verdict'], 'checks': v.get('checks', []), 'transferButtons': v.get('transferButtons', []), 'dialog1Texts': v.get('dialog1Texts', []), 'dialog2Texts': v.get('dialog2Texts', [])} for k,v in resB1.items()}, 'tm_bytes': os.path.getsize(plan['paths']['tm']) if tm_exists else 0, 'glossary_sources': [x.get('Source') for x in gl], 'project_nonempty': sum(1 for s in proj['Segments'] if s['Translated'].strip())}
# ---------- Patch summary/state if present ----------
ps = os.path.join(audit, 'evidence-import-patch', 'import-patch-summary.json')
if os.path.exists(ps):
    bp = json.load(open(ps, encoding='utf-8-sig')); rp = bp['results'][0] if bp.get('results') else None; Bp = [check('B_patch_case_pass', rp is not None and rp['verdict'] == 'PASS' and all(x['ok'] for x in rp.get('checks', [])), (rp['verdict'] + ' :: ' + '; '.join(x['id']+'='+str(x['ok']) for x in rp.get('checks', []))) if rp else 'missing')]
    if rp:
        txt = '\n'.join(rp.get('dialog1Texts', []));
        Bp += [check('patch_second_confirm_text', ('确认导入吗' in txt) and ('补丁包已通过完整性校验' in txt) and ('未译将被填充' in txt), txt[:600])]
    out += Bp; data['patch'] = {'summary_case': rp}
else:
    data['patch'] = None
# ---------- output ----------
failed = [x for x in out if not x['ok']]; summary = {'generatedAt': time.strftime('%Y-%m-%d %H:%M:%S'), 'pass': len(out)-len(failed), 'total': len(out), 'failed': [x['id'] for x in failed], 'checks': out, 'data': data}
open(os.path.join(audit, 'validation.json'), 'w', encoding='utf-8').write(json.dumps(summary, ensure_ascii=False, indent=2))
for x in out: print(('PASS ' if x['ok'] else 'FAIL ') + x['id'] + ' :: ' + x['detail'][:500])
print(f'VALIDATION {len(out)-len(failed)}/{len(out)} passed; failed={summary["failed"]}')
sys.exit(0 if not failed else 1)
