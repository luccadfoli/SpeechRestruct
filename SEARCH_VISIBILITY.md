# Search visibility and GitHub Pages

The public site is built from `docs/` on `main` at:
https://luccadfoli.github.io/SpeechRestruct/

## Publish

Commit and push the generated HTML, stylesheet, sitemap and generator. Wait for
the GitHub Pages deployment to succeed in Actions. Check the Guides link on the
live homepage. No Node build or server is required for these pages.

## Ask Google to discover the site

1. Open https://search.google.com/search-console/ with your Google account.
2. Add a **URL prefix** property for `https://luccadfoli.github.io/SpeechRestruct/`.
   A Domain property is unsuitable because you do not own `github.io`.
3. Choose an offered ownership verification method. For an HTML file, put
   Google's exact file in `docs/`, commit and push it, then verify after the Pages
   deployment. For an HTML meta tag, add Google's exact tag to the homepage head
   and deploy. Keep verification in place afterward. Do not use a made-up code.
4. In **Sitemaps**, submit
   `https://luccadfoli.github.io/SpeechRestruct/sitemap.xml`.
5. Use **URL inspection** for the homepage and guides. Request indexing if offered.
6. Watch indexing and search performance over time; fix reported crawl problems.

Google decides whether to index pages and where they rank. A sitemap, keywords or
structured data cannot guarantee placement. Crawling and indexing are separate
from a successful Pages deployment; changes may take days or longer to appear.
No Search Console ownership or indexing submission is performed by this code.

## Maintain content

The guides are substantial original pages answering distinct user questions, not
copies targeting tiny keyword variations. Keep instructions accurate, link guides
from the main site, and share the site where it answers a real question. Avoid
fabricated reviews, keyword stuffing, purchased links and download-count claims.

Edit `scripts/site_articles.py`, then run from the repository root:

```powershell
python scripts/build-search-pages.py
python tests/check-site.py
node tests/downloads.test.cjs
```

If `python` is unavailable, use the Python 3 launcher installed on your machine.
Commit generated files along with their sources. The homepage metadata and guide
section are generated between marker comments; edit the generator to change those.
Normal homepage sections stay directly editable in `docs/index.html`.

Set `DATE` in the generator when making substantive guide updates. Do not bump
dates for cosmetic rebuilds. New pages need unique titles, descriptions, headings,
canonical URLs, useful original content and internal links. Update the source list
so the sitemap includes them. Re-run the checks before publishing.

Each page includes canonical and sharing metadata. Guides contain Article/WebPage
and breadcrumb JSON-LD; the homepage describes the app without invented ratings,
reviews or licensing claims. FAQ content is readable HTML; no Google FAQ rich
result is promised. The generated sitemap lists the public canonical pages.

Do not add a pretend `docs/robots.txt` for SEO. This project lives in a subdirectory
of a shared GitHub Pages hostname; crawlers use `/robots.txt` at the hostname root,
not `/SpeechRestruct/robots.txt`. Nothing here needs a crawl exclusion. With a
future custom domain, revisit canonical URLs, sitemap URLs and root-level files.

## Sources reviewed 5 December 2026

- [Google developer SEO basics](https://developers.google.com/search/docs/fundamentals/get-started-developers)
- [Google technical eligibility requirements](https://developers.google.com/search/docs/essentials/technical)
- [Build and submit a sitemap](https://developers.google.com/search/docs/crawling-indexing/sitemaps/build-sitemap)
- [robots.txt location rules](https://developers.google.com/crawling/docs/robots-txt/create-robots-txt)
- [Structured data policies](https://developers.google.com/search/docs/appearance/structured-data/sd-policies)
- [Wispr Flow privacy](https://wisprflow.ai/privacy), linked from the comparison
  guide. Recheck competitor claims before editing; don't assume a privacy setting
  means offline processing.

The Mac preview's build status and on-device validation are different. Keep the
preview qualification and current feature limitations in the public guides until
real-device testing supports stronger claims.
