"""Read the three local endpoint settings without requiring Python 3.11/tomllib."""
import re
from pathlib import Path

def read_config(path):
    text = Path(path).read_text()
    parts = re.split(r'(?m)^\[([^\]]+)\]\s*$', text)
    sections = dict(zip(parts[1::2], parts[2::2]))
    def port(section):
        match = re.search(r'(?m)^port\s*=\s*(\d+)\s*(?:#.*)?$', sections[section])
        value = int(match.group(1))
        if not 1 <= value <= 65535:
            raise ValueError('Invalid local port')
        return value
    project = re.search(r'(?m)^project_id\s*=\s*"([a-zA-Z0-9_-]{1,63})"\s*$', text).group(1)
    return {'project_id': project, 'api': {'port': port('api')}, 'db': {'port': port('db')}}

if __name__ == '__main__':
    import sys
    config = read_config(Path(__file__).resolve().parent.parent / 'supabase/config.toml')
    if sys.argv[1] == 'project':
        print(config['project_id'])
