#!/usr/bin/env python3
"""Recover user project's Godot-era Alice asset WITHOUT re-sourcing it from elsewhere.
This is local-only. The recovered bytes are deliberately not deployed or committed.
"""
import hashlib, json, struct, subprocess, sys
from pathlib import Path

COMMIT = "bfbaa294df6b52a407f7c9ff78e352c02e020bfd"
ASSET = "models/agent_body.glb"
ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "browser" / "assets-local" / "alice.glb"

def git(*args):
    return subprocess.check_output(["git", "-C", str(ROOT), *args])

try:
    data = git("show", f"{COMMIT}:{ASSET}")
except subprocess.CalledProcessError:
    print(f"Asset is missing from this checkout. Fetch its historical commit first: git fetch --no-tags --depth=1 origin {COMMIT}", file=sys.stderr)
    raise SystemExit(2)
if len(data) < 20:
    raise SystemExit("Asset is empty/truncated or an unresolved pointer.")
magic, version, declared = struct.unpack_from("<4sII", data, 0)
chunk_length, chunk_type = struct.unpack_from("<I4s", data, 12)
if magic != b"glTF" or version != 2 or declared != len(data) or chunk_type != b"JSON" or 20+chunk_length>len(data):
    raise SystemExit("Not a valid GLB 2.0 container; no asset written.")
model = json.loads(data[20:20+chunk_length].decode("utf-8"))
if not model.get("meshes"):
    raise SystemExit("GLB contains no meshes.")
OUTPUT.parent.mkdir(parents=True, exist_ok=True)
OUTPUT.write_bytes(data)
report = {
    "source_commit": COMMIT, "repository_path": ASSET, "sha256": hashlib.sha256(data).hexdigest(), "size_bytes": len(data),
    "meshes": len(model.get("meshes", [])), "skins": len(model.get("skins", [])), "animations": [a.get("name", "(unnamed)") for a in model.get("animations", [])],
    "materials": len(model.get("materials", [])), "images": len(model.get("images", [])),
    "external_uris": [x["uri"] for x in model.get("buffers", [])+model.get("images", []) if "uri" in x and not x["uri"].startswith("data:")],
    "status": "recovered locally; asset provenance and animation/scale/rig visual parity still need owner review",
}
(OUTPUT.parent/"alice-report.json").write_text(json.dumps(report,indent=2)+"\n")
print(json.dumps(report,indent=2))
