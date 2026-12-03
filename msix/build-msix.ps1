param(
    [string]$Version = "1.6.0.0",
    [string]$Publisher = "CN=Easy-ClipBoard",
    [string]$IdentityName = "Easy-ClipBoard",
    [string]$PublisherDisplayName = "Easy-ClipBoard",
    [switch]$Sign
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$payload = Join-Path $PSScriptRoot "payload"
$assets = Join-Path $PSScriptRoot "Assets"
$manifest = Join-Path $PSScriptRoot "Package.appxmanifest"
$tools = Join-Path $root "..\.tools\msix\buildtools\bin\10.0.28000.0\x64"
$makeappx = Join-Path $tools "makeappx.exe"
$signtool = Join-Path $tools "signtool.exe"

if (-not (Test-Path $makeappx)) { throw "makeappx not found: $makeappx" }
if (-not (Test-Path (Join-Path $root "dist-installer\Easy-ClipBoard.exe"))) {
    throw "run build-installer.bat first (dist-installer is missing)"
}

if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
New-Item -ItemType Directory -Path $payload | Out-Null
Get-ChildItem (Join-Path $root "dist-installer") -File |
    Where-Object { $_.Extension -notin ".log", ".pdb" } |
    Copy-Item -Destination $payload
Copy-Item $assets (Join-Path $payload "Assets") -Recurse

# Patch the identity so the same manifest works for dev and Store builds.
[xml]$doc = Get-Content $manifest
$doc.Package.Identity.Version = $Version
$doc.Package.Identity.Publisher = $Publisher
$doc.Package.Identity.Name = $IdentityName
$doc.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$doc.Save((Join-Path $payload "AppxManifest.xml"))

$out = Join-Path $root "release\Easy-ClipBoard_${Version}_x64.msix"
& $makeappx pack /d $payload /p $out /o
if ($LASTEXITCODE -ne 0) { throw "makeappx failed with $LASTEXITCODE" }

if ($Sign) {
    $cert = Get-ChildItem Cert:\CurrentUser\My |
        Where-Object { $_.Subject -eq $Publisher } |
        Select-Object -First 1
    if (-not $cert) { throw "no dev certificate for $Publisher (run make-dev-cert.ps1)" }
    & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $out
    if ($LASTEXITCODE -ne 0) { throw "signtool failed with $LASTEXITCODE" }
}

Write-Output "MSIX: $out"
