# -*- coding: utf-8 -*-
"""R119b: static binding assertions + WCAG contrast calculations for ClipboardTranslateWindow."""
import json, re, sys
from pathlib import Path

xaml_path = Path(sys.argv[1])
out_path = Path(sys.argv[2])
xaml = xaml_path.read_text(encoding='utf-8')

def lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def rgb(hexs):
    hexs = hexs.lstrip('#')
    return tuple(int(hexs[i:i+2], 16) for i in (0, 2, 4))

def lum(c):
    r, g, b = c
    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)

def ratio(a, b):
    la, lb = lum(rgb(a)), lum(rgb(b))
    hi, lo = max(la, lb), min(la, lb)
    return round((hi + 0.05) / (lo + 0.05), 2)

def blend(top, bottom, alpha):
    t, b = rgb(top), rgb(bottom)
    return '#%02X%02X%02X' % tuple(round(alpha * t[i] + (1 - alpha) * b[i]) for i in range(3))

def check(name, ok, detail=''):
    return {'name': name, 'ok': bool(ok), 'detail': detail}

# FlatButton contains a nested <Style TargetType="TextBlock">, so slice up to the next top-level style key.
flat = xaml[xaml.index('<Style x:Key="FlatButton"'):xaml.index('<Style x:Key="DarkText"')]
checks = [
    check('FlatButton.ContentPresenter.Resources has implicit TextBlock style', '<ContentPresenter.Resources>' in flat and '<Style TargetType="TextBlock">' in flat),
    check('FlatButton TextBlock Foreground binds to ancestor Button Foreground', 'Property="Foreground" Value="{Binding Foreground, RelativeSource={RelativeSource AncestorType={x:Type Button}}}"' in flat),
    check('FlatButton disabled no longer uses whole-control Opacity 0.4', not re.search(r'IsEnabled[^<]*0\.4\b', flat, re.S)),
    check('FlatButton disabled uses solid paper #EDE3D0', 'Property="Background" Value="#EDE3D0"' in flat),
    check('FlatButton disabled uses deep brown text #453E32', 'Property="Foreground" Value="#453E32"' in flat),
    check('FlatButton disabled border #6E6758 1px', 'Property="BorderBrush" Value="#6E6758"' in flat and 'Property="BorderThickness" Value="1"' in flat),
    check('FlatButton disabled resets Opacity to 1', 'Property="Opacity" Value="1"' in flat),
    check('Button template Border carries BorderBrush/BorderThickness TemplateBinding', 'BorderBrush="{TemplateBinding BorderBrush}"' in flat and 'BorderThickness="{TemplateBinding BorderThickness}"' in flat),
]

page = '#F5EEE0'
# Enabled states: direct design colors from XAML styles/local attributes.
states = []
states.append(('关闭/✕ paper button: #17140F on #F5EEE0', '#17140F', '#F5EEE0'))
states.append(('复制译文 enabled: #FFFFFF on #17140F', '#FFFFFF', '#17140F'))
states.append(('重新翻译 enabled: #FFFFFF on #C8251C', '#FFFFFF', '#C8251C'))
states.append(('disabled CopyButton: #453E32 on #EDE3D0', '#453E32', '#EDE3D0'))
states.append(('disabled RetryButton: #453E32 on #EDE3D0', '#453E32', '#EDE3D0'))
# Hover: IsMouseOver sets Bd.Opacity=0.94 over window paper #F5EEE0 (whole group composited).
for label, fg, bg in [('复制译文 hover(.94)', '#FFFFFF', '#17140F'), ('重新翻译 hover(.94)', '#FFFFFF', '#C8251C'), ('关闭/✕ hover(.94)', '#17140F', '#F5EEE0')]:
    states.append((label, blend(fg, page, 0.94), blend(bg, page, 0.94)))
other = [
    ('kicker #C8251C on #F5EEE0', '#C8251C', '#F5EEE0'),
    ('muted label/status #6E6758 on #F5EEE0', '#6E6758', '#F5EEE0'),
    ('SourceBox #17140F on #F5EEE0', '#17140F', '#F5EEE0'),
    ('TargetBox #F5EEE0 on #17140F', '#F5EEE0', '#17140F'),
    ('error status #C8251C on #F5EEE0', '#C8251C', '#F5EEE0'),
]
rows = []
for name, fg, bg in states + other:
    r = ratio(fg, bg)
    rows.append({'state': name, 'fg': fg, 'bg': bg, 'ratio': r, 'pass45': r >= 4.5})
payload = {'xaml': str(xaml_path), 'staticChecks': checks, 'contrast': rows, 'method': 'WCAG 2.x relative luminance; hover computed by alpha-compositing group Opacity .94 over window paper #F5EEE0'}
out_path.write_text(json.dumps(payload, ensure_ascii=False, indent=1) + '\n', encoding='utf-8')
for c in checks:
    print(('PASS ' if c['ok'] else 'FAIL ') + c['name'])
for r in rows:
    print(f"{'OK ' if r['pass45'] else 'LOW'} {r['ratio']:5.2f} {r['state']} (fg={r['fg']} bg={r['bg']})")
print('staticChecks all pass =', all(c['ok'] for c in checks), '; contrast all >=4.5 =', all(r['pass45'] for r in rows))
