import os, re, sys
root = sys.argv[1]
pats = [p.encode() for p in sys.argv[2:]]
for f in sorted(os.listdir(root)):
    b = open(os.path.join(root, f), 'rb').read()
    for pat in pats:
        idx = b.find(pat)
        if idx >= 0:
            s = b[max(0, idx - 30):idx + 60]
            print(f, pat.decode(), repr(s))
