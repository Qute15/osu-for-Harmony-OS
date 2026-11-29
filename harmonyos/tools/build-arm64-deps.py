#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""串行编译 arm64-v8a 所需的四个原生依赖库，避免并行导致的内存峰值。"""
import pathlib
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
SCRIPTS = [
    "build-bass-shim.py",
    "build-sqlite.py",
    "build-veldrid-spirv.py",
    "build-realm-wrappers.py",
]

for name in SCRIPTS:
    path = HERE / name
    print(f"[deps] === {name} --arch arm64-v8a ===", flush=True)
    p = subprocess.run([sys.executable, str(path), "--arch", "arm64-v8a"],
                       cwd=str(HERE), capture_output=True, text=True,
                       encoding="utf-8", errors="replace")
    tail = (p.stdout or "")[-2500:]
    print(tail, flush=True)
    if p.stderr and p.stderr.strip():
        print("[deps] STDERR:\n" + p.stderr[-1500:], flush=True)
    if p.returncode != 0:
        print(f"[deps] FAIL {name} rc={p.returncode}", flush=True)
        sys.exit(p.returncode)
    print(f"[deps] OK {name}", flush=True)

print("[deps] ALL OK", flush=True)
