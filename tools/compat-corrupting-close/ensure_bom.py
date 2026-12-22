p = r"H:\File\DeepSeek\GTBox\tools\compat-corrupting-close\run-close-test.ps1"
b = open(p, "rb").read()
if not b.startswith(b"\xef\xbb\xbf"):
    open(p, "wb").write(b"\xef\xbb\xbf" + b)
print("bom ok; gameDirOverride present:", b"gameDirOverride" in b)
