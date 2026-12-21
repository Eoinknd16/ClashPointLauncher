#!/usr/bin/env python3
"""Fake GitHub API + file host for testing the launcher update engine.
State is switched by writing /tmp/cpg-test/scenario.txt (a name)."""
import hashlib, io, json, os, sys, zipfile
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = '/tmp/cpg-test'
PORT = 8765
BASE = 'http://127.0.0.1:%d' % PORT

def make_zip(files, wrap=None):
    b = io.BytesIO()
    with zipfile.ZipFile(b, 'w', zipfile.ZIP_DEFLATED) as z:
        for n, d in files.items():
            z.writestr((wrap + '/' if wrap else '') + n, d)
    return b.getvalue()

def evil_zip():
    b = io.BytesIO()
    with zipfile.ZipFile(b, 'w') as z:
        z.writestr('ok.exe', b'MZ')
        z.writestr('../escape.txt', b'bad')
    return b.getvalue()

ASSETS = {
    'demo-1.0.0.zip': make_zip({'Demo.exe': b'MZ-v1', 'data/readme.txt': b'v1', 'save.dat': b'oldsave'}, wrap='Demo'),
    'demo-1.1.0.zip': make_zip({'Demo.exe': b'MZ-v11', 'data/readme.txt': b'v11'}),
    'evil.zip': evil_zip(),
    'tool.exe': b'MZ-tool-bytes' * 100,
    'Nested.zip': make_zip({'App.exe': b'MZ', 'lib.dll': b'x'}),
}
SHA = {k: hashlib.sha256(v).hexdigest() for k, v in ASSETS.items()}

def release(tag, asset, digest=True, notes='Notes for ' + 'x', pre=False, extra=None):
    assets = [{'name': asset, 'state': 'uploaded', 'size': len(ASSETS[asset]),
               'browser_download_url': BASE + '/dl/' + asset, 'url': BASE + '/api/asset/' + asset}]
    if digest:
        assets[0]['digest'] = 'sha256:' + SHA[asset]
    if extra:
        assets += extra
    return {'tag_name': tag, 'name': tag, 'body': notes, 'published_at': '2026-12-20T10:00:00Z', 'prerelease': pre, 'draft': False, 'assets': assets}

def scenario():
    try:
        return open(ROOT + '/scenario.txt').read().strip()
    except Exception:
        return 'v1'

def catalog():
    return {
        'schema': 1,
        'launcher': {'repo': 'cpg/launcher', 'asset': 'ClashPointGames-Launcher.exe'},
        'projects': [
            {'id': 'demo', 'name': 'Demo Game', 'kind': 'game', 'tagline': 'Test game', 'repo': 'cpg/demo', 'exe': 'Demo.exe', 'accent': '#e5384f', 'preserve': ['save.dat']},
            {'id': 'tool', 'name': 'Demo Tool', 'kind': 'tool', 'repo': 'cpg/tool', 'asset': '*.exe'},
            {'id': 'sums', 'name': 'Sums App', 'kind': 'app', 'repo': 'cpg/sums', 'asset': 'Nested.zip'},
            {'id': 'evil', 'name': 'Evil', 'kind': 'app', 'repo': 'cpg/evil', 'asset': 'evil.zip'},
            {'id': 'man', 'name': 'Manifest App', 'kind': 'app', 'manifest': BASE + '/manifest.json'},
            {'id': 'soon', 'name': 'Coming Soon', 'kind': 'game', 'comingSoon': True},
            {'id': '../bad', 'name': 'Bad id', 'repo': 'a/b'},
        ],
    }

