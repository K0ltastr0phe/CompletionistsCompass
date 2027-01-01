#!/usr/bin/env python3
"""Fail if CompletionistsCompass.dll references anything beyond the game and the loader."""

import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DLL = ROOT / "CompletionistsCompass" / "bin" / "Release" / "CompletionistsCompass.dll"

ALLOWED_PREFIXES = (
    "UnityEngine",
    "Assembly-CSharp",
    "PlayMaker",
    "MMHOOK_",
    "MonoMod",
    "Mono.Cecil",
    "Newtonsoft.Json",
    "mscorlib",
    "System",
    "netstandard",
)


def refs(path):
    code = r"""
using System;
using System.Reflection;
var asm = Assembly.LoadFrom(args[0]);
foreach (var name in asm.GetReferencedAssemblies()) Console.WriteLine(name.Name);
"""
    probe = Path("/tmp/asmrefs")
    probe.mkdir(exist_ok=True)
    (probe / "probe.csproj").write_text(
        """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
"""
    )
    (probe / "Program.cs").write_text(code)
    proc = subprocess.run(
        ["dotnet", "run", "--project", str(probe / "probe.csproj"), "-c", "Release", "--verbosity", "quiet", "--", str(path)],
        text=True,
        capture_output=True,
    )
    if proc.returncode != 0:
        raise SystemExit(proc.stdout + proc.stderr)
    return [line.strip() for line in proc.stdout.splitlines() if line.strip() and not line.startswith("/")]


def allowed(name):
    return any(name == prefix or name.startswith(prefix) for prefix in ALLOWED_PREFIXES)


def main():
    dll = Path(sys.argv[1]) if len(sys.argv) > 1 else DLL
    if not dll.exists():
        raise SystemExit("missing " + str(dll))
    names = refs(dll)
    print("AssemblyRef:")
    bad = []
    for name in names:
        print(" ", name)
        if not allowed(name):
            bad.append(name)
    if bad:
        raise SystemExit("unexpected references: " + ", ".join(bad))
    print("assembly refs ok")


if __name__ == "__main__":
    main()
