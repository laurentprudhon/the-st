namespace TheST.Emulator.Analysis.Guide;

/// <summary>
/// The page's own text: the stylesheet and the script, taken verbatim from the committed page the
/// scratch builder produced (the design the guide is read with — #565 keeps it). The script's two
/// jobs are the Download button (the page re-serialised from <c>documentElement.outerHTML</c>) and
/// the sidebar filter; the download's file name is the manifest's <c>output</c>.
/// </summary>
public static class GuideTemplate
{
    /// <summary>Replaced by the manifest's output file name in <see cref="Script"/>.</summary>
    public const string OutputToken = "{output}";

    public const string Style = """

:root{
  --bg:#0b0f14; --bg2:#0e131a; --panel:#121820; --panel2:#0f141b; --line:#1e2733; --line2:#2a3542;
  --text:#d9e2ec; --muted:#8fa0b3; --dim:#6f8092;
  --amber:#f2b84b; --amber-dim:#a67c2a; --green:#5fd38d; --blue:#7cc4ff; --red:#ff7b72; --violet:#b997ff;
  --mono: ui-monospace, SFMono-Regular, "SF Mono", Menlo, Consolas, "Liberation Mono", monospace;
  --sans: system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
}
*{box-sizing:border-box}
html{scroll-behavior:smooth}
body{margin:0;background:var(--bg);color:var(--text);font-family:var(--sans);font-size:16.5px;line-height:1.65;
  background-image:radial-gradient(1200px 600px at 75% -10%, rgba(242,184,75,.07), transparent 60%),
                   radial-gradient(900px 500px at 0% 20%, rgba(124,196,255,.05), transparent 55%);}
a{color:var(--blue);text-decoration:none}
a:hover{text-decoration:underline}
code.code{font-family:var(--mono);font-size:.86em;background:#17202c;border:1px solid #223044;border-radius:5px;padding:.08em .38em;color:#e7edf5}
code.code.addr{color:#ffd479;border-color:#3a3220;background:#1b1913}
code.code.cite{color:#a9d8ff;border-color:#1f3247;background:#111c27}
.layout{display:grid;grid-template-columns:300px minmax(0,1fr);max-width:1500px;margin:0 auto}
aside{position:sticky;top:0;align-self:start;height:100vh;overflow:auto;background:linear-gradient(180deg,#0d1218,#0a0e13);
  border-right:1px solid var(--line);padding:22px 16px 40px}
.brand{display:flex;align-items:center;gap:10px;margin:0 6px 14px}
.brand .mark{width:34px;height:34px;border-radius:8px;background:linear-gradient(135deg,#f2b84b,#c47a1a);display:grid;place-items:center;color:#1a1206;font-weight:800;font-family:var(--mono);font-size:13px}
.brand b{display:block;font-size:15px;letter-spacing:.02em}
.brand small{color:var(--muted);font-size:11px;letter-spacing:.08em;text-transform:uppercase}
.search{width:100%;margin:6px 0 14px;background:#0c1219;border:1px solid var(--line);border-radius:8px;color:var(--text);
  padding:8px 10px;font-size:13px;outline:none}
nav ul{list-style:none;margin:0;padding:0}
.nav-item{margin-bottom:4px}
.nav-link{display:block;padding:6px 8px;border-radius:7px;color:#cfd9e4;font-size:13.5px;line-height:1.35}
.nav-link:hover{background:#131b25;text-decoration:none;color:#fff}
.nav-k{display:block;font-size:10px;letter-spacing:.1em;text-transform:uppercase;color:var(--dim);font-weight:600}
.nav-subs{margin:2px 0 8px 8px;padding-left:8px;border-left:1px solid var(--line)}
.nav-sub{display:block;padding:3px 6px;border-radius:5px;color:var(--muted);font-size:12px;line-height:1.35}
.nav-sub:hover{background:#121a23;color:#dfe8f2;text-decoration:none}
.sidebar-foot{margin:22px 6px 0;padding-top:14px;border-top:1px solid var(--line);color:var(--dim);font-size:11px;line-height:1.5}
main{padding:0 44px 90px;min-width:0}
.wrap{max-width:960px;margin:0 auto}
.hero{padding:56px 0 30px;border-bottom:1px solid var(--line);margin-bottom:34px}
.kicker{font-size:11px;letter-spacing:.18em;text-transform:uppercase;color:var(--amber);font-weight:700;margin-bottom:12px}
h1.title{font-size:clamp(30px,4vw,46px);line-height:1.08;margin:0 0 14px;letter-spacing:-.015em;color:#f2f5f9;font-weight:800}
h1.title span{color:var(--amber)}
.lede{font-size:17.5px;color:#b9c6d4;max-width:780px;margin:0 0 22px}
.badges{display:flex;flex-wrap:wrap;gap:8px;margin:16px 0 18px}
.badge{font-size:12px;color:#cfd9e4;background:#111821;border:1px solid var(--line);border-radius:999px;padding:4px 11px;font-family:var(--mono)}
.badge b{color:var(--amber)}
.badge.g b{color:var(--green)}
.hero-meta{color:var(--muted);font-size:13px;max-width:820px}
.dl-btn{position:fixed;top:16px;right:18px;z-index:50;display:inline-flex;align-items:center;gap:8px;background:var(--amber);
  color:#1a1206;border:0;border-radius:10px;padding:9px 14px;font-weight:700;font-size:13px;cursor:pointer;font-family:var(--sans)}
.chapter{padding:8px 0 30px;border-bottom:1px solid var(--line);margin-bottom:34px;scroll-margin-top:18px}
.chapter h1{font-size:clamp(24px,2.6vw,32px);line-height:1.15;margin:6px 0 18px;letter-spacing:-.01em;color:#f4f7fb}
.chapter h2{font-size:20px;margin:36px 0 12px;padding-left:12px;border-left:3px solid var(--amber-dim);color:#eef3f8;scroll-margin-top:18px}
.chapter h3{font-size:16px;margin:26px 0 8px;color:var(--blue);font-weight:600}
p{margin:9px 0 13px;max-width:86ch}
.chapter ul,.chapter ol{padding-left:22px;margin:8px 0 14px}
.chapter li{margin:5px 0;max-width:86ch}
strong{color:#f1f5fa}
em{color:#c6d2df}
hr{border:0;border-top:1px solid var(--line);margin:26px 0}
blockquote{margin:14px 0;padding:10px 16px;border-left:3px solid var(--blue);background:#0f1620;border-radius:0 8px 8px 0;color:#c3d0de}
.table-wrap{overflow-x:auto;margin:14px 0 20px;border:1px solid var(--line);border-radius:10px;background:var(--panel2)}
table{border-collapse:collapse;width:100%;font-size:14px;line-height:1.5}
th{text-align:left;background:#141c26;color:#cbd6e3;font-weight:600;padding:9px 12px;border-bottom:1px solid var(--line2)}
td{padding:8px 12px;border-bottom:1px solid #18202b;vertical-align:top}
tr:last-child td{border-bottom:0}
tbody tr:nth-child(even){background:#0e141c}
pre.codeblock{margin:16px 0 22px;padding:14px 16px;background:#0a0f15;border:1px solid var(--line);border-radius:10px;overflow-x:auto;font-size:13px;line-height:1.5}
pre.codeblock code{font-family:var(--mono);color:#dbe6f1;white-space:pre}
img{max-width:100%;height:auto;image-rendering:pixelated;border-radius:6px}
img.heroimg{display:block;margin:0 0 26px;width:320px;max-width:100%;border:1px solid var(--line)}
img.atlas{max-height:420px;width:auto;display:block;margin:14px 0;border:1px solid var(--line);background:#0a0e13}
img.banner{display:block;margin:10px 0;width:320px;max-width:100%;border:1px solid var(--line)}
img.m{max-height:280px;width:auto;display:inline-block;margin:6px 8px 6px 0;border:1px solid var(--line);background:#0a0e13}
.palette-block{margin:18px 0 24px;padding:16px;background:linear-gradient(180deg,#10161e,#0d1218);border:1px solid var(--line);border-radius:14px}
.palette-title{font-size:12px;color:var(--muted);margin:0 0 8px;font-family:var(--mono)}
.sw-grid{display:grid;grid-template-columns:repeat(16,minmax(0,1fr));gap:5px;margin-bottom:14px}
.sw{display:flex;flex-direction:column;align-items:center;gap:3px;font-size:10px;font-family:var(--mono);color:var(--muted)}
.sw .chip{width:100%;height:28px;border-radius:5px;border:1px solid #ffffff1a}
.sw b{color:#d7e0ea}
.sw small{font-size:9px;color:var(--dim)}
.audio-title{font-size:13px;color:var(--muted);margin:22px 0 6px;font-family:var(--mono)}
audio{width:100%;max-width:560px;display:block;margin:0 0 6px}
figure.guide-map{margin:18px 0 22px;padding:0}
figure.guide-map figcaption{font-size:12px;color:var(--muted);margin:8px 0 0;font-family:var(--mono)}
.guide-map-open{display:block;width:100%;padding:0;margin:0;background:#0a0e13;border:1px solid var(--line);border-radius:10px;cursor:zoom-in;overflow:hidden;text-align:center}
.guide-map-open img{display:block;max-width:100%;height:auto;margin:0 auto;border-radius:0;image-rendering:auto}
.guide-map-close{display:none}
.guide-map-hint{display:block;margin:6px 0 0;font-size:12px;color:var(--dim);font-family:var(--mono)}
figure.guide-map.open{position:fixed;inset:0;z-index:200;margin:0;background:rgba(6,9,13,.98);display:flex;flex-direction:column}
figure.guide-map.open .guide-map-open{flex:1 1 auto;min-height:0;width:100%;border:0;border-radius:0;cursor:default;overflow:auto;text-align:left;-webkit-overflow-scrolling:touch}
figure.guide-map.open .guide-map-open img{max-width:none;width:auto;height:auto;display:block;margin:0;image-rendering:pixelated}
figure.guide-map.open .guide-map-close{display:inline-block;position:fixed;top:12px;right:14px;z-index:201;background:var(--amber);color:#1a1206;border:0;border-radius:8px;padding:7px 12px;font-weight:700;font-size:13px;cursor:pointer;font-family:var(--sans)}
figure.guide-map.open .guide-map-hint,figure.guide-map.open figcaption{display:none}
.guide-map-stack{position:relative;display:inline-block;max-width:100%;vertical-align:top}
.guide-map-stack>img{display:block;margin:0}
.guide-map-layer{position:absolute;inset:0;width:100%;height:100%;pointer-events:none}
figure.guide-map.open .guide-map-stack{max-width:none}
figure.guide-map.open .guide-map-controls{display:none}
.guide-map-controls{display:flex;flex-wrap:wrap;gap:6px 16px;margin:8px 0 0;font-size:13px;font-family:var(--mono);color:var(--muted)}
.guide-map-check{display:inline-flex;align-items:center;gap:6px;cursor:pointer;user-select:none}
.guide-map-check input{margin:0;cursor:pointer}
.guide-map-check code{font-family:var(--mono);font-size:.86em;background:#17202c;border:1px solid #223044;border-radius:5px;padding:.05em .34em;color:#e7edf5}
a.dl-file{display:inline-block;font-family:var(--mono);font-size:13px;background:#111821;border:1px solid var(--line);border-radius:8px;padding:7px 12px}
footer{color:var(--dim);font-size:12px;padding:28px 0 10px;border-top:1px solid var(--line);max-width:960px;margin:0 auto}
@media (max-width:1020px){
  .layout{grid-template-columns:1fr}
  aside{position:static;height:auto;border-right:0;border-bottom:1px solid var(--line);padding:16px}
  nav ul{display:flex;flex-wrap:wrap;gap:4px}
  .nav-item{width:auto}
  .nav-subs{display:none}
  main{padding:0 20px 70px}
  .sw-grid{grid-template-columns:repeat(8,minmax(0,1fr))}
}
@media print{
  aside,.dl-btn,.search{display:none}
  body{background:#fff;color:#111}
  .layout{display:block}
}
""";

