param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$MeitouClientDirectory,
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$sdk = (Resolve-Path -LiteralPath $MeitouClientDirectory).Path
$scratch = [IO.Path]::GetFullPath($OutputDirectory)
$sep = [IO.Path]::DirectorySeparatorChar
if ($scratch.TrimEnd($sep) -eq $repository.TrimEnd($sep) -or
    $scratch.StartsWith($repository.TrimEnd($sep) + $sep,[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $scratch)) { throw 'Choose a new scratch directory outside the repository.' }
foreach ($name in @('Meitou.Core.dll','Meitou.Data.dll','Meitou.Simulation.dll','MeitouClient.dll','0Harmony.dll')) {
    if (!(Test-Path -LiteralPath (Join-Path $sdk $name) -PathType Leaf)) { throw "Missing isolated Meitou reference: $name" }
}
$qa = 'meitou/BridgeMarket/QA/ConnectedOrder036'
$projects = @(
    'meitou/qa/NativeShelfBuySelection/NativeShelfBuySelection.Checks.csproj',
    'meitou/qa/NativeShelfPayApproval/NativeShelfPayApproval.csproj',
    'meitou/qa/ShelfConfirmationBench/ShelfConfirmationBench.Checks.csproj',
    'meitou/qa/NativeShelfLegProvenance/NativeShelfLegProvenance.Checks.csproj',
    'meitou/qa/WarehouseRemainderHandoff/WarehouseRemainderHandoff.Checks.csproj',
    "$qa/CliFinalizerStructural/NativeCliShelfFinalizerRules.csproj",
    "$qa/M03NativeSplitPreview/NativeSplitPreview.Checks.csproj",
    "$qa/FiveTerminalOrdersStructural/FiveTerminalOrders.csproj",
    "$qa/M04SharedPhysicalAdmission/M04SharedPhysicalAdmission.csproj",
    "$qa/M05MultiTripFence/MultiTripFence.Checks.csproj",
    "$qa/M02RefillOriginStructural/OriginStructural.csproj",
    "$qa/ArchivedSellerHandLease/Test.csproj",
    "$qa/MtmdShadowMergeStructural/Test.csproj",
    "$qa/ProductMtmdInventory/ProductMtmdInventory.csproj",
    "$qa/M07OwnershipCensus/Test.csproj",
    "$qa/M13NativeShiftIntake/Guard.csproj",
    "$qa/M14ReplacementGate/Test.csproj",
    "$qa/M08ScopedProcurementStructural/ScopedProcurementPlanStructural.csproj",
    "$qa/M10MerchantChoiceStructural/MerchantChoice.csproj",
    "$qa/M22MineCapitalStructural/Guard.csproj",
    "$qa/M21TreasuryStructural/TreasuryBudget.csproj",
    "$qa/M20ParityStructural/Parity.csproj",
    "$qa/M28QueuedAfterFreeze/QueuedAfterFreeze.csproj",
    "$qa/M23BasketCrisisStructural/Guard.csproj",
    "$qa/M19ImportVsMakeStructural/ComparePlan.csproj"
)
$gitArgs = @('-c', "safe.directory=$($repository.Replace('\','/'))", '-C', $repository)
$production = 'meitou/ConnectedOrder036'
$inputDirs = @($production, "$qa/NativeWriteGuard") + @($projects | ForEach-Object { Split-Path -Path $_ -Parent })
$inputDirs = @($inputDirs | ForEach-Object { $_.Replace('\','/') } | Sort-Object -Unique)
$changed = @(git @gitArgs status --porcelain -- @inputDirs)
if ($LASTEXITCODE -ne 0 -or $changed.Count -gt 0) { throw 'Selected build inputs must be clean and tracked.' }
$commit = git @gitArgs rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the selected commit.' }
$inputs = @(git @gitArgs ls-files -- @inputDirs | Where-Object { $_ -match '\.(cs|csproj)$' })
if ($LASTEXITCODE -ne 0 -or $inputs.Count -lt 1) { throw 'No exact tracked build inputs.' }
[IO.Directory]::CreateDirectory($scratch) | Out-Null
foreach ($relative in $inputs) {
    $from = Join-Path $repository $relative
    $to = Join-Path $scratch $relative
    if ((Get-Item -LiteralPath $from).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked input is not allowed: $relative" }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to)) | Out-Null
    Copy-Item -LiteralPath $from -Destination $to
}
[IO.File]::WriteAllText((Join-Path $scratch 'NuGet.Config'),
    '<configuration><packageSources><clear /></packageSources></configuration>')
$env:DOTNET_CLI_HOME = Join-Path $scratch '.dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$log = Join-Path $scratch 'structural-results.txt'
"Commit=$commit" | Tee-Object -FilePath $log
$build = Join-Path $scratch "$production/ConnectedOrder.csproj"
& $Dotnet build $build -c Release "-p:MeitouClientDirectory=$sdk" -p:NuGetAudit=false |
    Tee-Object -FilePath $log -Append
if ($LASTEXITCODE -ne 0) { throw 'ConnectedOrder Release build failed.' }
foreach ($relative in $projects) {
    "STRUCTURAL_PROJECT $relative" | Tee-Object -FilePath $log -Append
    $project = Join-Path $scratch $relative
    & $Dotnet run --project $project -c Release "-p:MeitouClientDirectory=$sdk" -p:NuGetAudit=false |
        Tee-Object -FilePath $log -Append
    if ($LASTEXITCODE -ne 0) { throw "Structural checks failed: $relative" }
}
"STRUCTURAL_CUMULATIVE_PASS projects=$($projects.Count) gameActions=0 noDispatch=True noPayment=True" |
    Tee-Object -FilePath $log -Append