class H(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *a):
        open(ROOT + '/requests.log', 'a').write(self.path + ' | INM=' + str(self.headers.get('If-None-Match')) + ' | AUTH=' + str(self.headers.get('Authorization')) + '\n')

    def send(self, code, body, ctype='application/json', headers=None):
        if isinstance(body, str):
            body = body.encode()
        self.send_response(code)
        self.send_header('Content-Type', ctype)
        self.send_header('Content-Length', str(len(body)))
        for k, v in (headers or {}).items():
            self.send_header(k, v)
        self.end_headers()
        self.wfile.write(body)

    def json(self, obj, etag_seed=None):
        body = json.dumps(obj)
        etag = '"' + hashlib.md5((etag_seed or body).encode()).hexdigest() + '"'
        if self.headers.get('If-None-Match') == etag:
            return self.send(304, b'', headers={'ETag': etag})
        self.send(200, body, headers={'ETag': etag})

    def do_GET(self):
        sc = scenario()
        p = self.path.split('?')[0]
        if p == '/catalog.json':
            return self.json(catalog())
        if p == '/manifest.json':
            return self.json({'version': '2.0.0', 'url': '/dl/Nested.zip', 'sha256': SHA['Nested.zip'], 'notes': 'manifest notes'})
        if p.startswith('/repos/'):
            repo = p.split('/')[2] + '/' + p.split('/')[3]
            if sc == 'ratelimit':
                return self.send(403, '{"message":"rate limit"}', headers={'X-RateLimit-Remaining': '0'})
            if sc == 'offline':
                return self.send(500, 'boom')
            if repo == 'cpg/demo':
                if sc in ('v1', 'bad-digest-v1'):
                    r = release('v1.0.0', 'demo-1.0.0.zip', notes='First release')
                elif sc == 'v2':
                    r = release('v1.1.0', 'demo-1.1.0.zip', notes='Second release')
                elif sc == 'v2-baddigest':
                    r = release('v1.1.0', 'demo-1.1.0.zip', notes='Second')
                    r['assets'][0]['digest'] = 'sha256:' + '0' * 64
                elif sc == 'nodigest':
                    r = release('v1.0.0', 'demo-1.0.0.zip', digest=False)
                else:
                    r = release('v1.0.0', 'demo-1.0.0.zip')
                if p.endswith('/releases'):
                    return self.json([dict(r, draft=True, tag_name='v9'), r])
                return self.json(r)
            if repo == 'cpg/tool':
                return self.json(release('2.5', 'tool.exe'))
            if repo == 'cpg/sums':
                sumasset = {'name': 'Nested.zip.sha256', 'state': 'uploaded', 'size': 80, 'browser_download_url': BASE + '/dl/Nested.zip.sha256', 'url': BASE + '/api/asset/x'}
                return self.json(release('v3.0.0', 'Nested.zip', digest=False, extra=[sumasset]))
            if repo == 'cpg/evil':
                return self.json(release('v1', 'evil.zip'))
            if repo == 'cpg/launcher':
                a = 'ClashPointGames-Launcher.exe'
                ASSETS[a] = b'MZ-new-launcher'
                SHA[a] = hashlib.sha256(ASSETS[a]).hexdigest()
                return self.json(release('v9.0.0', a))
            return self.send(404, '{"message":"Not Found"}')
        if p.startswith('/dl/') or p.startswith('/api/asset/'):
            name = p.split('/')[-1]
            if name == 'Nested.zip.sha256':
                return self.send(200, SHA['Nested.zip'] + '  Nested.zip\n', 'text/plain')
            if sc == 'bad-digest-v1' and name == 'demo-1.0.0.zip':
                return self.send(200, ASSETS[name][:-5] + b'XXXXX', 'application/zip')
            if sc == 'slow' and name in ASSETS and not p.startswith('/api/asset/'):
                import time
                data = ASSETS[name]
                self.send_response(200); self.send_header('Content-Type', 'application/octet-stream'); self.send_header('Content-Length', str(len(data))); self.end_headers()
                step = max(1, len(data) // 40)
                for i in range(0, len(data), step):
                    self.wfile.write(data[i:i+step]); self.wfile.flush(); time.sleep(0.35)
                return
            if name in ASSETS:
                if p.startswith('/api/asset/'):  # emulate redirect, as GitHub does for authenticated downloads
                    return self.send(302, b'', headers={'Location': '/dl/' + name})
                return self.send(200, ASSETS[name], 'application/octet-stream')
        self.send(404, 'nope', 'text/plain')

if __name__ == '__main__':
    os.makedirs(ROOT, exist_ok=True)
    ThreadingHTTPServer(('127.0.0.1', PORT), H).serve_forever()
