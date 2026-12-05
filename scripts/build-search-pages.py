"""Build checked-in GitHub Pages guides. Run with Python 3; no packages needed."""
from html import escape
import hashlib
import json
from pathlib import Path
import re
import xml.etree.ElementTree as ET

from site_articles import ARTICLES, FAQ

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / 'docs'
BASE = 'https://luccadfoli.github.io/SpeechRestruct/'
REPO = 'https://github.com/luccadfoli/SpeechRestruct'
DATE = '2026-12-05'
AUTHOR = 'Lucca Oliveira'
STYLE_VERSION = hashlib.sha256((DOCS / 'styles.css').read_bytes().replace(b'\r\n', b'\n')).hexdigest()[:12]


def metadata(title, description, path, schema):
    url = BASE + path
    return f'''<title>{escape(title)}</title>
  <meta name="description" content="{escape(description, quote=True)}">
  <link rel="canonical" href="{url}">
  <meta name="robots" content="index, follow">
  <meta property="og:type" content="{'website' if not path or path == 'guides/' else 'article'}">
  <meta property="og:site_name" content="SpeechRestruct">
  <meta property="og:title" content="{escape(title, quote=True)}">
  <meta property="og:description" content="{escape(description, quote=True)}">
  <meta property="og:url" content="{url}">
  <meta property="og:image" content="{BASE}assets/app.png">
  <meta property="og:image:alt" content="SpeechRestruct desktop dictation settings">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="twitter:title" content="{escape(title, quote=True)}">
  <meta name="twitter:description" content="{escape(description, quote=True)}">
  <meta name="twitter:image" content="{BASE}assets/app.png">
  <script type="application/ld+json">{json.dumps(schema, ensure_ascii=False).replace('<', chr(92) + 'u003c')}</script>'''


def cards(prefix=''):
    return '\n'.join(f'''<a class="guide-card" href="{prefix}{a['slug']}/"><h3>{escape(a['heading'])}</h3><p>{escape(a['summary'])}</p><span>Read guide →</span></a>''' for a in ARTICLES)


def render(path, title, heading, description, body, hub=False):
    prefix = '../' if hub else '../../'
    crumbs = [{'@type': 'ListItem', 'position': 1, 'name': 'SpeechRestruct', 'item': BASE},
              {'@type': 'ListItem', 'position': 2, 'name': 'Guides', 'item': BASE + 'guides/'}]
    if not hub:
        crumbs.append({'@type': 'ListItem', 'position': 3, 'name': heading, 'item': BASE + path})
    schema = {'@context': 'https://schema.org', '@graph': [
        {'@type': 'WebPage' if hub else 'Article', 'name': heading, 'headline': heading,
         'description': description, 'url': BASE + path, 'inLanguage': 'en',
         'dateModified': DATE, 'author': {'@type': 'Person', 'name': AUTHOR,
                                       'url': 'https://www.linkedin.com/in/lucca-df-oliveira'},
         'isPartOf': {'@type': 'WebSite', 'name': 'SpeechRestruct', 'url': BASE}},
        {'@type': 'BreadcrumbList', 'itemListElement': crumbs}]}
    html = f'''<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="theme-color" content="#11151c">
  {metadata(title, description, path, schema)}
  <link rel="icon" href="{prefix}assets/icon.ico">
  <link rel="stylesheet" href="{prefix}styles.css?v={STYLE_VERSION}">
</head>
<body class="guide-page">
  <a class="skip-link" href="#content">Skip to content</a>
  <header class="site-header shell">
    <a class="brand" href="{prefix}"><img src="{prefix}assets/icon.ico" alt="" width="32" height="32">SpeechRestruct</a>
    <nav aria-label="Main navigation"><a href="{prefix}#install">Download</a><a href="{prefix}guides/">Guides</a><a href="{REPO}">GitHub</a></nav>
  </header>
  <main class="shell reading" id="content">
    <nav class="breadcrumbs" aria-label="Breadcrumb"><a href="{prefix}">Home</a> / {'Guides' if hub else '<a href="../">Guides</a> / Article'}</nav>
    <article>
      <header class="article-header"><p class="eyebrow">Local dictation · Practical guides</p><h1>{escape(heading)}</h1><p class="article-meta">By <a rel="author" href="https://www.linkedin.com/in/lucca-df-oliveira">{AUTHOR}</a><span aria-hidden="true"> · </span><span>Updated <time datetime="{DATE}">5 December 2026</time></span></p></header>
      <div class="article-body">{body}</div>
    </article>
    <aside class="article-cta" aria-label="Download SpeechRestruct"><h2>Try it with your own words</h2><p>Windows installer and Mac preview downloads, with the recommended local models included.</p><a class="download" href="{prefix}#install">Get SpeechRestruct</a></aside>
    {'' if hub else '<nav class="related-guides" aria-label="More guides"><h2>More practical guides</h2><p><a href="../">Browse all guides</a> · <a href="../faq/">Frequently asked questions</a></p></nav>'}
  </main>
  <footer class="site-footer shell"><nav aria-label="Project and contact links"><a href="{prefix}guides/">Guides</a><a href="{REPO}/releases">GitHub releases</a><a href="https://www.linkedin.com/in/lucca-df-oliveira">LinkedIn</a><a href="mailto:luccadfoli@gmail.com">Contact Lucca</a></nav><p>Built with <a href="https://github.com/ggml-org/whisper.cpp">whisper.cpp</a>, <a href="https://github.com/ggml-org/llama.cpp">llama.cpp</a> and <a href="https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct">Qwen</a>. <a href="https://jrsoftware.org/isinfo.php">Inno Setup</a> packages the Windows installer. Component notices are included with the project.</p></footer>
</body>
</html>
'''
    target = DOCS / path / 'index.html'
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(html, encoding='utf-8')


