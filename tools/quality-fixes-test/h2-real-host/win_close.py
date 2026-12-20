import ctypes, ctypes.wintypes as wt, sys, time
u=ctypes.windll.user32
pid=int(sys.argv[1]); key=sys.argv[2] if len(sys.argv)>2 else "GTBox ·"
res=[]
CB=ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
def cb(h,l):
    if u.IsWindowVisible(h):
        n=u.GetWindowTextLengthW(h)
        if n:
            b=ctypes.create_unicode_buffer(n+1); u.GetWindowTextW(h,b,n+1)
            p=wt.DWORD(); u.GetWindowThreadProcessId(h,ctypes.byref(p))
            if p.value==pid and key in b.value: res.append((h,b.value))
    return True
u.EnumWindows(CB(cb),0)
print(res)
for h,t in res:
    if sys.argv[3:4]==["close"]:
        u.PostMessageW(h,0x0010,0,0); print("sent WM_CLOSE",h,t)
