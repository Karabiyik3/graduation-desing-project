"""Start the local ERP website as a VS Code task, using the existing database."""
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import time
from urllib.error import URLError
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parents[1]
API = ROOT / 'backend/src/YusufErp.Api'
FRONT = ROOT / 'frontend'
READY = 'http://127.0.0.1:5080/health/ready'


def ready():
    try:
        with urlopen(READY, timeout=2) as response:
            return response.status == 200
    except (URLError, TimeoutError):
        return False


def main():
    config = API / 'appsettings.Local.json'
    if not config.exists():
        sys.exit('Önce VS Code içinde “Yerel: ilk kurulum” görevini çalıştırın.')
    auth = json.loads(config.read_text())['Auth']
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
        subprocess.run(['npm', 'ci'], cwd=FRONT, env=env, check=True)
    processes = []
    def stop(*_):
        raise KeyboardInterrupt
    signal.signal(signal.SIGTERM, stop)
    try:
        if not ready():
            dotnet = shutil.which('dotnet') or '/usr/local/share/dotnet/dotnet'
            subprocess.run([dotnet, 'build', '--nologo'], cwd=API, check=True)
            backend = subprocess.Popen([dotnet, 'bin/Debug/net10.0/YusufErp.Api.dll', '--urls', 'http://127.0.0.1:5080'],
                                       cwd=API, env={**os.environ, 'ASPNETCORE_ENVIRONMENT': 'Development'})
            processes.append(backend)
            for _ in range(50):
                if ready():
                    break
                if backend.poll() is not None:
                    break
                time.sleep(0.5)
            if not ready():
                sys.exit('ERP API hazır değil. VS Code’da “Yerel: ilk kurulum” ve API çıktısını kontrol edin.')
        frontend = subprocess.Popen([node, 'node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', '3000', '--strictPort'],
                                    cwd=FRONT, env={**env, 'VITE_DATA_MODE': 'live', 'VITE_API_BASE_URL': '/api',
                                                   'VITE_SUPABASE_URL': auth['Issuer'].removesuffix('/auth/v1'),
                                                   'VITE_SUPABASE_ANON_KEY': auth['PublishableKey']})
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
