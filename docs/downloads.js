async function showDownloadCount() {
  const installer = document.getElementById('download');
  const counter = document.getElementById('download-count');
  // Use the download link to identify the repository and installer filename.
  const path = new URL(installer.href).pathname;
  const match = path.match(/^\/([^/]+\/[^/]+)\/releases\/download\/[^/]+\/([^/]+)$/);
  if (!match) return;

  const [, repository, filename] = match;
  const installerName = decodeURIComponent(filename);
  try {
    const options = {
      headers: { Accept: 'application/vnd.github+json' },
      signal: AbortSignal.timeout(8000),
    };
    let releasesUrl = `https://api.github.com/repos/${repository}/releases?per_page=100`;
    let total = 0;
    let foundInstaller = false;

    while (releasesUrl) {
      const response = await fetch(releasesUrl, options);
      if (!response.ok) throw new Error('GitHub releases unavailable');

      const releases = await response.json();
      for (const release of releases) {
        const asset = release.assets.find(asset => asset.name === installerName);
        if (!asset) continue;

        const count = asset.download_count;
        if (!Number.isSafeInteger(count) || count < 0) throw new Error('GitHub download count unavailable');
        total += count;
        foundInstaller = true;
      }
      releasesUrl = response.headers.get('Link')?.match(/<([^>]+)>;\s*rel="next"/)?.[1];
    }

    if (!foundInstaller || !Number.isSafeInteger(total)) throw new Error('GitHub download total unavailable');

    const label = total === 1 ? 'total installer download' : 'total installer downloads';
    counter.textContent = `${new Intl.NumberFormat().format(total)} ${label} on GitHub`;
  } catch {
    counter.textContent = 'GitHub download count unavailable';
  }
  counter.hidden = false;
}

showDownloadCount();
