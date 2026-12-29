[CmdletBinding()]param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$EngineBuild,[Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$ReviewedEngineSha)
$ErrorActionPreference='Stop';$lab='D:\Kenshi-LEB-Test';$old=Join-Path $lab 'WarehouseScout052-Driver-20261230-023330248';$engine=Join-Path $EngineBuild 'bin\Release\net11.0\Meitou.Simulation.dll';$source=Join-Path $old 'HostLoader052\Loader.cs'
foreach($p in $lab,$old,(Split-Path $source),$source,$EngineBuild,$engine){if((Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected source/build'}}
if((Get-FileHash -LiteralPath $source).Hash -cne '55717F5E10468C4A747EF694619C90234BD534172D1EB51D0DCBDA702879243E' -or (Get-FileHash -LiteralPath $engine).Hash -cne $ReviewedEngineSha){throw 'Wrong immutable scout loader or reviewed route engine'}
function Once([string]$s,[string]$old,[string]$new){if([regex]::Matches($s,[regex]::Escape($old)).Count -ne 1){throw "Route loader splice ambiguous $old"};$s.Replace($old,$new)}
$code=[IO.File]::ReadAllText($source)
$code=Once $code '!ProductionSystem.DryQaWarehouseFixture||mode' '!ProductionSystem.DryQaWarehouseFixture||!DryQaCarryHost.WarehouseRouteCompiled||!DryQaCarryHost.WarehouseCustodyCompiled||Environment.GetEnvironmentVariable("LEB052_WAREHOUSE_PRODUCT_ROUTE")!="PHYSICAL-CUSTODY"||mode'
$code=Once $code 'WarehouseScout052-Paired-' 'WarehouseProductCustody052-Paired-'
$code=Once $code 'ctx.AddGoalType(DryQaCarryHost.WaitRow,"QA dry workshop wait");' ('ctx.AddGoalType(DryQaCarryHost.WaitRow,"QA dry workshop wait");'+"`n"+'                ctx.AddGoalType(DryQaCarryHost.WarehouseProductGoal,"QA prospective product porter");'+"`n"+'                ctx.AddGoalType(DryQaCarryHost.WarehouseProductWait,"QA prospective owned wait"); ctx.AddGoalType(DryQaCarryHost.WarehouseProductWalk,"QA physical product walk");')
$code=Once $code 'horizon,warehouseStage:true)' 'horizon,warehouseStage:true,warehouseRouteStage:mode=="active-two",warehouseIndependentRaw:true,warehouseCustodyStage:mode=="active-two")'
$stage=Join-Path $lab ('WarehouseProductCustody052-HostSource-'+(Get-Date -Format yyyyMMdd-HHmmssfff));if(Test-Path -LiteralPath $stage){throw 'Fresh D loader source required'};New-Item -ItemType Directory -Path $stage|Out-Null
[IO.File]::WriteAllText((Join-Path $stage 'Loader.cs'),$code,[Text.UTF8Encoding]::new($false))
$base=Join-Path (Split-Path -Parent $PSScriptRoot) 'HostLoader052';foreach($f in 'Loader.csproj','Build-Host.ps1'){Copy-Item -LiteralPath (Join-Path $base $f) -Destination $stage}
$out=Join-Path $lab ('DryWorkshop052-Host-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
& (Join-Path $stage 'Build-Host.ps1') -Dotnet $Dotnet -EngineBuild $EngineBuild -Output $out
[pscustomobject]@{host=$out;loaderSource=$stage;engineSha=$ReviewedEngineSha;mounted=$false;launched=$false}|ConvertTo-Json -Compress
