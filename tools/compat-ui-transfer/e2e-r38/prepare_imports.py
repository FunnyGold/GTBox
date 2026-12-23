# -*- coding: utf-8 -*-
"""R38-B 输入准备：仅操作外部审计目录隔离副本/导出文件；从真实导出小夹具生成修改版输入并写入 plan。"""
import os, sys, json, csv, io, shutil, zipfile, random, string
audit = r'H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e'
data = os.path.join(audit, 'data-B-fixture')
fixture_exp = os.path.join(audit, 'exports', 'fixture')
inputs = os.path.join(audit, 'inputs')
if os.path.isdir(inputs): shutil.rmtree(inputs)
os.makedirs(inputs)
info = json.load(open(os.path.join(audit, 'fixture-meta', 'fixture-info.json'), encoding='utf-8'))
meta = info['translatedMeta']; segs = info['segments']
# Remove the extra glossary entry from isolated data-B before import, so assetpack import can re-add it.
gpath = os.path.join(data, 'glossary.json')
gl = json.load(open(gpath, encoding='utf-8-sig'))
extra = info['extraGlossary']; gl2 = [x for x in gl if x.get('Source') != extra['source']]
open(gpath, 'w', encoding='utf-8').write(json.dumps(gl2, ensure_ascii=False, indent=2))
tm_file = os.path.join(data, 'translation-memory.json')
tm_before = os.path.exists(tm_file)
# choose targets
t_csv, t_jsonl, t_json = meta[0], meta[1], meta[2]
t_whole_a, t_whole_b = meta[13], meta[25]
t_single_ok, t_single_no = meta[26], meta[38]
def marker(prefix, m): return prefix + m['translated']
mark = {
 'csv': {'id': t_csv['id'], 'original': t_csv['original'], 'old': t_csv['translated'], 'new': marker('CSV回填_', t_csv)},
 'jsonl': {'id': t_jsonl['id'], 'original': t_jsonl['original'], 'old': t_jsonl['translated'], 'new': marker('JSONL回填_', t_jsonl)},
 'json': {'id': t_json['id'], 'original': t_json['original'], 'old': t_json['translated'], 'new': marker('JSON回填_', t_json)},
 'whole_a': {'id': t_whole_a['id'], 'original': t_whole_a['original'], 'old': t_whole_a['translated'], 'new': marker('WHOLE_A_分片整套_', t_whole_a)},
 'whole_b': {'id': t_whole_b['id'], 'original': t_whole_b['original'], 'old': t_whole_b['translated'], 'new': marker('WHOLE_B_分片整套_', t_whole_b)},
 'single_ok': {'id': t_single_ok['id'], 'original': t_single_ok['original'], 'old': t_single_ok['translated'], 'new': marker('SINGLE_OK_仅本片_', t_single_ok)},
 'single_no': {'id': t_single_no['id'], 'original': t_single_no['original'], 'old': t_single_no['translated'], 'new': marker('SINGLE_SHOULD_NOT_IMPORT_', t_single_no)},
}
# --- CSV modified ---
src_csv = os.path.join(fixture_exp, 'Ashfall_full.csv')
rows = list(csv.reader(io.StringIO(open(src_csv, encoding='utf-8-sig').read())))
hdr = rows[0]; idcol = hdr.index('id'); dstcol = hdr.index('译文')
found = False
for r in rows[1:]:
    if r[idcol] == mark['csv']['id']:
        r[dstcol] = mark['csv']['new']; found = True
assert found
with open(os.path.join(inputs, 'import_modified.csv'), 'w', encoding='utf-8-sig', newline='') as f:
    w = csv.writer(f, lineterminator='\n'); w.writerows(rows)
# --- JSONL modified ---
src_jsonl = os.path.join(fixture_exp, 'Ashfall_full.jsonl')
out_lines = []; found = False
for i, line in enumerate(open(src_jsonl, encoding='utf-8-sig').read().splitlines()):
    if not line.strip(): continue
    obj = json.loads(line)
    if obj.get('id') == mark['jsonl']['id']:
        obj['dst'] = mark['jsonl']['new']; found = True; out_lines.append(json.dumps(obj, ensure_ascii=False, separators=(',', ':')))
    else:
        out_lines.append(line)
