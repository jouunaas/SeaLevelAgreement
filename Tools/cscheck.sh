#!/usr/bin/env bash
# Compile check without Unity (2026-12-03): Unity's own Roslyn over Assembly-CSharp's last response file
# (Library/Bee/.../Assembly-CSharp.rsp, written by the Editor's or a batch build's last compile) with every .cs now under
# Assets/ that belongs to that assembly (the files the rsp lists, plus new ones under Assets/SLA/Scripts/Runtime). Output
# goes to a temp folder; nothing in Library/ or Assets/ changes, so it is safe while the Editor is open.
#   bash Tools/cscheck.sh          -> "cscheck: OK" or the compiler errors
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Data"
DOTNET="$U/NetCoreRuntime/dotnet.exe"
CSC="$(ls "$U"/DotNetSdk/sdk/*/Roslyn/bincore/csc.dll 2>/dev/null | head -1)"
RSP="$(ls -t Library/Bee/artifacts/*/Assembly-CSharp.rsp 2>/dev/null | head -1)"
[ -n "$RSP" ] && [ -n "$CSC" ] || { echo "cscheck: no response file or compiler (build once with Unity first)"; exit 2; }
OUT="$(mktemp -d)"
# the rsp minus its sources and outputs, then the sources as they are now
grep -v '^"Assets/' "$RSP" | grep -v '^-out:\|^-refout:\|^-analyzer:\|^-generatedfilesout:\|^-errorlog:' > "$OUT/a.rsp"
echo "-out:\"$(cygpath -w "$OUT")\\a.dll\"" >> "$OUT/a.rsp"
{ grep '^"Assets/' "$RSP" | tr -d '"' | while read -r f; do [ -f "$f" ] && echo "$f"; done
  find Assets/SLA/Scripts/Runtime -name '*.cs'; } | sort -u | sed 's/.*/"&"/' >> "$OUT/a.rsp"
"$DOTNET" "$CSC" -nologo -noconfig "@$(cygpath -w "$OUT")\\a.rsp" 2>&1 | grep -E "error|warning CS0(16[2-9]|414|649)" | grep -v "^$" | head -40 > "$OUT/log.txt"
if grep -q "error" "$OUT/log.txt"; then cat "$OUT/log.txt"; rm -rf "$OUT"; exit 1; fi
cat "$OUT/log.txt"; rm -rf "$OUT"; echo "cscheck: OK"
