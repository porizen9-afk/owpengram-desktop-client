"""Run x64 MSBuild with a bounded wait for stalled C++ tasks."""

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time


def build(command, env, idle_limit=900, interval=10):
    with tempfile.TemporaryFile() as output:
        child = subprocess.Popen(command, stdout=output, stderr=subprocess.STDOUT, env=env)
        size = 0
        progress = time.monotonic()
        stalled = False
        while child.poll() is None:
            try:
                child.wait(timeout=interval)
                break
            except subprocess.TimeoutExpired:
                current = os.fstat(output.fileno()).st_size
                if current != size:
                    size, progress = current, time.monotonic()
                    print(f"MSBuild output: {current} bytes", flush=True)
                elif time.monotonic() - progress > idle_limit and child.poll() is None:
                    print("Compiler output stalled. Stopping this build tree.", flush=True)
                    if os.name == 'nt':
                        subprocess.run(['taskkill', '/pid', str(child.pid), '/t', '/f'], check=True)
                    else:
                        child.kill()
                    child.wait(timeout=60)
                    stalled = True
                    break
        output.seek(0)
        for line in output:
            sys.stdout.buffer.write(line)
        sys.stdout.buffer.flush()
        return None if stalled else child.returncode


def main():
    executable = Path(os.environ["VSINSTALLDIR"]) / "MSBuild/Current/Bin/amd64/MSBuild.exe"
    project = Path("../out/Telegram/Telegram.vcxproj").resolve(strict=True)
    for count in (2, 1):
        command = [
            str(executable), str(project), "/nologo", f"/m:{count}", "/nr:false",
            "/p:Configuration=Release", "/p:Platform=x64", "/p:PreferredToolArchitecture=x64",
            f"/p:CL_MPCount={count}", f"/p:MultiProcMaxCount={count}",
            "/p:EnforceProcessCountAcrossBuilds=true", "/verbosity:minimal",
        ]
        result = build(command, dict(os.environ, _CL_=f"/MP{count}"))
        if result is not None:
            return result
    raise SystemExit("Both MSBuild attempts stopped producing output")


if __name__ == "__main__":
    sys.exit(main())