assert found
open(os.path.join(inputs, 'import_modified.jsonl'), 'w', encoding='utf-8').write('\n'.join(out_lines) + '\n')
# --- JSON modified ---
src_json = os.path.join(fixture_exp, 'Ashfall_full.json')
d = json.loads(open(src_json, encoding='utf-8-sig').read(), object_pairs_hook=dict)
assert d.get(mark['json']['original']) == mark['json']['old']
d[mark['json']['original']] = mark['json']['new']
open(os.path.join(inputs, 'import_modified.json'), 'w', encoding='utf-8').write(json.dumps(d, ensure_ascii=False))
# --- split work copies ---
split_parent = os.path.join(fixture_exp, 'split-parent')
sd = [os.path.join(split_parent, x) for x in os.listdir(split_parent) if os.path.isdir(os.path.join(split_parent, x))][0]
idx = list(csv.reader(io.StringIO(open(os.path.join(sd, '_index.csv'), encoding='utf-8-sig').read())))
filemap = {r[0]: r[2] for r in idx[1:] if len(r) >= 3}
assert set(info['files']).issubset(set(filemap.keys())), (info['files'], filemap)
def modify_shard(workdir, source_file, target_id, new_text):
    p = os.path.join(workdir, filemap[source_file])
    rows = list(csv.reader(io.StringIO(open(p, encoding='utf-8-sig').read())))
    h = rows[0]; ic = h.index('id'); dc = h.index('译文'); hit = False
    for r in rows[1:]:
        if r[ic] == target_id: r[dc] = new_text; hit = True
    assert hit
    with open(p, 'w', encoding='utf-8-sig', newline='') as f:
        w = csv.writer(f, lineterminator='\n'); w.writerows(rows)
split_whole = os.path.join(inputs, 'split-whole')
shutil.copytree(sd, split_whole)
modify_shard(split_whole, 'chapter02.txt', mark['whole_a']['id'], mark['whole_a']['new'])
modify_shard(split_whole, 'chapter03.txt', mark['whole_b']['id'], mark['whole_b']['new'])
split_single = os.path.join(inputs, 'split-single')
shutil.copytree(sd, split_single)
modify_shard(split_single, 'chapter03.txt', mark['single_ok']['id'], mark['single_ok']['new'])
modify_shard(split_single, 'chapter04.txt', mark['single_no']['id'], mark['single_no']['new'])
single_file = os.path.join(split_single, filemap['chapter03.txt'])
# --- corrupt/unknown zip ---
open(os.path.join(inputs, 'corrupt_unknown.zip'), 'wb').write(b'PK\x03\x04' + b'R38 deliberately corrupted zip payload for manual format selection; not a valid archive' * 3)
with zipfile.ZipFile(os.path.join(inputs, 'valid_unknown_format.zip'), 'w') as z:
    z.writestr('manifest.json', json.dumps({'format': 'r38-unknown-format', 'formatVersion': 1}))
    z.writestr('note.txt', 'not a GTBox asset pack or patch')
plan = {'dataDir': data, 'fixtureInfo': info, 'marks': mark, 'paths': {
    'csv': os.path.join(inputs, 'import_modified.csv'), 'jsonl': os.path.join(inputs, 'import_modified.jsonl'), 'json': os.path.join(inputs, 'import_modified.json'),
    'splitWholeIndex': os.path.join(split_whole, '_index.csv'), 'splitWholeDir': split_whole, 'splitSingleFile': single_file, 'splitSingleDir': split_single,
    'fixtureCsv': src_csv, 'fixtureJsonl': src_jsonl, 'fixtureJson': src_json, 'fixtureSplitDir': sd, 'filemap': filemap,
    'assetpack': os.path.join(fixture_exp, 'Ashfall_full.gtbpack'), 'gamepatch': os.path.join(fixture_exp, 'Ashfall_full.gtboxpatch'),
    'corruptZip': os.path.join(inputs, 'corrupt_unknown.zip'), 'validUnknownZip': os.path.join(inputs, 'valid_unknown_format.zip'),
    'project': os.path.join(data, 'projects', info['gameId'] + '.project.json'), 'glossary': gpath, 'tm': tm_file},
    'tmExistedBefore': tm_before, 'glossaryAfterRemoveExtraCount': len(gl2), 'extraGlossary': extra, 'glossarySourceRemoved': True}
open(os.path.join(inputs, 'import-plan.json'), 'w', encoding='utf-8').write(json.dumps(plan, ensure_ascii=False, indent=2))
print('INPUTS ready', inputs)
print('marks:', json.dumps(mark, ensure_ascii=False))
print('filemap:', filemap)
print('glossary count after removing extra:', len(gl2), 'tm existed before:', tm_before)
