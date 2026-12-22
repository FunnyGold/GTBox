using GTBox.Core.Engines;
using GTBox.Core.Models;

// Round18 P2 Electron regression: review cases B-G + attribute id=app + quoted const.
var cases = new (string Name, string Js, string[] Must, string[] MustNot)[] {
  ("B-line-comment-stale", "// const xn = \"0.0.0\";\nconst xn = \"0.38.2\"; r.innerHTML=`<div>A GAME v${xn}</div>`;", new[]{"A GAME v0.38.2"}, new[]{"v0.0.0"}),
  ("C-block-comment-stale", "/* var xn = '1.2.3'; */\nvar xn = '4.5.6'; r.innerHTML=`<div>Build v${xn}</div>`;", new[]{"Build v4.5.6"}, new[]{"v1.2.3"}),
  ("D-multiline-assignment", "const xn =\n  \"0.38.2\"; r.innerHTML=`<div>Build v${xn}</div>`;", new[]{"Build v0.38.2"}, new[]{"${xn}"}),
  ("E-amp-lt-double-decode", "const x = `<div>Use &amp;lt;b&amp;gt; to make bold</div>`;", new[]{"Use &lt;b&gt; to make bold"}, new[]{"Use <b> to make bold"}),
  ("E2-single-entity-normal", "const x = `<div>Use &lt;b&gt; now</div>`;", new[]{"Use <b> now"}, new[]{"&lt;b&gt;"}),
  ("F-normal-folding", "const xn=`0.38.2`; r.innerHTML=`<div>Build v${xn}</div>`;", new[]{"Build v0.38.2"}, new[]{"${xn}"}),
  ("G-string-assignment-shadow", "const doc = \"xn = '9.9.9'\"; const xn = \"0.38.2\"; r.innerHTML=`<div>Build v${xn}</div>`;", new[]{"Build v0.38.2"}, new[]{"v9.9.9"}),
  ("H-attr-id-app-not-folded", "const h=`<div id=\"app\">Welcome</div>`;const t=`Player ${id} joined`;const who=\"Guest\";const u=`Hello ${who}`;", new[]{"Welcome", "Hello Guest"}, new[]{"Player app", "${id}"}),
  ("I-quoted-const-version", "const xn='0.38.2'; r.innerHTML=`<div>A GAME BY DEV · v${xn}</div>`;", new[]{"A GAME BY DEV · v0.38.2"}, new[]{"${xn}"}),
};
int fails = 0;
foreach (var c in cases) {
  var tpl = ElectronAdapter.ExtractTemplateUiTexts(c.Js, new ExtractionOptions());
  var joined = string.Join(" | ", tpl);
  bool ok = c.Must.All(m => tpl.Any(t => t.Contains(m))) && c.MustNot.All(m => !tpl.Any(t => t.Contains(m)));
  if (!ok) fails++;
  Console.WriteLine((ok ? "PASS " : "FAIL ") + c.Name + " => " + joined);
}
Console.WriteLine(fails == 0 ? "ALL_PASS" : "FAILURES=" + fails);
Environment.ExitCode = fails == 0 ? 0 : 1;
