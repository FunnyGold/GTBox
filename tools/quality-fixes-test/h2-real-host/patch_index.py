import io
root=r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host"
orig=open(root+r"\tools\index.html.orig","rb").read()
print("orig bytes",len(orig), orig[:60])
tag=b'        <script type="text/javascript" src="js/h2_probe.js"></script>\r\n'
i=orig.rfind(b"</body>")
assert i>0
new=orig[:i]+tag+orig[i:]
open(root+r"\games\H2MvReal\www\index.html","wb").write(new)
print("new bytes",len(new), "contains probe", b"h2_probe.js" in new)
