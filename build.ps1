$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$cache = Join-Path $root '.build'
$engine = Join-Path $root 'rust'
$rustTarget = Join-Path $cache 'rust-target'
$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $cache,$out | Out-Null

function Check-Exit([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed (exit $LASTEXITCODE)" }
}

if (-not (Test-Path -LiteralPath (Join-Path $engine 'Cargo.toml'))) { throw 'Rust source is missing from rust/.' }

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) { throw 'Install Visual Studio Build Tools with C++ and the Windows SDK.' }
$vsPath = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vsPath) { throw 'Visual Studio C++ tools not found.' }
$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'
& $env:ComSpec /d /c "`"$vcvars`" >nul && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] }
}
Check-Exit 'Load C++ tools'
$mediaCarrier = Join-Path $cache 'discord_media_core.dll'
& cl.exe /nologo /LD /O2 /GS /W4 "$root\media-carrier.c" "/Fo$cache\media-carrier.obj" /link "/OUT:$mediaCarrier" "/IMPLIB:$cache\media-carrier.lib"
Check-Exit 'Build media carrier'

Push-Location $engine
$previousTarget = $env:CARGO_TARGET_DIR
try {
    $env:CARGO_TARGET_DIR = $rustTarget
    $toolchain = '1.100.0'
    $stableVersion = & rustc +stable --version 2>$null
    if ($stableVersion -match '^rustc 1\.100\.0 ') { $toolchain = 'stable' }
    cargo "+$toolchain" test --locked -p drover-core
    Check-Exit 'Engine tests'
    cargo "+$toolchain" build --release --locked --target x86_64-pc-windows-msvc -p drover-coremsg
    Check-Exit 'Build engine'
} finally { $env:CARGO_TARGET_DIR = $previousTarget; Pop-Location }

Add-Type -AssemblyName System.Drawing
$bitmap = New-Object System.Drawing.Bitmap 64,64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::FromArgb(38,38,43))
$font = New-Object System.Drawing.Font 'Segoe UI Semibold',38
$brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(218,218,225))
$graphics.DrawString('P',$font,$brush,10,0)
$icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
$iconPath = Join-Path $cache 'app.ico'
$stream = [IO.File]::Create($iconPath)
$icon.Save($stream)
$stream.Dispose(); $icon.Dispose(); $brush.Dispose(); $font.Dispose(); $graphics.Dispose(); $bitmap.Dispose()

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dll = Join-Path $rustTarget 'x86_64-pc-windows-msvc\release\CoreMessaging.dll'
$exe = Join-Path $out 'PhoenixDrover.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll "/win32manifest:$root\app.manifest" "/win32icon:$iconPath" "/out:$exe" "/resource:$dll,CoreMessaging.dll" "/resource:$root\assets\drover.ini,drover.ini" "/resource:$root\assets\drover-packet.bin,drover-packet.bin" "/resource:$root\NOTICE,NOTICE" "/resource:$engine\third_party\minhook\LICENSE.txt,MinHook-LICENSE.txt" "/resource:$mediaCarrier,discord_media_core.dll" "$root\Program.cs" "$root\Media.cs"
Check-Exit 'Build installer'
$testRun = Start-Process -FilePath $exe -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
if ($testRun.ExitCode -ne 0) { throw 'Installer verification failed. See dist/self-test-error.txt.' }

Copy-Item -LiteralPath (Join-Path $root 'NOTICE') -Destination $out -Force
Copy-Item -LiteralPath (Join-Path $engine 'third_party\minhook\LICENSE.txt') -Destination (Join-Path $out 'MinHook-LICENSE.txt') -Force
Get-FileHash -LiteralPath $exe -Algorithm SHA256 | ForEach-Object { '{0}  PhoenixDrover.exe' -f $_.Hash } | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ASCII
Compress-Archive -LiteralPath $exe,(Join-Path $out 'NOTICE'),(Join-Path $out 'MinHook-LICENSE.txt'),(Join-Path $out 'SHA256SUMS.txt') -DestinationPath (Join-Path $out 'PhoenixDrover.zip') -Force
Write-Output "Built and verified: $exe"
