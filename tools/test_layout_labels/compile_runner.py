# -*- coding: utf-8 -*-
"""Compile the isolated Layout Labels comparison runner with .NET 2.0 csc."""
from __future__ import print_function

import glob
import os
import subprocess
import sys


HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
CSC = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"


def _sources():
    paths = []
    for path in sorted(glob.glob(os.path.join(
            PURECS_ROOT, "src", "Contracts", "*.cs"))):
        paths.append(path)
    paths.append(os.path.join(
        PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"))
    patterns = (
        os.path.join(PURECS_ROOT, "src", "Core", "Align", "*.cs"),
        os.path.join(
            PURECS_ROOT, "src", "Core", "Layout", "LayoutModels.cs"),
        os.path.join(
            PURECS_ROOT, "src", "Core", "Layout", "ProfileAndFrontier*.cs"),
        os.path.join(
            PURECS_ROOT, "src", "Core", "Layout", "PlacementAndDilation*.cs"),
        os.path.join(
            PURECS_ROOT, "src", "Core", "Layout", "Labels*.cs"),
    )
    for pattern in patterns:
        for path in sorted(glob.glob(pattern)):
            if path not in paths:
                paths.append(path)
    paths.append(os.path.join(HERE, "LabelsCompareRunner.cs"))
    return paths


def main():
    runner_path = os.path.join(HERE, "LabelsCompareRunner.exe")
    command = [
        CSC,
        "/nologo",
        "/target:exe",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/codepage:65001",
        "/r:System.dll",
        "/r:System.Drawing.dll",
        "/out:" + runner_path,
    ] + _sources()
    try:
        process = subprocess.Popen(
            command,
            cwd=PURECS_ROOT,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
        )
        output, _ = process.communicate()
        if not isinstance(output, str):
            output = output.decode("utf-8", "replace")
        print("[sources] %d files" % (len(command) - 10))
        print("[compile] exit=%d" % process.returncode)
        if output.strip():
            print(output.rstrip())
        else:
            print("[compile] 0 warnings, 0 errors")
        return 0 if process.returncode == 0 else 1
    finally:
        if os.path.isfile(runner_path):
            os.remove(runner_path)


if __name__ == "__main__":
    sys.exit(main())
