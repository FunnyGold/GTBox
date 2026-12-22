import re, io
p = r"E:\Downloads\DeepSeek\GTBox\tools\compat-corrupting-close\run-close-test.ps1"
s = open(p, "r", encoding="utf-8-sig").read()
if "'corruptingcold'" not in s:
    s = re.sub(r"(?m)^(\s*'sachiko'\s*=.*)$", r"\1\n    'corruptingcold' = @{ relExe = 'Corrupting_your_Guild_Demo_0.3.exe'; engine = 'godot'; engineName = 'Godot'; title = 'Corrupting_your_Guild_Demo_0.3'; observe = 22.0 }", s, count=1)
    open(p, "w", encoding="utf-8-sig", newline="\r\n").write(s)
print("has corruptingcold:", "'corruptingcold'" in s)
