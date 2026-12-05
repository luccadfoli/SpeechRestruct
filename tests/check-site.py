"""Check generated static SEO pages and local crawl paths without dependencies."""
from html.parser import HTMLParser
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
from urllib.parse import unquote, urljoin, urlsplit
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / 'docs'
BASE = 'https://luccadfoli.github.io/SpeechRestruct/'


class Page(HTMLParser):
    def __init__(self, file):
        super().__init__(convert_charrefs=True)
        self.file = file
        self.links, self.ids, self.canonicals, self.descriptions = [], set(), [], []
        self.h1 = 0
        self.title, self.text, self.schemas = '', [], []
        self.in_title = self.in_schema = False
        self.schema = ''
        self.feed(file.read_text(encoding='utf-8'))

    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if 'id' in a:
            assert a['id'] not in self.ids, f'{self.file}: duplicate id {a["id"]}'
            self.ids.add(a['id'])
        if tag == 'a' and a.get('href'):
            self.links.append(a['href'])
        if tag == 'img':
            assert 'alt' in a, f'{self.file}: missing image alt'
            self.links.append(a['src'])
        if tag == 'link':
            if a.get('rel') == 'canonical':
                self.canonicals.append(a['href'])
            elif a.get('rel') in ('stylesheet', 'icon'):
                self.links.append(a['href'])
        if tag == 'script' and a.get('src'):
            self.links.append(a['src'])
        if tag == 'meta' and a.get('name') == 'description':
            self.descriptions.append(a['content'])
        if tag == 'meta' and a.get('name') == 'robots':
            assert 'noindex' not in a.get('content', ''), f'{self.file}: noindex'
        if tag == 'h1':
            self.h1 += 1
        if tag == 'title':
            self.in_title = True
        if tag == 'script' and a.get('type') == 'application/ld+json':
            self.in_schema = True
            self.schema = ''

    def handle_endtag(self, tag):
        if tag == 'title':
            self.in_title = False
        if tag == 'script' and self.in_schema:
            self.schemas.append(json.loads(self.schema))
            self.in_schema = False

    def handle_data(self, text):
        if self.in_title:
            self.title += text
        if self.in_schema:
            self.schema += text
        else:
            self.text.append(text)


def main():
    # Generation must be deterministic so edits to sources cannot silently leave stale pages.
    files = list(DOCS.rglob('*.html')) + [DOCS / 'sitemap.xml']
    before = {p: p.read_bytes() for p in files}
    subprocess.run([sys.executable, str(ROOT / 'scripts/build-search-pages.py')], check=True)
    assert all(p.read_bytes() == data for p, data in before.items()), 'Generated pages were stale; review and commit regenerated output, then rerun.'
    pages = {p.resolve(): Page(p) for p in DOCS.rglob('*.html')}
    titles, descriptions, canonicals = set(), set(), set()
    crawl = {}
    for file, page in pages.items():
        source = file.read_text(encoding='utf-8')
        style_version = hashlib.sha256((DOCS / 'styles.css').read_bytes().replace(b'\r\n', b'\n')).hexdigest()[:12]
        assert f'styles.css?v={style_version}' in source, f'{file}: stale stylesheet reference'
        assert 'Lucca DF Oliveira' not in source, f'{file}: outdated author name'
        rel = file.relative_to(DOCS.resolve()).as_posix()
        url = BASE + (rel[:-10] if rel.endswith('index.html') else rel)
        assert page.h1 == 1, f'{rel}: expected one h1'
        assert page.title and page.title not in titles, f'{rel}: duplicate/missing title'
        titles.add(page.title)
        assert len(page.descriptions) == 1, f'{rel}: expected one description'
        assert page.descriptions[0] not in descriptions, f'{rel}: duplicate description'
        descriptions.add(page.descriptions[0])
        assert page.canonicals == [url], f'{rel}: canonical does not match URL {url}'
        canonicals.add(url)
        assert page.schemas, f'{rel}: missing JSON-LD'
        crawl[url] = set()
        for href in page.links:
            target = urlsplit(urljoin(url, href))
            if target.scheme not in ('http', 'https') or target.netloc != urlsplit(BASE).netloc:
                continue
            assert target.path.startswith('/SpeechRestruct/'), f'{rel}: escaped project URL: {href}'
            path = DOCS / unquote(target.path[len('/SpeechRestruct/'):])
            if path.is_dir():
                path = path / 'index.html'
            assert path.is_file(), f'{rel}: broken link: {href}'
            if target.fragment and path.resolve() in pages:
                assert unquote(target.fragment) in pages[path.resolve()].ids, f'{rel}: missing anchor: {href}'
            if path.resolve() in pages:
                crawl[url].add(pages[path.resolve()].canonicals[0])
        if '/guides/' in url:
            assert 'class="guide-page"' in source, f'{rel}: missing shared page layout'
            assert 'rel="author"' in source and '>Lucca Oliveira</a>' in source, f'{rel}: incorrect byline'
            words = len(re.findall(r"\b[\w'-]+\b", ' '.join(page.text)))
            assert words > 250, f'{rel}: unexpectedly thin page ({words} words)'
            print(f'{rel}: {words} words, metadata and links OK')
    xml = ET.parse(DOCS / 'sitemap.xml')
    listed = [e.text for e in xml.findall('.//{*}loc')]
    assert len(listed) == len(set(listed)), 'duplicate sitemap URL'
    assert set(listed) == canonicals, 'sitemap does not match canonical pages'
    reached, todo = set(), [BASE]
    while todo:
        url = todo.pop()
        if url not in reached:
            reached.add(url)
            todo.extend(crawl[url] - reached)
    assert reached == canonicals, 'orphan pages not reachable from homepage'
    print(f'PASS: {len(pages)} pages; unique metadata, valid JSON-LD, sitemap coverage, local links and crawl reachability')


if __name__ == '__main__':
    main()
