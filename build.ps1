# Builds ToastiMedia into dist\ToastiMedia, then its zip and its Setup file.
# Needs the .NET 10 SDK, 7-Zip and NSIS. The video engine and speech model are downloaded once and checked against known hashes.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$native = Join-Path $root 'native'
$7z = @('C:\Program Files\7-Zip\7z.exe', '7z') | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
$dotnet = @("$env:USERPROFILE\.dotnet\dotnet.exe", 'dotnet') | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1

function Get-Checked($url, $file, $sha) {
    if (-not (Test-Path $file)) { Write-Host "Downloading $(Split-Path $file -Leaf)"; $ProgressPreference = 'SilentlyContinue'; Invoke-WebRequest $url -OutFile $file -UseBasicParsing }
    if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $sha) { Remove-Item $file; throw "$file did not match its expected hash and was deleted." }
}

New-Item -ItemType Directory -Force "$native\models" | Out-Null
if (-not (Test-Path "$native\libmpv-2.dll")) {
    Get-Checked 'https://github.com/zhongfly/mpv-winbuild/releases/download/2026-12-24-af4a2cd749/mpv-dev-x86_64-20261224-git-af4a2cd749.7z' "$native\mpv.7z" 'ead8b771123d1b2178dd9ecf5d6967b568e021f3be1a6fee94f2d7110e85fa43'
    & $7z e "$native\mpv.7z" "-o$native" libmpv-2.dll -y -bso0
}
Get-Checked 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q5_1.bin' "$native\models\ggml-base-q5_1.bin" '422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898'

$out = Join-Path $root 'dist\ToastiMedia'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
# Never reuse files from a test build.
if (Test-Path "$root\src\obj\Release") { Remove-Item "$root\src\obj\Release" -Recurse -Force }
& $dotnet publish "$root\src\ToastiMedia.csproj" -c Release -o $out -nologo -v q -m:1 -nodeReuse:false -p:UseSharedCompilation=false -p:PublishReadyToRun=true
if ($LASTEXITCODE) { throw 'Build failed' }
if ([Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes("$out\ToastiMedia.dll")).Contains('TOASTIMEDIA_API') -or [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes("$out\ToastiMedia.dll"), 1, (Get-Item "$out\ToastiMedia.dll").Length - 1).Contains('TOASTIMEDIA_API')) { throw 'This is a test build' }
Copy-Item "$root\LICENSE", "$root\NOTICE.md" $out
# Auto captions need Microsoft's C++ runtime, which not every PC has. Beside ToastiMedia.exe it works with no install and no admin rights.
$where = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = if (Test-Path $where) { & $where -latest -products * -property installationPath }
$redist = if ($vs) { Get-ChildItem "$vs\VC\Redist\MSVC\*\x64\Microsoft.VC14*.*" -Directory -ErrorAction SilentlyContinue }
foreach ($name in 'msvcp140.dll', 'vcruntime140.dll', 'vcruntime140_1.dll', 'vcomp140.dll') {
    $dll = $redist | ForEach-Object { Get-ChildItem $_.FullName -Filter $name } | Sort-Object { [version]$_.VersionInfo.FileVersionRaw } | Select-Object -Last 1
    if (-not $dll) { $dll = Get-Item "$env:SystemRoot\System32\$name" }
    $sig = Get-AuthenticodeSignature $dll.FullName
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "$name is not signed by Microsoft" }
    Copy-Item $dll.FullName $out; Write-Host "Added $name $($dll.VersionInfo.FileVersionRaw)"
}
# The updater reads this list to fetch only what changed. Upload it to the release next to the zip.
$base = (Resolve-Path $out).Path.Length + 1
$files = Get-ChildItem $out -Recurse -File | ForEach-Object { [ordered]@{ path = $_.FullName.Substring($base).Replace('\', '/'); size = $_.Length; sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower() } }
[IO.File]::WriteAllText("$root\dist\files.json", (ConvertTo-Json @($files) -Compress))
$zip = "$root\dist\ToastiMedia-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
& $7z a $zip $out -mx=5 -bso0 -bsp0
$version = (Get-Item "$out\ToastiMedia.dll").VersionInfo.ProductVersion.Split('+')[0]
Remove-Item "$root\dist\ToastiMedia-Setup-*.exe"
$setup = "$root\dist\ToastiMedia-Setup-$version.exe"
$nsis = @("${env:ProgramFiles(x86)}\NSIS\makensis.exe", 'makensis') + @(Get-ChildItem "$env:LOCALAPPDATA\electron-builder\Cache" -Recurse -Filter makensis.exe -ErrorAction SilentlyContinue | ForEach-Object FullName) | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
if (-not $nsis) { throw 'NSIS is missing. Get it free from https://nsis.sourceforge.io' }
& $nsis /V2 /WX "/DVERSION=$version" "/DSOURCE=$out" "/DOUTPUT=$setup" "/DROOT=$root" "$root\installer\setup.nsi"
if ($LASTEXITCODE) { throw 'The Setup file could not be made' }
Write-Host "Done: $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB) and $(Split-Path $setup -Leaf) ($([math]::Round((Get-Item $setup).Length / 1MB)) MB). Release tag: v$version"
