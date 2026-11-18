#!/usr/bin/env python3
import subprocess
import sys
from pathlib import Path
from local_config import read_config

root = Path(__file__).resolve().parent.parent
config = read_config(root / 'supabase/config.toml')
ports = [config['api']['port'], config['db']['port']]
result = subprocess.run(['lsof', '-nP', '-iTCP:' + str(ports[0]), '-iTCP:' + str(ports[1]), '-sTCP:LISTEN'], capture_output=True, text=True)
lines = result.stdout.splitlines()[1:]
if any(any(':' + str(port) in line and ('*:' in line or '0.0.0.0:' in line or '[::]:' in line) for port in ports) for line in lines):
    print('Docker Desktop > Resources > Network > Localhost by default ayari gerekiyor.', file=sys.stderr)
    sys.exit(1)
if '--allow-stopped' not in sys.argv and not all(any(':' + str(port) in line for line in lines) for port in ports):
    print('Yerel Supabase baglantilari bulunamadi.', file=sys.stderr)
    sys.exit(1)
print('Yerel baglanti siniri kontrol edildi.')
