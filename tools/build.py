"""Run local checks and create a self-contained Linux x64 .NET 11 Lambda archive."""
from pathlib import Path
import os
import shutil
import subprocess
import zipfile
ROOT=Path(__file__).resolve().parents[1]
os.chdir(ROOT)
# Remove only the generated publish directory so old dependency files cannot enter a new archive.
shutil.rmtree(ROOT/'artifacts/lambda', ignore_errors=True)
dotnet=shutil.which('dotnet')
if not dotnet: raise SystemExit('Install .NET SDK 11.0.100 and put dotnet on PATH.')
for args in [
 ['restore','src/Healthcare.Lambda/Healthcare.Lambda.csproj','--locked-mode'],
 ['run','--project','tests/Healthcare.Checks/Healthcare.Checks.csproj'],
 ['publish','--no-restore','src/Healthcare.Lambda/Healthcare.Lambda.csproj','-c','Release','-r','linux-x64','--self-contained','true','-p:PublishSingleFile=false','-o','artifacts/lambda']]:
 subprocess.run([dotnet]+args,check=True)
out=ROOT/'artifacts/lambda'
(out/'bootstrap').write_text('#!/bin/sh\ncd /var/task\nexec ./Healthcare.Lambda\n')
with zipfile.ZipFile(ROOT/'artifacts/lambda.zip','w',zipfile.ZIP_DEFLATED) as archive:
 for p in sorted(out.rglob('*')):
  if p.is_file():
   info=zipfile.ZipInfo(p.relative_to(out).as_posix());info.create_system=3
   mode=0o755 if p.name in ['bootstrap','Healthcare.Lambda'] else 0o644
   info.external_attr=(0o100000|mode)<<16
   archive.writestr(info,p.read_bytes(),compress_type=zipfile.ZIP_DEFLATED)
print('Built artifacts/lambda.zip. Runtime: provided.al2023; architecture: x86_64. Live execution remains separate.')
