#!/usr/bin/env python3
"""Run only as a VS Code task. Keep provider credentials out of terminal output."""
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
from local_config import read_config
from urllib.parse import urlparse, unquote
from urllib.request import urlopen

root = Path(__file__).resolve().parent.parent
os.chdir(root)
os.umask(0o077)
os.environ['PATH'] = os.path.expanduser('~/.docker/bin') + ':/Applications/Docker.app/Contents/Resources/bin:' + os.environ.get('PATH', '')

def write_private(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2) + '\n')
    path.chmod(0o600)

stage = 'status'
(root / '.local').mkdir(exist_ok=True)
try:
    result = subprocess.run([str(root / '.tools/supabase'), 'status', '-o', 'json'], capture_output=True, text=True, check=True)
    status = json.loads(result.stdout)
    stage = 'database_url'
    db = urlparse(status['DB_URL'])
    config = read_config(root / 'supabase/config.toml')
    if db.hostname not in ('127.0.0.1', 'localhost', '::1') or db.port != config['db']['port']:
        raise ValueError('Unexpected local database target')
    stage = 'auth_gateway'
    issuer = status.get('API_URL', f"http://127.0.0.1:{config['api']['port']}").rstrip('/') + '/auth/v1'
    if urlparse(issuer).hostname not in ('127.0.0.1', 'localhost', '::1'):
        raise ValueError('Unexpected local Auth target')
    def quoted(value):
        return '"' + str(value).replace('"', '""') + '"'
    def connection(username, password):
        return ';'.join(f'{key}={quoted(value)}' for key, value in {
            'Host': db.hostname, 'Port': db.port, 'Database': unquote(db.path.lstrip('/')), 'Username': username,
            'Password': password, 'Timeout': 5, 'Command Timeout': 15, 'Include Error Detail': False}.items())
    app_path = root / 'backend/src/YusufErp.Api/appsettings.Local.json'
    current = json.loads(app_path.read_text()) if app_path.exists() else {}
    runtime = current.get('Erp', {}).get('RuntimeConnection') or connection('erp_runtime', secrets.token_urlsafe(32))
    stage = 'signing_keys'
    secret = status.get('JWT_SECRET', '')
    try:
        with urlopen(issuer + '/.well-known/jwks.json', timeout=10) as response:
            if json.load(response).get('keys'):
                secret = ''
    except Exception:
        if len(secret.encode()) < 32:
            raise ValueError('Signing configuration unavailable')
    stage = 'auth_api_keys'
    anon = status.get('ANON_KEY') or status.get('PUBLISHABLE_KEY')
    admin = status.get('SERVICE_ROLE_KEY') or status.get('SECRET_KEY')
    if not anon or not admin:
        raise ValueError('Auth keys unavailable')
    current['Erp'] = {'Enabled': True, 'RuntimeConnection': runtime}
    current['Auth'] = {'Issuer': issuer, 'Audience': 'authenticated', 'JwksUrl': issuer + '/.well-known/jwks.json',
                       'SigningSecret': secret, 'PublishableKey': anon, 'AdminKey': admin}
    write_private(app_path, current)
    write_private(root / '.local/database-admin.json', {'MigrationConnection': connection(unquote(db.username or ''), unquote(db.password or ''))})
    (root / '.local/configure-state.txt').write_text('ready\n')
    print('Yerel ayarlar hazirlandi. Anahtarlar Git disinda tutuldu. Siradaki gorev: Veritabani: migration uygula')
except Exception as error:
    category = type(error).__name__
    if isinstance(error, subprocess.CalledProcessError):
        diagnostic = (error.stderr or '').lower()
        for marker in ('executable file not found', 'cannot connect', 'failed to inspect', 'not running', 'unknown flag', 'not found'):
            if marker in diagnostic:
                category += ' (' + marker + ')'
                break
    (root / '.local/configure-state.txt').write_text(stage + ': ' + category + '\n')
    print('Yerel ayarlar hazirlanamadi. Docker/Supabase durumunu kontrol et; gizli servis ciktisi ekrana yazdirilmadi.', file=sys.stderr)
    sys.exit(1)
