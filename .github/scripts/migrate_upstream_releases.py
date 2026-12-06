import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time
from urllib.parse import quote

SOURCE = 'BCUninstaller/Bulk-Crap-Uninstaller'
TARGET = 'crazysmile-PhD/Bulk-Crap-Uninstaller'
MARKER = 'Historical release copied from the upstream project.'

def gh(*args):
    return subprocess.run(['gh', *args], check=True, stdout=subprocess.PIPE).stdout.decode('utf-8')

def api(path):
    return json.loads(gh('api', path))

def pages(path):
    return [item for page in json.loads(gh('api', '--paginate', '--slurp', path + '?per_page=100')) for item in page]

def digest(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b''):
            h.update(chunk)
    return 'sha256:' + h.hexdigest()

def asset_download(repo, tag, asset, directory):
    gh('release', 'download', tag, '--repo', repo, '--pattern', asset['name'], '--dir', str(directory))
    path = directory / asset['name']
    if not path.is_file() or path.stat().st_size != asset['size']:
        raise RuntimeError('Downloaded asset size mismatch: ' + asset['name'])
    actual = digest(path)
    if asset.get('digest') and asset['digest'] != actual:
        raise RuntimeError('Downloaded asset digest mismatch: ' + asset['name'])
    return path, actual

source_refs = {x['ref']: x['object']['sha'] for x in pages(f'repos/{SOURCE}/git/matching-refs/tags/')}
target_refs = {x['ref']: x['object']['sha'] for x in pages(f'repos/{TARGET}/git/matching-refs/tags/')}
releases = pages(f'repos/{SOURCE}/releases')
existing = {r['tag_name']: r for r in pages(f'repos/{TARGET}/releases')}
for release in releases:
    ref = 'refs/tags/' + release['tag_name']
    if ref not in source_refs or source_refs[ref] != target_refs.get(ref):
        raise RuntimeError('Missing or conflicting tag: ' + ref)
    if release['tag_name'] in existing and MARKER not in (existing[release['tag_name']]['body'] or ''):
        raise RuntimeError('Existing release is not a previous migration: ' + release['tag_name'])

latest = api(f'repos/{SOURCE}/releases/latest')['tag_name']
for release in sorted(releases, key=lambda x: x['published_at']):
    tag = release['tag_name']
    print('Migrating', tag, flush=True)
    if tag not in existing:
        note = (f"> {MARKER} Original publication: {release['published_at']}; "
                f"original author: @{release['author']['login']}. [Upstream release]({release['html_url']})\n\n"
                + (release['body'] or ''))
        with tempfile.TemporaryDirectory() as notes_dir:
            note_path = Path(notes_dir) / 'notes.md'
            note_path.write_text(note, encoding='utf-8')
            cmd = ['release', 'create', tag, '--repo', TARGET, '--verify-tag', '--draft', '--title', release['name'] or tag, '--notes-file', str(note_path)]
            if release['prerelease']:
                cmd.append('--prerelease')
            gh(*cmd)
    current = None
    for attempt in range(15):
        current = next((r for r in pages(f'repos/{TARGET}/releases') if r['tag_name'] == tag), None)
        if current:
            break
        time.sleep(2)
    if not current:
        raise RuntimeError('Created release did not appear in the API: ' + tag)
    target_assets = {a['name']: a for a in current['assets']}
    if set(target_assets) - {a['name'] for a in release['assets']}:
        raise RuntimeError('Unexpected target assets: ' + tag)
    if not current['draft']:
        if len(target_assets) != len(release['assets']) or any(
            a['name'] not in target_assets or target_assets[a['name']]['size'] != a['size']
            for a in release['assets']
        ):
            raise RuntimeError('Previously verified release has changed: ' + tag)
        print('Previously verified', tag, flush=True)
        continue
    for asset in release['assets']:
        with tempfile.TemporaryDirectory() as tmp:
            src_dir = Path(tmp) / 'source'
            src_dir.mkdir()
            path, src_hash = asset_download(SOURCE, tag, asset, src_dir)
            if asset['name'] not in target_assets:
                if not current['draft']:
                    raise RuntimeError('Published release is missing an asset: ' + tag)
                upload_url = f"https://uploads.github.com/repos/{TARGET}/releases/{current['id']}/assets?name={quote(asset['name'], safe='')}"
                gh('api', '--method', 'POST', '-H', 'Content-Type: ' + asset['content_type'], '--input', str(path), upload_url)
                current = api(f"repos/{TARGET}/releases/{current['id']}")
                target_assets = {a['name']: a for a in current['assets']}
            copied = target_assets[asset['name']]
            if copied['size'] != asset['size']:
                raise RuntimeError('Uploaded asset size mismatch: ' + asset['name'])
            if copied.get('digest'):
                if copied['digest'] != src_hash:
                    raise RuntimeError('Uploaded asset digest mismatch: ' + asset['name'])
            else:
                dst_dir = Path(tmp) / 'target'
                dst_dir.mkdir()
                _, dst_hash = asset_download(TARGET, tag, copied, dst_dir)
                if dst_hash != src_hash:
                    raise RuntimeError('Uploaded asset content mismatch: ' + asset['name'])
    if current['draft']:
        gh('api', '--method', 'PATCH', f"repos/{TARGET}/releases/{current['id']}", '-F', 'draft=false', '-f', 'make_latest=' + ('true' if tag == latest else 'false'))
    print('Published and verified', tag, flush=True)
print('Migration complete:', len(releases), 'releases', flush=True)

