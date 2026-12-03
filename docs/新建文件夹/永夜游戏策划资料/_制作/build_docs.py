from pathlib import Path
from html import escape
import re, json, hashlib, shutil, zipfile

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT.parent / 'local_asr_test' / '全文_校对稿.txt'
DOCS = [
    ('01_游戏机制讨论整理', '游戏机制', '已确认约束、当前类型建议、光源操作、NPC边界与原型验证。', '讨论整理'),
    ('02_世界观设定整理', '世界观设定', '世界起源、永夜阶段、生命状态、四种命途、神器与科技。', '原稿归纳'),
    ('03_历史与人物整理', '历史与人物', '从永夜开始到四千年等待的时间线、人物档案与关系进程。', '原稿归纳'),
]

STYLE = r'''
:root{--ink:#20252c;--muted:#5e6772;--line:#d8dee5;--paper:#fff;--bg:#f5f6f8;--link:#175c78;--soft:#eef3f6}
*{box-sizing:border-box}html{scroll-behavior:smooth;scroll-padding-top:24px}body{margin:0;background:var(--bg);color:var(--ink);font-family:"Microsoft YaHei","PingFang SC",system-ui,sans-serif;font-size:16px;line-height:1.9}a{color:var(--link);text-decoration:none}a:hover{text-decoration:underline}button{font:inherit;font-size:13px;cursor:pointer;background:white;border:1px solid var(--line);border-radius:5px;padding:5px 12px;color:var(--ink)}.topbar{max-width:1240px;padding:17px 30px;margin:auto;display:flex;justify-content:space-between;gap:20px;align-items:center;font-size:13px}.toplinks{display:flex;gap:16px;align-items:center;flex-wrap:wrap}.shell{max-width:1240px;margin:0 auto 60px;display:grid;grid-template-columns:244px minmax(0,1fr);gap:20px;padding:0 30px}.sidebar{align-self:start;position:sticky;top:20px;max-height:calc(100vh - 40px);overflow-y:auto;padding:16px 10px 20px 0}.sidebar strong{display:block;color:#000;font-size:14px;margin:0 0 10px}.sidebar a{display:block;color:#4d5660;font-size:13px;line-height:1.55;padding:5px 8px;border-left:2px solid transparent}.sidebar a.sub{padding-left:20px;font-size:12px}.sidebar a:hover{color:#000;border-color:#175c78;text-decoration:none}.paper{background:var(--paper);padding:48px 52px 42px;border:1px solid #e4e8ed;min-width:0}.eyebrow{font-size:12px;letter-spacing:1px;color:var(--muted);margin:0 0 12px}.paper h1{font-size:31px;line-height:1.45;color:#000;margin:0 0 22px;font-weight:700;letter-spacing:.2px}.paper h2{font-size:22px;color:#000;line-height:1.5;margin:43px 0 16px}.paper h3{font-size:17px;color:#000;line-height:1.65;margin:27px 0 11px}.paper p{margin:0 0 16px;overflow-wrap:anywhere}.paper ul,.paper ol{margin:0 0 19px;padding-left:25px}.paper li{margin:6px 0;padding-left:3px}.paper p.source{font-size:12px;line-height:1.8;color:var(--muted);margin-top:10px}.table-wrap{overflow-x:auto;margin:20px 0 24px}.paper table{border-collapse:collapse;width:100%;font-size:13px;line-height:1.8;table-layout:auto}.paper th,.paper td{border:1px solid var(--line);padding:11px 12px;vertical-align:middle;text-align:left;overflow-wrap:anywhere;min-width:64px}.paper th{background:#e8f0f4;color:#000;font-weight:700}.paper tbody tr:nth-child(even){background:#fafbfd}.paper td:first-child{font-weight:500}.doc-end{border-top:1px solid var(--line);padding-top:22px;margin-top:40px;font-size:13px;color:var(--muted)}.doc-end a{margin-right:16px}.index{max-width:1000px;margin:0 auto 60px;padding:0 30px}.index .paper{padding:48px 52px}.contents{display:grid;gap:0;margin-top:30px}.entry{padding:24px 0;border-bottom:1px solid var(--line)}.entry h2{font-size:21px;margin:0 0 7px}.entry p{margin:0 0 10px;color:#46515e;font-size:15px}.entry .details{font-size:12px;color:var(--muted)}.entry .details a{margin-right:18px}.index ul{padding-left:25px}.status{display:inline-block;font-size:12px;margin-left:12px;font-weight:400;color:var(--muted)}.small{font-size:13px;color:var(--muted)}
@media(max-width:900px){.shell{grid-template-columns:1fr;padding:0 18px}.sidebar{position:static;max-height:220px;background:#fff;border:1px solid var(--line);padding:14px}.paper,.index .paper{padding:30px 26px}.topbar{padding:14px 18px}.paper h1{font-size:26px}.index{padding:0 18px}.paper table{font-size:12px}.paper th,.paper td{padding:9px 8px}}
@media print{@page{size:A4;margin:18mm 17mm}html,body{background:white;font-size:10.5pt;line-height:1.65}.topbar,.sidebar,.doc-end,.no-print{display:none!important}.shell,.index{display:block;max-width:none;padding:0;margin:0}.paper,.index .paper{padding:0;border:0}.paper h1{font-size:23pt;margin:0 0 16pt}.paper h2{font-size:15pt;margin:22pt 0 10pt;break-after:avoid}.paper h3{font-size:12pt;margin:16pt 0 8pt;break-after:avoid}.paper p{margin-bottom:9pt;orphans:3;widows:3}.paper li{margin:4pt 0}.paper table{font-size:9pt;line-height:1.6}.paper th,.paper td{padding:6pt 7pt;border:1px solid #bbb}.paper thead{display:table-header-group}.paper tr{break-inside:avoid}.table-wrap{overflow:visible;margin:12pt 0}.paper p.source{font-size:8.5pt}.entry{break-inside:avoid}a{color:inherit;text-decoration:none}*{-webkit-print-color-adjust:exact;print-color-adjust:exact}}
'''

