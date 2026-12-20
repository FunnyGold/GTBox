import sys, json, os, re
# 用法: patch_project.py <project.json> <mode: json-only|all> [marker]
# 把项目里的已提取条目填上确定性“译文”，用于隔离副本的真实回写/启动验证（不联网、不改原始游戏）。
proj_path = sys.argv[1]
mode = sys.argv[2] if len(sys.argv) > 2 else 'json-only'
marker = sys.argv[3] if len(sys.argv) > 3 else '【中】'
with open(proj_path, 'r', encoding='utf-8') as f:
    proj = json.load(f)
segs = proj.get('Segments') or proj.get('segments')
n = 0
for s in segs:
    f = (s.get('File') or s.get('file') or '')
    orig = s.get('Original') or s.get('original') or ''
    if mode == 'json-only':
        if not f.lower().startswith('pck|json/'):
            s['Excluded'] = True
            continue
    # 统一用可识别的中文标记 + 原意短译（长度充足，便于 OCR/截图识别）
    trans = marker + '汉化测试文本：' + (orig[:40] if orig else '')
    s['Translated'] = trans
    s['Excluded'] = False
    n += 1
with open(proj_path, 'w', encoding='utf-8') as f:
    json.dump(proj, f, ensure_ascii=False, indent=1)
print('patched', n, 'segments; mode=', mode)
