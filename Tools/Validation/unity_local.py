"""Small authenticated client for the project's installed Unity Pipeline API.
No credentials are printed. Pass command tokens, or --status.
"""
import json
from pathlib import Path
import sys
import urllib.request
import urllib.error

sys.stdout.reconfigure(encoding="utf-8")

root = Path(__file__).resolve().parents[2]
descriptor = json.loads((root / "Reefkeeper/Library/Pipeline/.unity-pipeline-port").read_text())
status = sys.argv[1:] == ["--status"]
data = None if status else json.dumps({"argv": sys.argv[1:]}).encode()
request = urllib.request.Request(f"http://127.0.0.1:{descriptor['port']}/api/" + ("status" if status else "exec"),
    data=data, headers={"Authorization": "Bearer " + descriptor["evalToken"], "Content-Type": "application/json"})
try:
    with urllib.request.urlopen(request, timeout=90) as response:
        result = json.loads(response.read().decode())
        print(json.dumps(result, ensure_ascii=False))
        if result.get("success") is False or (isinstance(result.get("result"), dict) and result["result"].get("success") is False):
            sys.exit(1)
except urllib.error.HTTPError as error:
    print(error.read().decode())
    sys.exit(1)
