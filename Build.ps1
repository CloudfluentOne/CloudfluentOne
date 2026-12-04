param(
    [string]$DotNetPath = 'dotnet',
    [string]$WinAppPath = "$PSScriptRoot\.tools\winapp-0.8\winapp.exe",
    [switch]$Run
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path '.build\home','.build\tmp' | Out-Null
    $env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.build\home'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    $env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.build\packages'
    $env:WINAPP_CLI_CACHE_DIRECTORY = Join-Path $PSScriptRoot '.tools\cache\winapp'
    $env:WINAPP_CLI_TELEMETRY_OPTOUT = '1'
    $env:TEMP = Join-Path $PSScriptRoot '.build\tmp'
    $env:TMP = $env:TEMP
    $dotnetCommand = Get-Command $DotNetPath -ErrorAction Stop
    $env:PATH = "$(Split-Path $dotnetCommand.Source -Parent);$env:PATH"
    if (-not (Test-Path -LiteralPath $WinAppPath)) { $WinAppPath = 'winapp' }
    if ($Run) {
        $nativeOutput = (Join-Path $PSScriptRoot '.build\native-aot\win-x64') + '\'
        & $WinAppPath run 'CloudflareOne.Fluent\CloudflareOne.Fluent.csproj' --aot -c Release --arch x64 -p Platform=x64 -p GenerateAppxPackageOnBuild=false -p "PublishDir=$nativeOutput" --devtools off --detach --json
        if ($LASTEXITCODE -ne 0) { throw 'WinUI launch failed.' }
    } else {
        & $DotNetPath publish 'CloudflareOne.Fluent\CloudflareOne.Fluent.csproj' -c Release -r win-x64 -p:Platform=x64 -p:GenerateAppxPackageOnBuild=false -o '.build\native-aot\win-x64' -v:minimal
        if ($LASTEXITCODE -ne 0) { throw 'Native AOT publish failed.' }
    }
} finally { Pop-Location }
