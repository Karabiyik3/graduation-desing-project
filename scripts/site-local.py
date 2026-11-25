"""Start the ERP website as a VS Code task with the selected Supabase configuration."""
import argparse
import json
import os
from pathlib import Path
import shutil
import signal
import socket
import subprocess
import sys
import time
from urllib.error import URLError
from urllib.request import urlopen

import shared_test

ROOT = Path(__file__).resolve().parents[1]
API = ROOT / 'backend/src/YusufErp.Api'
FRONT = ROOT / 'frontend'


def ready(api_url, timeout=2):
    try:
        with urlopen(api_url + '/health/ready', timeout=timeout) as response:
            return response.status == 200
    except (URLError, TimeoutError, socket.timeout):
        return False


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--shared', action='store_true')
    shared = parser.parse_args().shared
    api_port, site_port = (5081, 3002) if shared else (5080, 3000)
    api_url = f'http://127.0.0.1:{api_port}'
    backend_env = {**os.environ, 'ASPNETCORE_ENVIRONMENT': 'Development'}
    if shared:
        backend_env = shared_test.environment()
        if ready(api_url):
            sys.exit('Ortak test API’si zaten çalışıyor. Site: http://127.0.0.1:3002')
        issuer, publishable_key = shared_test.ISSUER, shared_test.PUBLISHABLE_KEY
    else:
        config = API / 'appsettings.Local.json'
        if not config.exists():
            sys.exit('Önce VS Code içinde “Yerel: ilk kurulum” görevini çalıştırın.')
        auth = json.loads(config.read_text())['Auth']
        issuer, publishable_key = auth['Issuer'], auth['PublishableKey']
    node = shutil.which('node')
    if not node:
        # GUI applications on macOS may lack the PATH configured by NVM.
        nvm = Path(os.environ.get('NVM_DIR', Path.home() / '.nvm'))
        candidates = list((nvm / 'versions/node').glob('v*/bin/node'))
        if candidates:
            node = str(max(candidates, key=lambda p: tuple(map(int, p.parents[1].name[1:].split('.')))))
    if not node:
        sys.exit('Node.js bulunamadı. VS Code terminalinde Node.js kurulumunu kontrol edin.')
    env = {**os.environ, 'PATH': str(Path(node).parent) + os.pathsep + os.environ['PATH']}
    if not (FRONT / 'node_modules/vite/bin/vite.js').is_file():
        npm = shutil.which('npm', path=env['PATH'])
        if not npm:
            sys.exit('npm bulunamadı. Node.js kurulumunu kontrol edin.')
        subprocess.run([npm, 'ci'], cwd=FRONT, env=env, check=True)
    processes = []
    def stop(*_):
        raise KeyboardInterrupt
    signal.signal(signal.SIGTERM, stop)
    try:
        if shared or not ready(api_url):
            dotnet = shared_test.dotnet()
            subprocess.run([dotnet, 'build', '--nologo'], cwd=API, check=True)
            backend = subprocess.Popen([dotnet, 'bin/Debug/net10.0/YusufErp.Api.dll', '--urls', api_url],
                                       cwd=API, env=backend_env)
            processes.append(backend)
            deadline = time.monotonic() + (75 if shared else 30)
            api_ready = False
            while backend.poll() is None and time.monotonic() < deadline:
                api_ready = ready(api_url, timeout=8 if shared else 2)
                if api_ready and backend.poll() is None:
                    break
                time.sleep(0.5)
            if not api_ready or backend.poll() is not None:
                setup_task = 'Ortak test: ilk kurulum' if shared else 'Yerel: ilk kurulum'
                sys.exit(f'ERP API hazır değil. VS Code’da “{setup_task}” ve API çıktısını kontrol edin.')
        frontend = subprocess.Popen([node, 'node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', str(site_port), '--strictPort'],
                                    cwd=FRONT, env={**env, 'VITE_DATA_MODE': 'live', 'VITE_API_BASE_URL': '/api',
                                                   'VITE_SUPABASE_URL': issuer.removesuffix('/auth/v1'),
                                                   'YUSUF_ERP_API_PORT': str(api_port),
                                                   'VITE_SUPABASE_ANON_KEY': publishable_key})
        processes.append(frontend)
        while all(p.poll() is None for p in processes):
            time.sleep(0.5)
        return next(p.returncode for p in processes if p.returncode is not None)
    except KeyboardInterrupt:
        return 0
    finally:
        for child in reversed(processes):
            if child.poll() is None:
                child.terminate()
                child.wait()


if __name__ == '__main__':
    sys.exit(main())
