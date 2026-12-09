param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string] $Version
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path -Parent $PSScriptRoot
$output = Join-Path $repo "artifacts/installer/$Version"
$project = Join-Path $repo 'src/PasswordManager.Presentation/PasswordManager.Presentation.csproj'
$wixVersion = '5.0.2'
$tools = Join-Path $repo 'artifacts/installer/tools'
$wix = Join-Path $tools 'wix.exe'

if (!(Test-Path -LiteralPath $wix)) {
    dotnet tool install wix --version $wixVersion --tool-path $tools
}

$extensions = 'WixToolset.UI.wixext', 'WixToolset.Util.wixext'
$installed = & $wix extension list --global
foreach ($extension in $extensions) {
    if ($installed -notcontains "$extension $wixVersion") {
        & $wix extension add --global "$extension/$wixVersion"
    }
}

$publish = Join-Path $output "publish-$([Guid]::NewGuid().ToString('N'))"
dotnet publish $project -c Release -r win-x64 --self-contained true "-p:Version=$Version" -o $publish
$msi = Join-Path $output "PasswordManager-$Version-win-x64.msi"
$wxs = Join-Path $PSScriptRoot 'PasswordManager.wxs'
& $wix build $wxs -arch x64 -d "ProductVersion=$Version" -bindpath "publish=$publish" `
    -ext "WixToolset.UI.wixext/$wixVersion" -ext "WixToolset.Util.wixext/$wixVersion" -o $msi
Get-FileHash -LiteralPath $msi
