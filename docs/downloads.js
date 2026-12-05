/* GitHub release assets are the source of truth for available platform downloads. */
const releaseRepository = 'luccadfoli/SpeechRestruct';
const downloadAssets = {
  'SpeechRestruct-Setup.exe': 'download',
  'SpeechRestruct-macOS-arm64.dmg': 'download-mac-arm64',
  'SpeechRestruct-macOS-x64.dmg': 'download-mac-x64',
};

async function showDownloadCount() {
  const counter = document.getElementById('download-count');
  const macStatus = document.getElementById('mac-download-status');
  try {
    let url = `https://api.github.com/repos/${releaseRepository}/releases?per_page=100`;
    let total = 0;
    let found = false;
    const available = new Set();
    while (url) {
      const response = await fetch(url, {
        headers: { Accept: 'application/vnd.github+json' },
        signal: AbortSignal.timeout(8000),
      });
      if (!response.ok) throw new Error('GitHub releases unavailable');
      const releases = await response.json();
      if (!Array.isArray(releases)) throw new Error('Invalid release response');
      for (const release of releases) {
        if (release.draft) continue;
        for (const asset of release.assets || []) {
          const id = downloadAssets[asset.name];
          if (!id) continue;
          if (!Number.isSafeInteger(asset.download_count) || asset.download_count < 0) throw new Error('Invalid download count');
          total += asset.download_count;
          found = true;
          if (!available.has(asset.name) && asset.state === 'uploaded') {
            const link = document.getElementById(id);
            const target = new URL(asset.browser_download_url);
            if (target.protocol !== 'https:' || target.hostname !== 'github.com' ||
                !target.pathname.startsWith(`/${releaseRepository}/releases/download/`)) continue;
            link.href = target.href;
            link.removeAttribute('aria-disabled');
            link.removeAttribute('tabindex');
            available.add(asset.name);
          }
        }
      }
      const next = response.headers.get('Link')?.match(/<([^>]+)>;\s*rel="next"/)?.[1];
      if (next && new URL(next).origin !== 'https://api.github.com') throw new Error('Invalid pagination URL');
      url = next;
    }
    if (!found || !Number.isSafeInteger(total)) throw new Error('No installer downloads');
    counter.textContent = `${new Intl.NumberFormat().format(total)} total installer ${total === 1 ? 'download' : 'downloads'} across all Windows and Mac releases on GitHub`;
    const macs = [...available].filter(name => name.endsWith('.dmg'));
    macStatus.textContent = macs.length === 2 ? 'macOS 13.3+ · disk image · local models included · preview' :
      macs.length === 1 ? 'One Mac build is available. The other architecture is still being prepared.' :
      'macOS preview is being prepared. Downloads activate when Mac installers are attached to a release.';
  } catch {
    counter.textContent = 'GitHub download count unavailable';
    macStatus.textContent = 'Mac download availability could not be checked. Visit GitHub Releases for available installers.';
  }
  counter.hidden = false;
}

if (typeof document !== 'undefined') showDownloadCount();
