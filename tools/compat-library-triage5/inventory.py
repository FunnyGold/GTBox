# -*- coding: utf-8 -*-
"""只读盘点 H 安装版 library.json：不改 H 任何文件，输出到 stdout 或 --out 指定文件。
用法：python -X utf8 inventory.py [--out <external.json>] [--path <library.json>]
"""
import json, os, sys, argparse, datetime

DEFAULT_LIB = r"H:\Game\Other\GTBox\data\library.json"

def dir_size(root, limit_files=200000):
    total = 0; files = 0; errors = 0
    try:
        with os.scandir(root) as it0:
            stack = [root]
    except OSError:
        return -1, 0, 1
    stack = [root]
    while stack:
        d = stack.pop()
        try:
            with os.scandir(d) as it:
                for e in it:
                    try:
                        if e.is_dir(follow_symlinks=False):
                            stack.append(e.path)
                        elif e.is_file(follow_symlinks=False):
                            total += e.stat(follow_symlinks=False).st_size
                            files += 1
                            if files >= limit_files:
                                return total, files, errors
                    except OSError:
                        errors += 1
        except OSError:
            errors += 1
    return total, files, errors

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--out', default='')
    ap.add_argument('--path', default=DEFAULT_LIB)
    ap.add_argument('--no-size', action='store_true')
    a = ap.parse_args()
    with open(a.path, 'r', encoding='utf-8') as f:
        lib = json.load(f)
    rows = []
    for i, g in enumerate(lib, 1):
        ex = g.get('ExePath', '') or ''
        root = g.get('RootDir', '') or ''
        exists = os.path.isfile(ex)
        root_exists = os.path.isdir(root)
        size = files = errs = None
        if not a.no_size:
            if root_exists:
                size, files, errs = dir_size(root)
            else:
                size, files, errs = -1, 0, 1
        rows.append({
            'n': i, 'id': g.get('Id', ''), 'title': g.get('Title', ''),
            'engineId': g.get('EngineId', ''), 'engineName': g.get('EngineName', ''),
            'exePath': ex, 'rootDir': root, 'exeExists': exists, 'rootExists': root_exists,
            'sizeBytes': size, 'sizeGB': (round(size / (1024 ** 3), 3) if isinstance(size, int) and size > 0 else 0),
            'files': files, 'scanErrors': errs,
            'addedAt': g.get('AddedAt', 0), 'lastLaunchAt': g.get('LastLaunchAt', 0),
        })
    out = {'generatedAt': datetime.datetime.now().isoformat(timespec='seconds'), 'source': a.path, 'count': len(rows), 'games': rows}
    text = json.dumps(out, ensure_ascii=False, indent=2)
    if a.out:
        os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
        with open(a.out, 'w', encoding='utf-8') as f:
            f.write(text + '\n')
    for r in rows:
        print('%02d | %-9s | %-22s | %s | exe=%s root=%s | %.3f GB (%s files, err %s) | %s' % (
            r['n'], r['engineId'], r['engineName'][:22], r['title'][:72], r['exeExists'], r['rootExists'],
            r['sizeGB'] or 0, r['files'], r['scanErrors'], r['exePath']))
    print('count=%d exeMissing=%d' % (len(rows), sum(1 for r in rows if not r['exeExists'])))

if __name__ == '__main__':
    main()
