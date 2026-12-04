param(
    [string]$DotNetPath = 'dotnet',
    [string]$WinAppPath = "$PSScriptRoot\.tools\winapp-0.8\winapp.exe",
    [ValidateSet('x64','arm64')][string[]]$Architecture = @('x64'),
    [string]$CertificateThumbprint,
    [uri]$AppInstallerUri,
    [uri]$PackageUri,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path '.build\home','.build\tmp','.build\release' | Out-Null
    $env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.build\home'
    $env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.build\packages'
    $env:WINAPP_CLI_CACHE_DIRECTORY = Join-Path $PSScriptRoot '.tools\cache\winapp'
    $env:WINAPP_CLI_TELEMETRY_OPTOUT = '1'
    $env:TEMP = Join-Path $PSScriptRoot '.build\tmp'; $env:TMP = $env:TEMP
    $sdk = Get-Command $DotNetPath -ErrorAction Stop
    $env:PATH = "$(Split-Path $sdk.Source -Parent);$env:PATH"
    if (-not (Test-Path -LiteralPath $WinAppPath)) { $WinAppPath = 'winapp' }
    $extension = if ($Architecture.Count -gt 1) { '.msixbundle' } else { '.msix' }
    $output = Join-Path $PSScriptRoot ".build\release\CloudfluentOne$extension"
    $arguments = @('package','CloudflareOne.Fluent\CloudflareOne.Fluent.csproj','-c','Release','--no-sign','-p','PublishAot=true','-p','SelfContained=true','-p','GenerateAppxPackageOnBuild=false','--output',$output)
    foreach ($arch in $Architecture) { $arguments += @('--arch',$arch) }
    & $WinAppPath @arguments
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $output)) { throw 'Release packaging failed.' }
    if ($CertificateThumbprint) {
        $certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint" -ErrorAction Stop
        if (-not $certificate.HasPrivateKey -or $certificate.NotAfter -le (Get-Date)) { throw 'The signing certificate is expired or has no private key.' }
        [xml]$manifest = Get-Content 'CloudflareOne.Fluent\Package.appxmanifest' -Raw
        if ($certificate.Subject -ne $manifest.Package.Identity.Publisher) { throw 'The certificate subject must match the package publisher. Choose the release identity before signing.' }
        $signTool = Get-Command signtool.exe -ErrorAction SilentlyContinue
        if (-not $signTool) {
            $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
            $candidate = Get-ChildItem -LiteralPath $kits -Directory | Sort-Object Name -Descending |
                ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if ($candidate) { $signTool = Get-Command $candidate }
        }
        if (-not $signTool) { throw 'Install the Windows SDK signing tools or add signtool.exe to PATH.' }
        & $signTool.Source sign /sha1 $CertificateThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $output
        if ($LASTEXITCODE -ne 0) { throw 'Package signing failed.' }
        & $signTool.Source verify /pa $output
        if ($LASTEXITCODE -ne 0) { throw 'The signed package did not pass trust verification.' }
    }
    $hash = Get-FileHash -LiteralPath $output -Algorithm SHA256
    if ($AppInstallerUri -or $PackageUri) {
        if (-not $AppInstallerUri -or -not $PackageUri -or $AppInstallerUri.Scheme -ne 'https' -or $PackageUri.Scheme -ne 'https') { throw 'Provide HTTPS URLs for both AppInstallerUri and PackageUri.' }
        [xml]$manifest = Get-Content 'CloudflareOne.Fluent\Package.appxmanifest' -Raw
        $namespace = 'http://schemas.microsoft.com/appx/appinstaller/2018'
        $installer = [xml]::new()
        $root = $installer.CreateElement('AppInstaller',$namespace)
        $root.SetAttribute('Uri',$AppInstallerUri.AbsoluteUri)
        $root.SetAttribute('Version',$manifest.Package.Identity.Version)
        [void]$installer.AppendChild($root)
        $main = $installer.CreateElement($(if($Architecture.Count -gt 1){'MainBundle'}else{'MainPackage'}),$namespace)
        foreach($pair in @{Name=$manifest.Package.Identity.Name;Publisher=$manifest.Package.Identity.Publisher;Version=$manifest.Package.Identity.Version;Uri=$PackageUri.AbsoluteUri}.GetEnumerator()) { $main.SetAttribute($pair.Key,$pair.Value) }
        if ($Architecture.Count -eq 1) { $main.SetAttribute('ProcessorArchitecture',$Architecture[0]) }
        [void]$root.AppendChild($main)
        $updates = $installer.CreateElement('UpdateSettings',$namespace)
        $launch = $installer.CreateElement('OnLaunch',$namespace)
        $launch.SetAttribute('HoursBetweenUpdateChecks','24')
        [void]$updates.AppendChild($launch)
        [void]$updates.AppendChild($installer.CreateElement('AutomaticBackgroundTask',$namespace))
        [void]$root.AppendChild($updates)
        $installer.Save((Join-Path $PSScriptRoot '.build\release\CloudfluentOne.appinstaller'))
    }
    [ordered]@{path=$output;architectures=$Architecture;nativeAot=$true;signed=[bool]$CertificateThumbprint;sha256=$hash.Hash} |
        ConvertTo-Json | Set-Content -LiteralPath '.build\release\package-result.json' -Encoding utf8
    Write-Host "Created $output"
    if (-not $CertificateThumbprint) { Write-Host 'Unsigned package: provide the chosen publisher signing certificate before distribution.' }
} finally { Pop-Location }
