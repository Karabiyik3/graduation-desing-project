#!/usr/bin/env python3
"""One-time Google authorisation for Calendar (Meet) and Sheets.

1. Google Cloud Console: create a project, enable "Google Calendar API" and "Google Sheets API".
2. OAuth consent screen: External, add your Google account as a test user.
3. Credentials: create an OAuth client of type "Desktop app"; copy its client ID and secret.
4. Run: python3 scripts/google-oauth.py   (it asks for the ID and secret, opens the browser)

The refresh token is written to backend/src/Erp.Api/appsettings.Local.json (ignored by Git) and never printed.
"""
import getpass, http.server, json, secrets, threading, urllib.parse, urllib.request, webbrowser
from pathlib import Path

SCOPES = "https://www.googleapis.com/auth/calendar.events https://www.googleapis.com/auth/drive.file"
PORT = 8765
REDIRECT = f"http://127.0.0.1:{PORT}/"
SETTINGS = Path(__file__).resolve().parent.parent / "backend/src/Erp.Api/appsettings.Local.json"

client_id = input("OAuth client ID: ").strip()
client_secret = getpass.getpass("OAuth client secret (hidden): ").strip()
state = secrets.token_urlsafe(16)
result = {}

class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        query = urllib.parse.parse_qs(urllib.parse.urlparse(self.path).query)
        ok = query.get("state", [""])[0] == state and "code" in query
        result["code"] = query["code"][0] if ok else None
        self.send_response(200); self.send_header("Content-Type", "text/plain; charset=utf-8"); self.end_headers()
        self.wfile.write(("Authorised. You can close this tab." if ok else "Authorisation failed.").encode())
    def log_message(self, *args): pass

server = http.server.HTTPServer(("127.0.0.1", PORT), Handler)
thread = threading.Thread(target=server.handle_request); thread.start()
webbrowser.open("https://accounts.google.com/o/oauth2/v2/auth?" + urllib.parse.urlencode({
    "client_id": client_id, "redirect_uri": REDIRECT, "response_type": "code", "scope": SCOPES,
    "access_type": "offline", "prompt": "consent", "state": state}))
print("Waiting for the browser authorisation…")
thread.join()
if not result.get("code"): raise SystemExit("Authorisation was not completed.")

body = urllib.parse.urlencode({"code": result["code"], "client_id": client_id, "client_secret": client_secret,
                               "redirect_uri": REDIRECT, "grant_type": "authorization_code"}).encode()
with urllib.request.urlopen("https://oauth2.googleapis.com/token", body, timeout=15) as response:
    token = json.load(response)
if "refresh_token" not in token: raise SystemExit("Google returned no refresh token; remove the app's access in your Google account and retry.")

settings = json.loads(SETTINGS.read_text())
settings.setdefault("Integrations", {})["Google"] = {"ClientId": client_id, "ClientSecret": client_secret, "RefreshToken": token["refresh_token"], "CalendarId": "primary"}
SETTINGS.write_text(json.dumps(settings, indent=2))
SETTINGS.chmod(0o600)
print(f"Google integration saved to {SETTINGS.name}. Restart the API to use it.")
