param(
    [string] $ShvdnReference,
    [switch] $EnableLocalTest,
    [switch] $BuildPhonePreview
)

$ErrorActionPreference = 'Stop'
$sourceRoot = Join-Path $PSScriptRoot 'src'
$outputDirectory = Join-Path $PSScriptRoot 'build'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework C# compiler was not found.'
}

New-Item -Path $outputDirectory -ItemType Directory -Force | Out-Null
$coreSources = @('Market', 'Configuration', 'Persistence') | ForEach-Object {
    Get-ChildItem -LiteralPath (Join-Path $sourceRoot $_) -File -Filter '*.cs' | Select-Object -ExpandProperty FullName
}
$coreSources += Join-Path $sourceRoot 'Quotes\QuoteSeries.cs'
$nativeSources = @('NativeQuoteFeed.cs', 'NativeQuoteMarket.cs', 'EnhancedStockStats.cs', 'EnhancedStockState.cs', 'StoryStockTrade.cs') | ForEach-Object {
    Join-Path $sourceRoot (Join-Path 'Quotes' $_)
}
$commonFlags = @('/nologo', '/optimize+', '/warnaserror+', '/reference:System.Runtime.Serialization.dll', '/reference:System.Xml.dll')
$testExe = Join-Path $outputDirectory 'BawsaqOffline.Tests.exe'
$testSource = Join-Path $PSScriptRoot 'tests\Program.cs'
$previewRoot = Join-Path $sourceRoot 'Game\PhonePreview'
$previewFrame = Join-Path $previewRoot 'PhoneQuoteFrame.cs'
$quantityInput = Join-Path $previewRoot 'ShareQuantityInput.cs'
$browserHandoff = Join-Path $previewRoot 'BawsaqLinkHandoff.cs'
$browserControls = Join-Path $previewRoot 'StockBrowserControls.cs'
$inputRelease = Join-Path $previewRoot 'MarketInputRelease.cs'
& $compiler @commonFlags /target:exe "/out:$testExe" @coreSources @nativeSources $previewFrame $quantityInput $browserHandoff $browserControls $inputRelease $testSource
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }

& $testExe
if ($LASTEXITCODE -ne 0) { throw 'Market tests failed.' }

$quoteSources = @(
    (Join-Path $sourceRoot 'Configuration\Companies.cs')
    (Join-Path $sourceRoot 'Persistence\SnapshotStore.cs')
) + @(Get-ChildItem -LiteralPath (Join-Path $sourceRoot 'Quotes') -File -Filter '*.cs' |
    Select-Object -ExpandProperty FullName)
$quoteDll = Join-Path $outputDirectory 'BawsaqOffline.NativeQuotes.dll'
& $compiler @commonFlags /target:library "/out:$quoteDll" @quoteSources
if ($LASTEXITCODE -ne 0) { throw 'Native quote provider build failed.' }
Write-Output "Built $quoteDll"

if ($BuildPhonePreview) {
    if (!$ShvdnReference) { throw 'The phone preview requires -ShvdnReference.' }
    $reference = (Get-Item -LiteralPath $ShvdnReference).FullName
    $previewDirectory = Join-Path $outputDirectory 'phone-preview'
    New-Item -Path $previewDirectory -ItemType Directory -Force | Out-Null
    $previewSources = @(
        (Join-Path $sourceRoot 'Configuration\StoryModeGate.cs')
        (Join-Path $sourceRoot 'Game\StoryRuntime.cs')
        (Join-Path $previewRoot 'PhoneQuotePreview.cs')
        (Join-Path $previewRoot 'NativeStockPage.cs')
        $previewFrame
        $quantityInput
        $browserHandoff
        $browserControls
        $inputRelease
    )
    $previewDll = Join-Path $previewDirectory 'BawsaqOffline.PhonePreview.dll'
    & $compiler @commonFlags /define:TRACE /target:library "/out:$previewDll" "/reference:$reference" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @quoteSources @previewSources
    if ($LASTEXITCODE -ne 0) { throw 'Phone preview build failed.' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'config.phone-preview.ini.example') `
        -Destination (Join-Path $previewDirectory 'BawsaqOffline.PhonePreview.ini')
    Write-Output "Built $previewDll"
}
elseif ($ShvdnReference) {
    $reference = (Get-Item -LiteralPath $ShvdnReference).FullName
    $gameSources = Get-ChildItem -LiteralPath (Join-Path $sourceRoot 'Game') -File -Filter '*.cs' |
        Select-Object -ExpandProperty FullName
    $adapterDirectory = $outputDirectory
    if ($EnableLocalTest) {
        $adapterDirectory = Join-Path $outputDirectory 'local-test'
        New-Item -Path $adapterDirectory -ItemType Directory -Force | Out-Null
    }
    $modDll = Join-Path $adapterDirectory 'BawsaqOffline.dll'
    $defines = 'TRACE'
    if ($EnableLocalTest) { $defines += ';BAWSAQ_LOCAL_TEST' }
    & $compiler @commonFlags "/define:$defines" /target:library "/out:$modDll" "/reference:$reference" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @coreSources @gameSources
    if ($LASTEXITCODE -ne 0) { throw 'GTA adapter build failed.' }
    Write-Output "Built $modDll"
}
else {
    Write-Output 'GTA adapter compilation requires -ShvdnReference.'
}
