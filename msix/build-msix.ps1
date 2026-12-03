param(
    [string]$Version = "1.8.2.0",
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
$source = Join-Path $root "dist-msix"

# makeappx/signtool come from Microsoft.Windows.SDK.BuildTools (kept in the local
# .tools folder) or an installed Windows SDK, in that order.
$makeappxCandidates = @(
    @(
        (Get-ChildItem (Join-Path $root "..\.tools\msix\buildtools\bin") -Filter makeappx.exe -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName),
        (Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Filter makeappx.exe -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName)
    ) | Where-Object { $_ -and (Test-Path $_) }
)

if ($makeappxCandidates.Count -eq 0) {
    throw "makeappx.exe not found. Put Microsoft.Windows.SDK.BuildTools under ..\.tools\msix\buildtools."
}
$makeappx = $makeappxCandidates[0]
$signtool = Join-Path (Split-Path $makeappx -Parent) "signtool.exe"

if (-not (Test-Path (Join-Path $source "Easy-ClipBoard.exe"))) {
    throw "dist-msix is missing. Run build-msix.bat (not build-installer.bat) first."
}

if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
New-Item -ItemType Directory -Path $payload | Out-Null
Get-ChildItem $source -File |
    Where-Object { $_.Extension -notin ".log", ".pdb" } |
    Copy-Item -Destination $payload
Copy-Item $assets (Join-Path $payload "Assets") -Recurse

# Patch the identity so the same manifest works for local test and Store builds.
[xml]$doc = Get-Content $manifest
$doc.Package.Identity.Version = $Version
$doc.Package.Identity.Publisher = $Publisher
$doc.Package.Identity.Name = $IdentityName
$doc.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$doc.Save((Join-Path $payload "AppxManifest.xml"))

$out = Join-Path $root "release\Easy-ClipBoard_${Version}_x64.msix"
New-Item -ItemType Directory -Path (Split-Path $out -Parent) -Force | Out-Null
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