def parse(text):
    lines=text.splitlines(); out=[]; toc=[]; title=''; i=0; slug=0
    while i<len(lines):
        line=lines[i].strip()
        if not line: i+=1; continue
        if line.startswith('# '): title=line[2:]; i+=1; continue
        m=re.match(r'^(#{2,3}) (.+)$',line)
        if m:
            level=len(m.group(1)); label=m.group(2); slug+=1; ident=f'section-{slug}'
            toc.append((level,ident,label));out.append(f'<h{level} id="{ident}">{escape(label)}</h{level}>');i+=1;continue
        if line.startswith('|'):
            rows=[]
            while i<len(lines) and lines[i].strip().startswith('|'):
                row=[x.strip() for x in lines[i].strip().strip('|').split('|')]
                if not all(re.fullmatch(r':?-+:?',x) for x in row): rows.append(row)
                i+=1
            assert len(set(map(len,rows)))==1, rows
            markup='<div class="table-wrap"><table><thead><tr>'+''.join(f'<th scope="col">{escape(x)}</th>' for x in rows[0])+'</tr></thead><tbody>'
            markup+=''.join('<tr>'+''.join(f'<td>{escape(x)}</td>' for x in row)+'</tr>' for row in rows[1:])
            out.append(markup+'</tbody></table></div>');continue
        if line.startswith('- ') or re.match(r'^\d+\. ',line):
            ordered=not line.startswith('- ');tag='ol' if ordered else 'ul';items=[]
            patt=r'^\d+\. ' if ordered else r'^- '
            while i<len(lines) and re.match(patt,lines[i].strip()):
                items.append(re.sub(patt,'',lines[i].strip()));i+=1
            out.append(f'<{tag}>'+''.join(f'<li>{escape(x)}</li>' for x in items)+f'</{tag}>');continue
        paras=[line]; i+=1
        while i<len(lines) and lines[i].strip() and not re.match(r'^(#|\||- |\d+\. )',lines[i].strip()):
            paras.append(lines[i].strip());i+=1
        textp=' '.join(paras); cls=' class="source"' if textp.startswith(('来源：','资料出处：','资料依据：')) else ''
        out.append(f'<p{cls}>{escape(textp)}</p>')
    return title,'\n'.join(out),toc

def wrapper(title, body):
    return f'<!doctype html>\n<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{escape(title)}</title><link rel="stylesheet" href="styles.css"></head><body>{body}</body></html>'

