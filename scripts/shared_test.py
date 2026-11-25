"""Configure the team's hosted Supabase from a VS Code terminal."""
from getpass import GetPassWarning, getpass
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import shutil
from urllib.request import urlopen
import warnings

ROOT = Path(__file__).resolve().parent.parent
LOCAL = ROOT / '.local'
API = ROOT / 'backend/src/YusufErp.Api'
PROJECT = 'ntvpstjcdibnvocmetns'
HOST = 'aws-1-ap-southeast-1.pooler.supabase.com'
ISSUER = f'https://{PROJECT}.supabase.co/auth/v1'
PUBLISHABLE_KEY = 'sb_publishable_Syt1yih1nnX_P0FBNaxGpw_PJWgyAR9'
CA = LOCAL / 'supabase-prod-ca-2021.crt'
RUNTIME = LOCAL / 'shared-runtime.secret'
BOOTSTRAP = LOCAL / 'shared-bootstrap.json'


def private_write(path, data):
    os.umask(0o077)
    path.parent.mkdir(exist_ok=True)
    path.write_text(data, encoding='utf-8')
    path.chmod(0o600)


def capture():
    with warnings.catch_warnings():
        warnings.simplefilter('error', GetPassWarning)
        print('Bu alanlar yalnızca Supabase ilk kurulumu için kullanılır. Yazdıkların görünmez.')
        password = getpass('Supabase PostgreSQL parolası: ')
        key = getpass('Supabase Secret API key (sb_secret_ ile başlayan): ').strip()
    if not password or not key.startswith('sb_secret_'):
        sys.exit('Veritabanı parolasını ve sb_secret_ ile başlayan Secret key’i girin.')
    private_write(BOOTSTRAP, json.dumps({'password': password, 'key': key}))
    print('İlk kurulum bilgileri alındı.')


def connection(role, password):
    fields = {'Host': HOST, 'Port': 5432, 'Database': 'postgres',
              'Username': f'{role}.{PROJECT}', 'Password': password, 'SSL Mode': 'VerifyFull',
              'Root Certificate': str(CA), 'Timeout': 15, 'Command Timeout': 45,
              'Maximum Pool Size': 5, 'Include Error Detail': 'False'}
    return ';'.join(f'{key}="' + str(value).replace('"', '""') + '"' for key, value in fields.items())


def environment():
    if not RUNTIME.is_file():
        sys.exit('Ortak test erişimi eksik. Ekip sorumlusundan shared-runtime.secret dosyasını alıp .local klasörüne koyun.')
    if not CA.is_file():
        with urlopen('https://supabase-downloads.s3-ap-southeast-1.amazonaws.com/prod/ssl/prod-ca-2021.crt', timeout=15) as response:
            LOCAL.mkdir(exist_ok=True)
            pem = response.read()
            if not pem.startswith(b'-----BEGIN CERTIFICATE-----'):
                sys.exit('Supabase kök sertifikası indirilemedi.')
            private_write(CA, pem.decode('ascii'))
    return {**os.environ, 'ASPNETCORE_ENVIRONMENT': 'Development',
            'Erp__Enabled': 'true', 'Erp__RuntimeConnection': connection('erp_runtime', RUNTIME.read_text().strip()),
            'Auth__Issuer': ISSUER, 'Auth__Audience': 'authenticated',
            'Auth__JwksUrl': ISSUER + '/.well-known/jwks.json', 'Auth__SigningSecret': '',
            'Auth__PublishableKey': PUBLISHABLE_KEY, 'Auth__AdminKey': ''}


def dotnet():
    return shutil.which('dotnet') or '/usr/local/share/dotnet/dotnet'


def setup():
    if not BOOTSTRAP.exists():
        capture()
    auth = json.loads(BOOTSTRAP.read_text())
    if not RUNTIME.exists():
        private_write(RUNTIME, secrets.token_urlsafe(32) + '\n')
    try:
        setup_env = environment()
        setup_env['Erp__MigrationConnection'] = connection('postgres', auth['password'])
        setup_env['Auth__AdminKey'] = auth['key']
        subprocess.run([dotnet(), 'run', '--no-launch-profile', '--', '--setup-shared'],
                       cwd=API, env=setup_env, check=True)
    finally:
        BOOTSTRAP.unlink(missing_ok=True)


if __name__ == '__main__':
    try:
        if sys.argv[1:] == ['setup']:
            setup()
        elif sys.argv[1:] == ['verify']:
            subprocess.run([dotnet(), 'bin/Debug/net10.0/YusufErp.Api.dll', '--smoke-shared'],
                           cwd=API, env=environment(), check=True)
        else:
            sys.exit('Kullanım: shared_test.py setup | verify')
    except (OSError, subprocess.CalledProcessError, GetPassWarning):
        sys.exit('Ortak Supabase görevi tamamlanamadı. Yukarıdaki aşamayı kontrol edip yeniden deneyin.')
