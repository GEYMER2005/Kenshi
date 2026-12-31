[CmdletBinding()]
param([Parameter(Mandatory)][string]$RunRoot,[Parameter(Mandatory)][string]$Dotnet,
[string]$Sdk='D:\Kenshi-LEB-Test\client\0.52.0',
[string]$Source='D:\Kenshi-LEB-Test\DryNativeEngine052Source\src\Meitou.Simulation')
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$lab='D:\Kenshi-LEB-Test'
function Require-LabPath([string]$path,[switch]$Fresh){
    $full=[IO.Path]::GetFullPath($path)
    if(!$full.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Outside detached D lab: $full"}
    if($Fresh -and (Test-Path -LiteralPath $full)){throw "Run root exists: $full"}
    $cursor=if($Fresh){Split-Path -Parent $full}else{$full}
    while($cursor.StartsWith($lab,[StringComparison]::OrdinalIgnoreCase)){
        if(!(Test-Path -LiteralPath $cursor) -or ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Missing or reparse path: $cursor"}
        if($cursor -ieq $lab){break};$cursor=Split-Path -Parent $cursor
    }
    return $full
}
$RunRoot=Require-LabPath $RunRoot -Fresh
$Sdk=Require-LabPath $Sdk
$Source=Require-LabPath $Source
if(@(Get-ChildItem -LiteralPath $Source -Recurse -Force | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Source corpus contains reparse points'}
$Dotnet=(Resolve-Path -LiteralPath $Dotnet).Path
if((& $Dotnet --version) -notmatch '^11\.'){throw 'Local .NET 11 required'}
$hashes=@{
 'Meitou.Core'='226F90AC3D74529BA88273C6CB3659F141534FFACA21A29D40BDCA6884BB5EAF'
 'Meitou.Data'='48720B3967CB5A3543DBC04CCE9D39757998067787D46FBD1774A863BE96C194'
 'Meitou.Simulation'='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
 'CoreMathSharp'='B189661A17C1C35C09800170E784066DADFF778A4156C01E4B05A086BEC3C03D'
 'BepuPhysics'='C077AE7D4A00B9BB39AE623AE87C337F8045E47C1996FD0D84318D696675B78F'
 'BepuUtilities'='44577A823C6282FC793EA80C5EB733DB13210511B5BC521695373D1AE99D814C'
 'DotRecast.Core'='DEA2F4A5203953C609B7EBDA43D525F56C3B51B22047724FFCA0895FA78379F3'
 'DotRecast.Recast'='1455B9B95AC5752477FF98284FA33A91C60AFD8716CB28C87475B46843ECDE33'
 'LiteNetLib'='26441DFC73D3EA16BEC0DFBC694D7121C13DFB71D1AEFCBA97DC7243509E5535'
 'ZstdNet'='105566878F52805DA3B83810451432C97D211434012E574AECB4E0F3C8FA1A75'
}
foreach($name in $hashes.Keys){$path=Require-LabPath (Join-Path $Sdk "$name.dll");if((Get-FileHash -LiteralPath $path).Hash -cne $hashes[$name]){throw "Not exact stock Windows SDK: $name"}}
$sourcePins=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'BASE-SOURCE-SHA256.txt')
foreach($line in $sourcePins){$wanted,$rel=$line -split '\s+',2;$path=Require-LabPath (Join-Path $Source $rel);if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -cne $wanted){throw "Source mismatch: $rel"}}
# Source corpus remains read-only. Only fresh generated copies are built.
$spec=Join-Path $PSScriptRoot 'engine\PatchSpec.json'
$specText=[IO.File]::ReadAllText($spec).Replace([Environment]::NewLine,[string][char]10)
$specHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.UTF8Encoding]::new($false).GetBytes($specText)))
if($specHash -cne 'B031C0639D0433C783A672954D54CB3BAB1A5572B39AA31C61848A59A2DB928A'){throw 'PatchSpec mismatch'}
$patches=$specText | ConvertFrom-Json
New-Item -ItemType Directory -Path $RunRoot|Out-Null
$env:DOTNET_CLI_HOME=Join-Path $RunRoot 'cli'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:MSBUILDDISABLENODEREUSE='1'
$cfg=Join-Path $PSScriptRoot 'NuGet.Config'
$utf=[Text.UTF8Encoding]::new($false)
foreach($mode in 'enabled','disabled'){
    $root=Join-Path $RunRoot $mode
    $eng=Join-Path $root 'engine'
    $can=Join-Path $root 'canary'
    $dst=Join-Path $eng 'Patched'
    New-Item -ItemType Directory -Force $dst,$can | Out-Null
    foreach($name in 'NativeEngine.csproj','RuntimeWorkplace.cs'){Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\engine" $name) -Destination $eng}
    foreach($name in 'Canary.csproj','Program.cs','RoleSafety.cs'){Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\canary" $name) -Destination $can}
    foreach($patch in $patches){
        $path=Require-LabPath (Join-Path $Source $patch.path)
        $src=[IO.File]::ReadAllText($path).Replace([Environment]::NewLine,[string][char]10)
        foreach($change in $patch.changes){
            if(([regex]::Matches($src,[regex]::Escape($change.old))).Count -ne 1){throw "Exact splice mismatch: $($patch.path)"}
            $src=$src.Replace($change.old,$change.new)
        }
        [IO.File]::WriteAllText((Join-Path $dst ([IO.Path]::GetFileName($path))),$src,$utf)
    }
    $qa=($mode -eq 'enabled').ToString().ToLowerInvariant()
    $proj=Join-Path $eng 'NativeEngine.csproj'
    & $Dotnet restore $proj --configfile $cfg "-p:SdkDir=$Sdk" "-p:SourceDir=$Source" "-p:RuntimeQa=$qa" *> "$root\engine-restore.txt"
    if($LASTEXITCODE -ne 0){throw "$mode engine restore"}
    & $Dotnet build $proj -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false "-p:SdkDir=$Sdk" "-p:SourceDir=$Source" "-p:RuntimeQa=$qa" -o "$eng\out" *> "$root\engine-build.txt"
    if($LASTEXITCODE -ne 0){throw "$mode engine build"}
    $dll="$eng\out\Meitou.Simulation.dll"
    $proj=Join-Path $can 'Canary.csproj'
    & $Dotnet restore $proj --configfile $cfg "-p:SdkDir=$Sdk" "-p:EngineDll=$dll" *> "$root\canary-restore.txt"
    if($LASTEXITCODE -ne 0){throw "$mode canary restore"}
    & $Dotnet build $proj -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false "-p:SdkDir=$Sdk" "-p:EngineDll=$dll" -o "$can\out" *> "$root\canary-build.txt"
    if($LASTEXITCODE -ne 0){throw "$mode canary build"}
    if((Get-FileHash $dll).Hash -cne (Get-FileHash "$can\out\Meitou.Simulation.dll").Hash){throw 'Stale assembly copy'}
    & $Dotnet "$can\out\Canary.dll" "$root\synthetic.mod" *> "$root\result.txt"
    if($LASTEXITCODE -ne 0){throw "$mode native canary"}
    $checks=if($mode -eq 'enabled'){61}else{49}
    if(!(Select-String -LiteralPath "$root\result.txt" -Pattern "^PASS $checks " -Quiet)){throw "$mode exact assertion count"}
    Get-Content "$root\result.txt" -Tail 4
}
if((Get-FileHash "$RunRoot\enabled\synthetic.mod").Hash -cne (Get-FileHash "$RunRoot\disabled\synthetic.mod").Hash){throw 'Fixture mismatch'}
'PASS paired Windows native workplace; byte-identical detached FCS'|Tee-Object "$RunRoot\RESULT.txt"
