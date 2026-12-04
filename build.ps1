$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Force "$PSScriptRoot\bin" | Out-Null
& $csc /nologo /target:winexe /optimize /out:"$PSScriptRoot\bin\Central.exe" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "ok: bin\Central.exe"
