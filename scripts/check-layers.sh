#!/usr/bin/env bash
# ============================================================================================
# scripts/check-layers.sh — ADR 0016's build invariant (added with the first host project, #126;
# rewritten for #231, which added the third product project and removed the Windows one).
#
# The product is three projects and the dependency runs one way:
#
#     TheST.Host ──▶ TheST.Emulator ──▶ TheST.Machine
#
# and the rule behind it is one sentence: a line of code belongs to the lowest layer that can own it.
# Five things are asserted here, because five things can be broken by a commit that still builds:
#
#   1. the project graph — the Machine references nothing, the Emulator only the Machine, the Host only
#      the Emulator, no product project references a tool, and all three are in the solution;
#   2. the target frameworks — all three are net11.0 and build on Linux; no product project carries a
#      `-windows` TFM (the Windows host ADR 0016 named is gone: ADR 0020 replaced it with the server);
#   3. the Machine's purity — no file, path, stream, thread, wall clock, window, device, dialog,
#      environment or unseeded random (ADR 0016 §2's list, which is what keeps G1/G2 honest);
#   4. the Emulator's portability — no UI toolkit, no Windows API, no P/Invoke;
#   5. the Emulator's second portability rule, #231's — no web stack either: the browser shell must be
#      able to link it with no server in it (ADR 0020 §4), so Kestrel, ASP.NET Core and the WebSocket
#      classes stay in `TheST.Host`.
#
# The single documented exception in the Machine is its Debug-only per-instant clock (FINDINGS §22):
# `System.Diagnostics.Stopwatch` inside `#if DEBUG` in Engine.cs, which a Release build does not
# compile. It is named here rather than tolerated by a loose pattern, so a second one is a failure.
# (The Emulator's own `Stopwatch` in `Host/MachineHost.cs` is not that exception: it measures the host's
# frame time, which §4 asks for, and the Machine's rule never sees it.)
#
# Not a gate row (G1–G8 keep their meaning): run it before scripts/validate.sh, and it runs as a
# step of it. Exit code 0 = pass.
# ============================================================================================
set -uo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root" || exit 1

fail=0
step() { printf '\n== %s\n' "$*"; }
ok()   { printf '   ok    %s\n' "$*"; }
bad()  { printf '   FAIL  %s\n' "$*"; fail=1; }

project() { sed -n 's/.*ProjectReference Include="\([^"]*\)".*/\1/p' "$1"; }
tfm() { sed -n 's:.*<TargetFramework>\(.*\)</TargetFramework>.*:\1:p' "$1"; }

machine="src/TheST.Machine/TheST.Machine.csproj"
emulator="src/TheST.Emulator/TheST.Emulator.csproj"
host="src/TheST.Host/TheST.Host.csproj"

# ---- 1. the project graph ------------------------------------------------------------------
step "layers — the graph is Host → Emulator → Machine, and no edge points up"

if [ -f "$machine" ] && [ -f "$emulator" ] && [ -f "$host" ]; then
    refs=$(project "$machine")
    if [ -z "$refs" ]; then
        ok "TheST.Machine references nothing"
    else
        bad "TheST.Machine has a project reference, which ADR 0016 §2 forbids: $refs"
    fi

    refs=$(project "$emulator" | tr '\\' '/')
    if [ "$refs" = "../TheST.Machine/TheST.Machine.csproj" ]; then
        ok "TheST.Emulator references the Machine, and only the Machine"
    else
        bad "TheST.Emulator's references are not exactly the Machine: ${refs:-none}"
    fi

    refs=$(project "$host" | tr '\\' '/')
    if [ "$refs" = "../TheST.Emulator/TheST.Emulator.csproj" ]; then
        ok "TheST.Host references the Emulator, and only the Emulator"
    else
        bad "TheST.Host's references are not exactly the Emulator: ${refs:-none}"
    fi

    if grep -rn "using TheST\.Machine" --include='*.cs' --exclude-dir=obj --exclude-dir=bin src/TheST.Host >/dev/null 2>&1; then
        bad "the Host names a Machine type — ADR 0016 §2: the Emulator's surface is the host's vocabulary"
    else
        ok "the Host never names a TheST.Machine type"
    fi
else
    bad "a product project is missing: need $machine, $emulator and $host"
fi

# No product project may reference a tool (§1's exception runs the other way).
if grep -rn "ProjectReference.*tools/" --include='*.csproj' --exclude-dir=obj --exclude-dir=bin src >/dev/null 2>&1; then
    bad "a product project references a tool"
else
    ok "no product project references a tool"
fi

