# PomoBlock derleme betiği - SDK gerekmez, Windows'la gelen .NET Framework 4 derleyicisini kullanır.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw '.NET Framework 4 derleyicisi (csc.exe) bulunamadı.' }

$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu `
    "/out:$out\PomoBlock.exe" `
    "/win32manifest:$root\src\app.manifest" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$root\src\Program.cs"
if ($LASTEXITCODE -ne 0) { throw "Derleme başarısız ($LASTEXITCODE)" }
Write-Host "Hazır: $out\PomoBlock.exe"