def build():
    for a in ARTICLES:
        render('guides/' + a['slug'] + '/', a['title'], a['heading'], a['description'], a['body'])
    render('guides/', 'Local AI Dictation Guides for Windows and Mac | SpeechRestruct',
           'A practical guide to local AI dictation',
           'Learn how offline dictation works, compare local AI with cloud speech tools, and set up SpeechRestruct on Windows or the Mac preview.',
           '<p class="lead">Choosing a dictation tool involves more than transcription speed. These guides explain where your words go, what local models need, and how to get readable text into the app you are using.</p><div class="guide-grid">' + cards() + '</div><h2>Still have a question?</h2><p>Read the <a href="faq/">dictation and installation FAQ</a> for shortcuts, permissions, history and model requirements. You can also <a href="mailto:luccadfoli@gmail.com">contact Lucca</a> with a problem or suggestion.</p>', True)
    render('guides/faq/', 'Offline Dictation FAQ: Installation, Privacy and Models | SpeechRestruct',
           'SpeechRestruct questions and answers',
           'Answers to common SpeechRestruct questions: offline use, Windows and Mac installation, shortcuts, privacy, history, RAM and custom local AI models.',
           '<p class="lead">Start here for quick answers about installing and using local dictation. The longer guides explain the setup and trade-offs in detail.</p>' + '\n'.join(f'<section class="faq-item"><h2>{escape(q)}</h2><p>{escape(a)}</p></section>' for q, a in FAQ))
    home = DOCS / 'index.html'
    html = home.read_text(encoding='utf-8')
    start, end = '<!-- search-metadata:start -->', '<!-- search-metadata:end -->'
    schema = {'@context': 'https://schema.org', '@graph': [
        {'@type': 'WebSite', 'name': 'SpeechRestruct', 'url': BASE, 'inLanguage': 'en'},
        {'@type': 'SoftwareApplication', 'name': 'SpeechRestruct', 'url': BASE,
         'applicationCategory': 'ProductivityApplication', 'operatingSystem': 'Windows 10 22H2+, Windows 11; macOS 13.3+ (preview)',
         'description': 'Local speech recognition and AI editing for desktop dictation, with bundled models and optional local model settings.',
         'image': BASE + 'assets/app.png', 'downloadUrl': REPO + '/releases',
         'author': {'@type': 'Person', 'name': AUTHOR, 'url': 'https://www.linkedin.com/in/lucca-df-oliveira'}}]}
    block = start + '\n  ' + metadata('SpeechRestruct — Offline AI Dictation for Windows & Mac',
        'Turn speech into clean text with local AI. SpeechRestruct includes offline speech recognition and editing models for Windows, with a Mac preview available.', '', schema) + '\n  ' + end
    if start in html:
        before, rest = html.split(start, 1)
        _, after = rest.split(end, 1)
        html = before + block + after
    else:
        html = html.replace('  <meta name="description" content="SpeechRestruct turns speech into clean text locally. Download for Windows or macOS.">\n', '')
        html = html.replace('<title>SpeechRestruct — Local dictation</title>', block)
    section_start, section_end = '<!-- guides:start -->', '<!-- guides:end -->'
    section = section_start + '''
    <section class="guides-section" id="guides" aria-labelledby="guides-title">
      <p class="eyebrow">Understand your tools</p>
      <h2 id="guides-title">Local dictation, explained</h2>
      <p class="section-intro">Looking for an offline Wispr Flow alternative? Start with what local processing changes, then find a setup that fits your computer.</p>
      <div class="guide-grid">''' + cards('guides/') + '''</div>
      <p class="guide-index-link"><a href="guides/">Browse the guides</a> · <a href="guides/faq/">Installation and dictation FAQ</a></p>
    </section>
    ''' + section_end
    if section_start in html:
        before, rest = html.split(section_start, 1)
        _, after = rest.split(section_end, 1)
        html = before + section + after
    else:
        html = html.replace('  </main>', '    ' + section + '\n  </main>')
    if '<a href="guides/">Guides</a>' not in html:
        html = html.replace('<a href="#install">Install</a>', '<a href="#install">Install</a>\n      <a href="guides/">Guides</a>')
    if 'class="skip-link"' not in html:
        html = html.replace('<body>', '<body>\n  <a class="skip-link" href="#main">Skip to content</a>').replace('<main class="shell">', '<main class="shell" id="main">')
    html = re.sub(r'href="styles\.css(?:\?v=[a-f0-9]+)?"', f'href="styles.css?v={STYLE_VERSION}"', html)
    home.write_text(html, encoding='utf-8')
    ET.register_namespace('', 'http://www.sitemaps.org/schemas/sitemap/0.9')
    ns = '{http://www.sitemaps.org/schemas/sitemap/0.9}'
    sitemap = ET.Element(ns + 'urlset')
    paths = ['', 'guides/'] + ['guides/' + a['slug'] + '/' for a in ARTICLES] + ['guides/faq/']
    for path in paths:
        entry = ET.SubElement(sitemap, ns + 'url')
        ET.SubElement(entry, ns + 'loc').text = BASE + path
    ET.indent(sitemap)
    ET.ElementTree(sitemap).write(DOCS / 'sitemap.xml', encoding='utf-8', xml_declaration=True)
    print(f'Built {len(paths)} indexable pages and sitemap.xml')


if __name__ == '__main__':
    build()