ROOT.mkdir(exist_ok=True)
(ROOT/'styles.css').write_text(STYLE,encoding='utf-8')
(ROOT/'来源').mkdir(exist_ok=True)
shutil.copy2(SOURCE,ROOT/'来源'/'全文_校对稿.txt')
stats=[]
for stem,label,desc,status in DOCS:
    raw=(ROOT/'正文'/f'{stem}.txt').read_text(encoding='utf-8')
    title,body,toc=parse(raw)
    nav=''.join(f'<a class="{"sub" if level==3 else "main"}" href="#{ident}">{escape(label_)}</a>' for level,ident,label_ in toc)
    top=f'<div class="topbar"><a href="00_阅读导航.html">永夜游戏策划资料</a><div class="toplinks"><a href="正文/{stem}.txt">纯文本</a><a href="来源/全文_校对稿.txt">原稿</a><button onclick="window.print()">打印或另存为 PDF</button></div></div>'
    footer='<div class="doc-end"><p>阅读其他资料</p>'+''.join(f'<a href="{s}.html">{escape(l)}</a>' for s,l,_,_ in DOCS if s!=stem)+'<p>整理日期 2026年10月28日 · 原稿内容与游戏改编提案分册记录</p></div>'
    html=wrapper(title,top+f'<div class="shell"><nav class="sidebar" aria-label="文档目录"><strong>目录</strong>{nav}</nav><main class="paper"><p class="eyebrow">永夜游戏策划资料 · {status}</p><h1>{escape(title)}</h1>{body}{footer}</main></div>')
    (ROOT/f'{stem}.html').write_text(html,encoding='utf-8')
    stats.append({'stem':stem,'title':title,'characters':len(raw),'sections':len(toc),'tables':body.count('<table>')})

entries=''
for (stem,label,desc,status),st in zip(DOCS,stats):
    entries+=f'<section class="entry"><h2><a href="{stem}.html">{label}</a><span class="status">{status}</span></h2><p>{desc}</p><div class="details"><a href="{stem}.html">打开文档</a><a href="正文/{stem}.txt">纯文本版本</a>{st["sections"]}个目录条目</div></section>'
intro='''<p>三份文档分别回答游戏怎样玩、世界怎样运行，以及故事怎样发生。游戏机制整理保留决策状态；世界观与人物资料保留原稿依据和需要核对的空白。</p>
<p>建议先读游戏机制的第1节了解已确认边界，再按需求查阅世界观规则和人物经历。原稿中的数值不等于新游戏已经确定的参数。</p>'''
end='''<h2>使用说明</h2><ul><li>每份文档有可点击目录；可用浏览器查找定位术语。</li><li>点击打印按钮可打印或另存为 PDF。版式会自动隐藏导航。</li><li>纯文本版本包含相同正文，便于修改、搜索和迁移到其他编辑器。</li><li>游戏机制中的已确认、当前建议、待验证和已撤回不可互相替代。</li><li>世界观中的原稿行号支持回查；未明示的细节没有补写为事实。</li></ul>
<h2>原始资料</h2><p><a href="来源/全文_校对稿.txt">全文校对稿</a>保留为原样副本，共514行。其内容包含完整结局。主文档不改动原始叙述，设定疑点集中收录在世界观册第11节。</p>
<p class="small">源文件位置：C:\\Users\\wuyu\\Desktop\\临时\\local_asr_test\\全文_校对稿.txt<br>整理日期：2026年10月28日。永夜为题材描述，游戏正式名称尚未确定。</p>'''
index=wrapper('永夜游戏策划资料阅读导航','<div class="topbar"><span>游戏设计资料</span><span>2026年10月28日</span></div><main class="index"><div class="paper"><p class="eyebrow">阅读导航</p><h1>永夜游戏策划资料</h1>'+intro+'<div class="contents">'+entries+'</div>'+end+'</div></main>')
(ROOT/'00_阅读导航.html').write_text(index,encoding='utf-8')
(ROOT/'阅读说明.txt').write_text('永夜游戏策划资料\n\n用浏览器打开 00_阅读导航.html。\n三份 HTML 文档带目录，支持查找与打印。正文文件夹内为对应纯文本。\n来源文件夹保留原稿副本，原文件未改动。\n游戏机制中的状态标记用于区分共识与提案；世界观和人物册保留原稿行号。\n游戏正式名称与最终类型均未确定。\n',encoding='utf-8')
manifest={'source_sha256':hashlib.sha256(SOURCE.read_bytes()).hexdigest(),'source_copy_sha256':hashlib.sha256((ROOT/'来源'/'全文_校对稿.txt').read_bytes()).hexdigest(),'source_lines':len(SOURCE.read_text(encoding='utf-8-sig').splitlines()),'documents':stats}
(ROOT/'_制作'/'内容核对.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
archive=ROOT.parent/'永夜游戏策划资料_20261028.zip'
with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as z:
    for p in sorted(ROOT.rglob('*')):
        if p.is_file() and '_制作' not in p.relative_to(ROOT).parts:
            z.write(p,Path(ROOT.name)/p.relative_to(ROOT))
print(json.dumps(manifest,ensure_ascii=False,indent=2))
print('Archive: '+str(archive))