    public const string Script = """

(function(){
  var SRC = '<!DOCTYPE html>\n' + document.documentElement.outerHTML;
  var btn = document.getElementById('dl');
  btn.addEventListener('click', function(){
    var blob = new Blob([SRC], {type:'text/html;charset=utf-8'});
    var a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = '{output}';
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(function(){ URL.revokeObjectURL(a.href); }, 4000);
  });
  var input = document.getElementById('navsearch');
  input.addEventListener('input', function(){
    var q = input.value.toLowerCase();
    document.querySelectorAll('.nav-item').forEach(function(li){
      li.style.display = li.textContent.toLowerCase().indexOf(q) >= 0 ? '' : 'none';
    });
  });
  var assets = {};
  document.querySelectorAll('[data-asset]').forEach(function(el){
    var key = el.getAttribute('data-asset');
    var v = el.getAttribute('src') || el.getAttribute('href');
    if(v){ assets[key] = v; }
  });
  document.querySelectorAll('[data-asset]').forEach(function(el){
    if(el.getAttribute('src') || el.getAttribute('href')){ return; }
    var key = el.getAttribute('data-asset');
    if(assets[key]){ el.setAttribute(el.tagName === 'A' ? 'href' : 'src', assets[key]); }
  });
  document.querySelectorAll('figure.guide-map').forEach(function(fig){
    var pane = fig.querySelector('.guide-map-open');
    var close = fig.querySelector('.guide-map-close');
    if(!pane){ return; }
    fig.querySelectorAll('input[data-map-layer]').forEach(function(box){
      box.addEventListener('change', function(){
        var g = fig.querySelector('#' + box.getAttribute('data-map-layer'));
        if(g){ g.style.display = box.checked ? '' : 'none'; }
      });
    });
    function shut(){
      if(!fig.classList.contains('open')){ return; }
      fig.classList.remove('open');
      fig.removeAttribute('role');
      fig.removeAttribute('aria-modal');
      document.body.style.overflow = '';
      pane.focus({preventScroll:true});
    }
    pane.addEventListener('click', function(){
      if(fig.classList.contains('open')){ return; }
      fig.classList.add('open');
      fig.setAttribute('role','dialog');
      fig.setAttribute('aria-modal','true');
      document.body.style.overflow = 'hidden';
      pane.focus({preventScroll:true});
      pane.scrollTo({left:0, top:0, behavior:'instant'});
    });
    if(close){ close.addEventListener('click', shut); }
    fig.addEventListener('keydown', function(e){
      if(!fig.classList.contains('open')){ return; }
      if(e.key === 'Escape'){
        e.preventDefault();
        shut();
        return;
      }
      var step = 80;
      var page = Math.max(120, Math.round(pane.clientHeight * 0.9));
      var dx = 0;
      var dy = 0;
      if(e.key === 'ArrowDown'){ dy = step; }
      else if(e.key === 'ArrowUp'){ dy = -step; }
      else if(e.key === 'ArrowRight'){ dx = step; }
      else if(e.key === 'ArrowLeft'){ dx = -step; }
      else if(e.key === 'PageDown' || e.key === ' '){ dy = page; }
      else if(e.key === 'PageUp'){ dy = -page; }
      else if(e.key === 'Home'){ pane.scrollTo({left:0, top:0, behavior:'instant'}); e.preventDefault(); return; }
      else if(e.key === 'End'){ pane.scrollTo({left:0, top:pane.scrollHeight, behavior:'instant'}); e.preventDefault(); return; }
      else { return; }
      e.preventDefault();
      pane.scrollBy({left:dx, top:dy, behavior:'instant'});
    });
  });
})();
""";
}