# All three projects are in the solution: a project nothing builds is not a deliverable.
for csproj in "$machine" "$emulator" "$host"; do
    if grep -q "$(basename "$csproj")" TheST.sln; then
        ok "TheST.sln builds $(basename "$csproj")"
    else
        bad "TheST.sln does not carry $(basename "$csproj")"
    fi
done

# ---- 2. the target frameworks ---------------------------------------------------------------
step "layers — the three product projects are net11.0, and none carries a -windows TFM"

for csproj in "$machine" "$emulator" "$host"; do
    if [ -f "$csproj" ]; then
        platform=$(tfm "$csproj")
        if [ "$platform" = "net11.0" ]; then
            ok "$(basename "$csproj") targets net11.0 — it builds and runs on Linux"
        else
            bad "$(basename "$csproj") targets '${platform:-none}', not net11.0"
        fi
    fi
done

windows=$(grep -rn --include='*.csproj' --exclude-dir=obj --exclude-dir=bin -e '<TargetFramework>[^<]*-windows' src || true)
if [ -z "$windows" ]; then
    ok "no product project carries a -windows TFM — ADR 0020 replaced that host with the server"
else
    bad "a product project targets Windows:"
    printf '%s\n' "$windows"
fi

# ---- 3. the Machine's purity ----------------------------------------------------------------
step "layers — the Machine has no file, path, stream, thread, clock, window, device or environment"

banned='using System\.IO|using System\.Threading|using Microsoft\.Win32|using System\.Drawing|using System\.Windows|using Avalonia|DllImport|DateTimeOffset|\bDateTime\.Now|\bDateTime\.UtcNow|\bEnvironment\.|\bnew Random\(\)|\bDirectory\.|\bFile\.'
hits=$(grep -rnE "$banned" --include='*.cs' --exclude-dir=obj --exclude-dir=bin src/TheST.Machine || true)
if [ -z "$hits" ]; then
    ok "0 references to a host fact in src/TheST.Machine"
else
    bad "the Machine reached for a host fact (ADR 0016 §2):"
    printf '%s\n' "$hits"
fi

# The one documented exception, named by file: the Debug-only per-instant clock (FINDINGS §22).
stopwatch=$(grep -rn "Stopwatch" --include='*.cs' --exclude-dir=obj --exclude-dir=bin src/TheST.Machine | grep -v '^src/TheST.Machine/Engine\.cs:' || true)
if [ -z "$stopwatch" ]; then
    ok "the only Stopwatch in the Machine is Engine.cs's Debug instrument"
else
    bad "a Stopwatch outside Engine.cs — the per-instant clock is the single documented exception:"
    printf '%s\n' "$stopwatch"
fi

# ---- 4. the Emulator's portability ------------------------------------------------------------
step "layers — the Emulator is platform-agnostic: no UI toolkit, no Windows API, no P/Invoke"

if [ -f "$emulator" ]; then
    banned='using Microsoft\.Win32|using System\.Drawing|using System\.Windows|using Avalonia|using WinUI|DllImport|LibraryImport'
    hits=$(grep -rnE "$banned" --include='*.cs' --exclude-dir=obj --exclude-dir=bin src/TheST.Emulator || true)
    if [ -z "$hits" ]; then
        ok "0 references to a Windows API or a UI toolkit in src/TheST.Emulator"
    else
        bad "the Emulator reached for a Windows API or a UI toolkit (ADR 0016 §2):"
        printf '%s\n' "$hits"
    fi
else
    bad "src/TheST.Emulator is missing — the view model has no home"
fi

# ---- 5. the Emulator has no web stack (#231) ---------------------------------------------------
step "layers — the Emulator has no web stack: the socket, the port and the page's files are the Host's"

if [ -f "$emulator" ]; then
    banned='Microsoft\.AspNetCore|Microsoft\.NET\.Sdk\.Web|System\.Net\.WebSockets|HttpListener|Kestrel'
    hits=$(grep -rnE "$banned" --include='*.cs' --include='*.csproj' --exclude-dir=obj --exclude-dir=bin src/TheST.Emulator || true)
    if [ -z "$hits" ]; then
        ok "0 references to a server, a WebSocket or the Web SDK in src/TheST.Emulator (ADR 0020 §4)"
    else
        bad "the Emulator reached for the web stack — the WASM shell must link it with no server in it:"
        printf '%s\n' "$hits"
    fi
else
    bad "src/TheST.Emulator is missing — the seam has no home"
fi

printf '\n'
if [ "$fail" -eq 0 ]; then
    echo "layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host"
    exit 0
fi

echo "layers FAIL — see the rows above"
exit 1
