# Builds bin\ApexMouseMapper.exe with the C# compiler that ships with Windows.
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc (.NET Framework 4.x is required)." }

$bin = Join-Path $PSScriptRoot 'bin'
$icon = Join-Path $PSScriptRoot 'assets\app.ico'
$out = Join-Path $bin 'ApexMouseMapper.exe'
New-Item -ItemType Directory -Force $bin | Out-Null

& $csc /nologo /target:winexe /optimize+ "/out:$out" `
    "/win32icon:$icon" "/resource:$icon,app.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Host "Built $out"
