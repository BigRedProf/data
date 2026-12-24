#!/usr/bin/env bash
# Builds the lab, then runs the named experiments one at a time (20 s cap each).
cd "$(dirname "$0")/.." || exit 1
dotnet build labs/ExpeditionLab -c Release --nologo -v q 2>&1 | grep -E ' error ' | sort -u | head -20
[ "${PIPESTATUS[0]}" -eq 0 ] || exit 1
for s in "$@"; do timeout 20 labs/ExpeditionLab/bin/Release/net8.0/BigRedProf.Data.ExpeditionLab.exe $s 2>&1 | cut -c1-200; done
