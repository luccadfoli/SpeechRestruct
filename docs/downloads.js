async function showDownloadCount() {
  const installer = document.getElementById('download');
  const counter = document.getElementById('download-count');
  // Read the tag from the download link so the counter always follows that installer.
  const path = new URL(installer.href).pathname;
  const match = path.match(/^\/([^/]+\/[^/]+)\/releases\/download\/([^/]+)\/([^/]+)$/);
  if (!match) return;

  const [, repository, tag, filename] = match;
  try {
    const response = await fetch(`https://api.github.com/repos/${repository}/releases/tags/${tag}`, {
      headers: { Accept: 'application/vnd.github+json' },
      signal: AbortSignal.timeout(8000),
    });
    if (!response.ok) throw new Error('GitHub release unavailable');

    const release = await response.json();
    const count = release.assets.find(asset => asset.name === decodeURIComponent(filename))?.download_count;
    if (!Number.isSafeInteger(count) || count < 0) throw new Error('GitHub download count unavailable');

    const label = count === 1 ? 'installer download' : 'installer downloads';
    counter.textContent = `${new Intl.NumberFormat().format(count)} ${label} on GitHub`;
  } catch {
    counter.textContent = 'GitHub download count unavailable';
  }
  counter.hidden = false;
}

showDownloadCount();
