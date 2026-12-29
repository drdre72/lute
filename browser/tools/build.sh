#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
dotnet run --project Tests/Lute.Browser.Tests.csproj --configuration Release
dotnet publish Wasm/Lute.Browser.Wasm.csproj --configuration Release --output "$root/out/runtime"
# Handle the .NET 10 WebAssembly publish folder and explicit AppBundle layouts.
entry="$(find "$root/out/runtime" -type f -path '*/_framework/dotnet.js' -print -quit)"
if [[ -z "$entry" ]]; then
  entry="$(find "$root/Wasm/bin/Release" -type f -path '*/_framework/dotnet.js' -print -quit)"
fi
test -n "$entry"
bundle="$(dirname "$(dirname "$entry")")"
rm -rf "$root/out/site"
mkdir -p "$root/out/site"
cp -a "$bundle/." "$root/out/site/"
cp -a "$root/web/." "$root/out/site/"
test -f "$root/out/site/_framework/dotnet.js"
test -f "$root/out/site/index.html"
printf 'Browser build: %s\n' "$root/out/site"
