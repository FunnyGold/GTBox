# -*- coding: utf-8 -*-
# 只读解析 Ren'Py RPA-3.0/3.2/2.0 归档（用游戏自带 python.exe 运行；不执行归档内任何代码）。
import sys, os, zlib, pickle, argparse

def load_index(path):
    with open(path, 'rb') as f:
        header = f.readline().decode('latin1').strip()
        parts = header.split()
        if parts[0] not in ('RPA-3.0', 'RPA-3.2', 'RPA-2.0'):
            raise SystemExit('unsupported header: ' + header[:80])
        if parts[0] == 'RPA-2.0':
            offset, key = int(parts[1], 16), 0
        elif parts[0] == 'RPA-3.2':
            offset, key = int(parts[2], 16), int(parts[1], 16)
        else:
            offset, key = int(parts[1], 16), int(parts[2], 16)
        f.seek(offset)
        raw = f.read()
    index = pickle.loads(zlib.decompress(raw))
    if isinstance(index, dict) and 'index' in index and isinstance(index['index'], dict):
        index = index['index']
    out = {}
    for name, val in index.items():
        entries = val if isinstance(val, list) else [val]
        chunks = []
        for ent in entries:
            if isinstance(ent, (tuple, list)) and len(ent) >= 2:
                a, b = ent[0], ent[1]
                prefix = ent[2] if len(ent) > 2 and isinstance(ent[2], bytes) else b''
                if isinstance(a, bytes): a = int.from_bytes(a, 'big')
                if isinstance(b, bytes): b = int.from_bytes(b, 'big')
                a ^= key; b ^= key
                # Ren'Py 索引条目为 (offset^key, dlen^key, prefix)：b 是数据长度（renpy/loader.py:148-151）
                chunks.append((a, b, prefix))
        out[str(name)] = chunks
    return out

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('rpa')
    ap.add_argument('--list', action='store_true')
    ap.add_argument('--match', default='')
    ap.add_argument('--out', default='')
    a = ap.parse_args()
    idx = load_index(a.rpa)
    print('FILES=%d' % len(idx))
    with open(a.rpa, 'rb') as f:
        for name in sorted(idx):
            if a.match and a.match not in name:
                continue
            chunks = idx[name]
            ln = sum(b + len(pre) for a, b, pre in chunks)
            if a.list:
                print('%9d  %s' % (ln, name))
            elif a.out:
                dst = os.path.join(a.out, name.replace('/', os.sep))
                os.makedirs(os.path.dirname(dst), exist_ok=True)
                with open(dst, 'wb') as g:
                    for off, dlen, pre in chunks:
                        f.seek(off)
                        g.write(pre)
                        g.write(f.read(dlen))
    if a.out and not a.list:
        print('EXTRACTED to', a.out)

if __name__ == '__main__':
    main()
