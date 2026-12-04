param(
    [string]$DotNetPath = 'dotnet',
    [string]$WinAppPath = "$PSScriptRoot\.tools\winapp-0.8\winapp.exe",
    [ValidateSet('x64','arm64')][string[]]$Architecture = @('x64'),
    [string]$CertificateThumbprint,
    [switch]$SelfSigned,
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
    if ($SelfSigned) {
        if ($CertificateThumbprint) { throw 'Use either SelfSigned or CertificateThumbprint.' }
        $CertificateThumbprint = 'A0A8F2F99EE3A32D1AC9579323679AEEFEEAFAE4'
    }
    [xml]$manifest = Get-Content 'CloudflareOne.Fluent\Package.appxmanifest' -Raw
    if ($CertificateThumbprint) {
        $certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint" -ErrorAction Stop
        if (-not $certificate.HasPrivateKey -or $certificate.NotBefore -gt (Get-Date) -or $certificate.NotAfter -le (Get-Date)) { throw 'The signing certificate is not valid or has no private key. Restore the original signing key; do not replace it for an existing release.' }
        if ($certificate.Subject -ne $manifest.Package.Identity.Publisher) { throw 'The certificate subject must match the package publisher.' }
    }
    $portableArchives = @()
    foreach ($arch in $Architecture) {
        $portableRoot = Join-Path $PSScriptRoot ".build\portable\$arch\$([guid]::NewGuid().ToString('N'))"
        $platform = if ($arch -eq 'arm64') { 'ARM64' } else { 'x64' }
        & $DotNetPath publish 'CloudflareOne.Fluent\CloudflareOne.Fluent.csproj' -c Release -r "win-$arch" "-p:Platform=$platform" -p:WindowsPackageType=None -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:GenerateAppxPackageOnBuild=false -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o $portableRoot -v:minimal
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $portableRoot 'CloudflareOne.Fluent.exe'))) { throw "Portable $arch publish failed." }
        Copy-Item -LiteralPath 'README.md','PRIVACY.md','LICENSE' -Destination $portableRoot
        $portableArchive = Join-Path $PSScriptRoot ".build\release\CloudfluentOne-win-$arch-portable.zip"
        Compress-Archive -Path (Join-Path $portableRoot '*') -DestinationPath $portableArchive -CompressionLevel Optimal -Force
        $portableArchives += $portableArchive
    }
    $extension = if ($Architecture.Count -gt 1) { '.msixbundle' } else { '.msix' }
    $output = Join-Path $PSScriptRoot ".build\release\CloudfluentOne$extension"
    $arguments = @('package','CloudflareOne.Fluent\CloudflareOne.Fluent.csproj','-c','Release','--no-sign','-p','PublishAot=true','-p','SelfContained=true','-p','GenerateAppxPackageOnBuild=false','--output',$output)
    foreach ($arch in $Architecture) { $arguments += @('--arch',$arch) }
    & $WinAppPath @arguments
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $output)) { throw 'Release packaging failed.' }
    if ($CertificateThumbprint) {
        $signTool = Get-Command signtool.exe -ErrorAction SilentlyContinue
        if (-not $signTool) {
            $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
            $candidate = Get-ChildItem -LiteralPath $kits -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending |
                ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if ($candidate) { $signTool = Get-Command $candidate }
        }
        if (-not $signTool) {
            $candidate = Get-ChildItem -LiteralPath (Join-Path $env:NUGET_PACKAGES 'microsoft.windows.sdk.buildtools') -Filter signtool.exe -Recurse -File |
                Where-Object FullName -Match '\\x64\\signtool\.exe$' | Sort-Object FullName -Descending | Select-Object -First 1
            if ($candidate) { $signTool = Get-Command $candidate.FullName }
        }
        if (-not $signTool) { throw 'Install the Windows SDK signing tools or add signtool.exe to PATH.' }
        & $signTool.Source sign /sha1 $CertificateThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $output
        if ($LASTEXITCODE -ne 0) { throw 'Package signing failed.' }
        if ($SelfSigned) {
            # Check the CMS signature without installing a certificate into a trusted store.
            Add-Type -AssemblyName System.Security.Cryptography.Pkcs
            $archive = [IO.Compression.ZipFile]::OpenRead($output)
            try {
                $entry = $archive.GetEntry('AppxSignature.p7x')
                if (-not $entry) { throw 'The package has no signature.' }
                $reader = [IO.BinaryReader]::new($entry.Open())
                try {
                    if ($reader.ReadUInt32() -ne 0x58434B50) { throw 'The package signature header is invalid.' }
                    $cms = [Security.Cryptography.Pkcs.SignedCms]::new()
                    $cms.Decode($reader.ReadBytes([int]$entry.Length - 4))
                    $cms.CheckSignature($true)
                    if ($cms.SignerInfos.Count -ne 1 -or $cms.SignerInfos[0].Certificate.Thumbprint -ne $CertificateThumbprint) { throw 'The package was signed with an unexpected certificate.' }
                } finally { $reader.Dispose() }
            } finally { $archive.Dispose() }
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class CloudfluentPackageTrust
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfo
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] public string Path;
        public IntPtr File, Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr Policy, Sip;
        public uint Ui, Revocation, Choice;
        public IntPtr File;
        public uint Action;
        public IntPtr State, Url;
        public uint Flags, Context;
        public IntPtr Settings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
    public static int Verify(string path)
    {
        var file = new FileInfo { Size = (uint)Marshal.SizeOf<FileInfo>(), Path = path };
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
        Marshal.StructureToPtr(file, pointer, false);
        var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), Ui = 2, Choice = 1, File = pointer, Action = 1, Flags = 0x1000 };
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        try { return WinVerifyTrust(new IntPtr(-1), ref action, ref data); }
        finally
        {
            data.Action = 2;
            WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            Marshal.DestroyStructure<FileInfo>(pointer);
            Marshal.FreeHGlobal(pointer);
        }
    }
}
'@
            $trustResult = [CloudfluentPackageTrust]::Verify($output)
            # CERT_E_UNTRUSTEDROOT is expected until the user explicitly trusts this certificate.
            if ($trustResult -notin @(0, -2146762487)) { throw ('Package verification failed: 0x{0:X8}.' -f $trustResult) }
            Export-Certificate -Cert $certificate -FilePath (Join-Path $PSScriptRoot '.build\release\CloudfluentOne-SelfSigned.cer') -Force | Out-Null
            Write-Host "Self-signed signature verified. Trusted on this computer: $($trustResult -eq 0). Users must trust the public certificate before installing."
        } else {
            & $signTool.Source verify /pa $output
            if ($LASTEXITCODE -ne 0) { throw 'The signed package did not pass trust verification.' }
        }
    }
    $hash = Get-FileHash -LiteralPath $output -Algorithm SHA256
    "$($hash.Hash)  $([IO.Path]::GetFileName($output))" | Set-Content -LiteralPath '.build\release\SHA256SUMS.txt' -Encoding ascii
    if ($SelfSigned) {
        $certificateHash = Get-FileHash -LiteralPath '.build\release\CloudfluentOne-SelfSigned.cer' -Algorithm SHA256
        "$($certificateHash.Hash)  CloudfluentOne-SelfSigned.cer" | Add-Content -LiteralPath '.build\release\SHA256SUMS.txt' -Encoding ascii
    }
    foreach ($portableArchive in $portableArchives) {
        $portableHash = Get-FileHash -LiteralPath $portableArchive -Algorithm SHA256
        "$($portableHash.Hash)  $([IO.Path]::GetFileName($portableArchive))" | Add-Content -LiteralPath '.build\release\SHA256SUMS.txt' -Encoding ascii
    }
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
    [ordered]@{path=$output;portableArchives=$portableArchives;architectures=$Architecture;nativeAot=$true;signed=[bool]$CertificateThumbprint;selfSigned=[bool]$SelfSigned;certificateThumbprint=$CertificateThumbprint;sha256=$hash.Hash} |
        ConvertTo-Json | Set-Content -LiteralPath '.build\release\package-result.json' -Encoding utf8
    Write-Host "Created $output"
    if (-not $CertificateThumbprint) { Write-Host 'Unsigned package: provide the chosen publisher signing certificate before distribution.' }
} finally { Pop-Location }
