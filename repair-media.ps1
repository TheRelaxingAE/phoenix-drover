param(
    [Parameter(Mandatory=$true)][string]$DiscordFolder,
    [switch]$Restore
)
$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $DiscordFolder).Path
$media = Join-Path $folder 'discord_media_core.dll'
$original = Join-Path $folder 'phoenix_drover_media_original.dll'
$record = Join-Path $folder 'phoenix-drover-media.json'
foreach ($process in Get-Process Discord,DiscordCanary,DiscordPTB,discord_media -ErrorAction SilentlyContinue) {
    throw 'Quit Discord from its tray icon before repairing or restoring media.'
}
function Hash($path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
if ($Restore) {
    $state = Get-Content -LiteralPath $record -Raw | ConvertFrom-Json
    if ((Hash $media) -ne $state.carrier -or (Hash $original) -ne $state.original) {
        throw 'Files changed since repair. Backups have been retained; restore manually.'
    }
    Copy-Item -LiteralPath $original -Destination $media -Force
    Remove-Item -LiteralPath $original,$record
    Write-Output 'Original media DLL restored.'
    exit
}
if (!(Test-Path -LiteralPath (Join-Path $folder 'discord_media.exe')) -or
    !(Test-Path -LiteralPath (Join-Path $folder 'CoreMessaging.dll'))) {
    throw 'Select a Phoenix folder with Direct mode already installed and discord_media.exe present.'
}
if ((Test-Path -LiteralPath $original) -or (Test-Path -LiteralPath $record)) {
    throw 'A media repair backup already exists. Restore it before applying again.'
}
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
& $env:ComSpec /d /c "`"$vcvars`" >nul && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] }
}
$out = Join-Path $PSScriptRoot '.build\media-carrier'
New-Item -ItemType Directory -Path $out -Force | Out-Null
& cl.exe /nologo /LD /O2 /GS /W4 (Join-Path $PSScriptRoot 'media-carrier.c') "/Fo$out\carrier.obj" /link "/OUT:$out\discord_media_core.dll" "/IMPLIB:$out\carrier.lib"
if ($LASTEXITCODE -ne 0) { throw 'Media carrier build failed.' }
$carrier = Join-Path $out 'discord_media_core.dll'
$state = @{original=(Hash $media); carrier=(Hash $carrier)}
Copy-Item -LiteralPath $media -Destination $original
try {
    $state | ConvertTo-Json | Set-Content -LiteralPath $record -Encoding UTF8
    Copy-Item -LiteralPath $carrier -Destination $media -Force
    if ((Hash $media) -ne $state.carrier) { throw 'Carrier verification failed.' }
} catch {
    Copy-Item -LiteralPath $original -Destination $media -Force
    throw
}
Write-Output 'Media carrier installed. Restart Discord and test a voice channel. Restore with the same command plus -Restore before using Disable Direct Mode.'
