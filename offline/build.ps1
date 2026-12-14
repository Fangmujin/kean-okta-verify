$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 or newer.' }
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts'
$package = Join-Path $output 'KeanTOTP-Offline-Windows'
New-Item -ItemType Directory -Path $package -Force | Out-Null
$source = Join-Path $PSScriptRoot 'OfflineTotp.cs'
$tests = Join-Path $PSScriptRoot 'Verify.cs'
$references = @('/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Security.dll')
$exe = Join-Path $package 'KeanTOTP-Offline.exe'
& $compiler /nologo /codepage:65001 /optimize+ /warnaserror+ /target:winexe "/out:$exe" @references $source
if ($LASTEXITCODE -ne 0) { throw 'Desktop compilation failed.' }
$verification = Join-Path $output 'Verify.exe'
& $compiler /nologo /codepage:65001 /warnaserror+ /target:exe /main:KeanTotpOffline.Verify "/out:$verification" @references $source $tests
if ($LASTEXITCODE -ne 0) { throw 'Verification compilation failed.' }
& $verification
if ($LASTEXITCODE -ne 0) { throw 'Verification failed.' }
Copy-Item (Join-Path $PSScriptRoot 'README.md'), (Join-Path $root 'LICENSE') -Destination $package
$zip = Join-Path $output 'KeanTOTP-Offline-Windows.zip'
Compress-Archive -LiteralPath $exe, (Join-Path $package 'README.md'), (Join-Path $package 'LICENSE') -DestinationPath $zip -Force
$sha = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$zip.sha256" -Encoding Ascii -Value "$sha  KeanTOTP-Offline-Windows.zip"
Get-Item -LiteralPath $zip
