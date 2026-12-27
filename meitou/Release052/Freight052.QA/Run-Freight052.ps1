[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$IsolatedSourceGame,
      [Parameter(Mandatory)][string]$Dotnet,
      [ValidateRange(35000,49000)][int]$Port=38437,[ValidateSet('Admag','ShoBattai')][string]$CityFixture='Admag',[switch]$QaBirthCourier,[switch]$PrepareOnly,[switch]$LaunchApproved)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
if($QaBirthCourier -and $CityFixture -ne 'ShoBattai'){throw 'QA-born courier is supported only in the isolated native ShoBattai fixture.'}
$utf=[Text.UTF8Encoding]::new($false)
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$template=(Resolve-Path -LiteralPath $IsolatedSourceGame).Path
$homeQA=Join-Path $env:LOCALAPPDATA 'Kenshi-LEB-052-QA'
if(!($template.StartsWith($homeQA+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) -or
   !(Test-Path -LiteralPath (Join-Path $template 'data\gamedata.base'))) { throw 'Select the established isolated qa052/game template.' }
if([IO.Path]::GetFileName($client) -ne '0.52.0' -or !(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.exe'))) { throw 'Select 0.52.0.' }
if(!$PrepareOnly -and !$LaunchApproved) { throw 'Slot approval is mandatory. Use -PrepareOnly.' }

$run=Join-Path $env:LOCALAPPDATA ('Kenshi-Freight052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
$game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$isolatedClient=Join-Path $run 'client'
$slotName='Bridge-QA-Freight052';$slot=Join-Path $profile "save\$slotName";$save=Join-Path $slot 'quick.save'
New-Item -ItemType Directory -Path $game,$profile,$isolatedClient,(Join-Path $game 'mods')|Out-Null
"QA root: $run"
foreach($folder in 'data','locale'){
    $source=Get-Item -LiteralPath (Join-Path $template $folder) -Force
    $target=if($source.LinkType){@($source.Target)[0]}else{$source.FullName}
    New-Item -ItemType Junction -Path (Join-Path $game $folder) -Target $target|Out-Null
}
Get-ChildItem -LiteralPath $template -File|Where-Object Name -Match '^(?:kenshi(_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|Copy-Item -Destination $game
Get-ChildItem -LiteralPath $client|Where-Object { (!$_.LinkType -or $_.LinkType -eq 'HardLink') -and (($_.PSIsContainer -and $_.Name -in @('Assets','locale','licenses')) -or (!$_.PSIsContainer -and $_.Name -match '\.(dll|exe|so|json|dat|bin)$')) }|Copy-Item -Destination $isolatedClient -Recurse
if(!(Test-Path -LiteralPath (Join-Path $isolatedClient 'MeitouClient.exe'))){throw 'Isolated client missing.'}
$cache=Join-Path $homeQA 'qa052\profile\terrain'
if(Test-Path -LiteralPath $cache){
    $dest=Join-Path $profile 'terrain';New-Item -ItemType Directory -Path $dest|Out-Null
    Get-ChildItem -LiteralPath $cache -File -Filter 'heightmap-repair-*.bin'|Copy-Item -Destination $dest
}
function Stage-Mod($Name,$Project,$Dll,$Entry) {
    $out=Join-Path $run "build-$Name"
    & $Dotnet build $Project -c Release -o $out "-p:MeitouClientDirectory=$isolatedClient"
    if($LASTEXITCODE){throw "Build failed: $Name"}
    $dir=Join-Path $game "mods\$Name";New-Item -ItemType Directory -Path $dir|Out-Null
    Copy-Item -LiteralPath (Join-Path $out $Dll) -Destination $dir
    $j=@{id=$Name.ToLowerInvariant();apiVersion=11;gameVersion='0.52.0';version='0.1.0';entry=$Entry;assemblies=@($Dll)}
    [IO.File]::WriteAllText((Join-Path $dir 'meitou.json'),($j|ConvertTo-Json -Compress),$utf)
    $wr=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $dir "$Name.mod"),[IO.FileMode]::CreateNew))
    try {
        $wr.Write([int]16);$wr.Write([int]1)
        foreach($line in 'GEYMER2005',"$Name release-isolated QA",'','') {
            $bytes=[Text.Encoding]::UTF8.GetBytes($line);$wr.Write([int]$bytes.Length);$wr.Write($bytes)
        }
        $wr.Write([int]1);$wr.Write([int]0)
    } finally { $wr.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $run "$Name.cfg"),[string[]]@("$Name.mod"),$utf)
}
Stage-Mod LEBFreight052Seed (Join-Path $PSScriptRoot 'Freight052.Seed.csproj') 'LivingEconomyBridge.Freight052Seed.dll' 'LivingEconomyBridge.Meitou.Freight052SeedMod'
Stage-Mod LEBFreight052Only (Join-Path $PSScriptRoot '..\Freight052.Slice.csproj') 'LivingEconomyBridge.Freight052.dll' 'LivingEconomyBridge.Meitou.Freight052TestMount'
if($PrepareOnly){'PREPARED; not launched.';return}

$env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile
$script:seq=0;$script:proc=$null;$script:tcp=$null
function Start-Stage([string]$name,[switch]$Fresh) {
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Game/QA client slot occupied.'}
    $mod=if($Fresh -or $name -eq 'seed'){'LEBFreight052Seed'}else{'LEBFreight052Only'}
    $env:LEB052_FREIGHT_CITY=$CityFixture
    $env:LEB052_FREIGHT_QA_BIRTH=if($QaBirthCourier -and $name -eq 'seed'){'LEB052-QA-ONE-NATIVE-COURIER'}else{''}
    $env:LEB052_FREIGHT_STAGE=if($name -eq 'seed'){'seed'}else{''}
    $env:MEITOU_LOG_NAME="freight-$name.log"
    $cfg=Join-Path $run "$mod.cfg";$script:out=Join-Path $run "$name.out.txt";$err=Join-Path $run "$name.err.txt";$script:responses=Join-Path $run "$name.control.jsonl"
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $cfg),'--quit-after','300')
    if($Fresh){$arg+=@('--new-game');if($CityFixture -eq 'ShoBattai'){$arg+='"Гражданин Империи"'}}else{$arg+=@('--load',('"{0}"' -f $slot))}
    $script:proc=Start-Process -FilePath (Join-Path $isolatedClient 'MeitouClient.exe') -ArgumentList $arg -WorkingDirectory $profile -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    try{$script:proc.PriorityClass='BelowNormal'}catch{}
    $deadline=[DateTime]::UtcNow.AddSeconds(115)
    while(!(Log 'no-gpu\s+world ready')){
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "World not ready in $name"}
        Start-Sleep -Milliseconds 250
    }
    if(!(Log '1 enabled, 1 loaded, 0 problems')){throw 'Unexpected resolved mods.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $io=$script:tcp.GetStream();$io.ReadTimeout=22000
    $script:writer=[IO.StreamWriter]::new($io);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($io)
    $null=Ask 'speed 0'
}
function Ask([string]$cmd) {
    $id="freight-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do {
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No response: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$utf)
        $response=$line|ConvertFrom-Json
    }until($response.id -eq $id)
    return $response
}
function Req([string]$cmd){$r=Ask $cmd;if(!$r.ok){throw "Control rejected: $cmd"};return $r}
function Log([string]$pattern){Select-String -LiteralPath $script:out -Pattern $pattern -Quiet}
function End {
    try{$null=Ask 'quit'}catch{if(!$script:proc.HasExited){throw}}
    if(!$script:proc.WaitForExit(20000) -or $script:proc.ExitCode -ne 0){throw 'Client exit failed.'}
    $script:tcp.Dispose();$script:tcp=$null;$script:proc=$null
}
function Advance([int]$ticks){$null=Req "step $ticks";Start-Sleep -Milliseconds 190}
function Checkpoint([string]$label){
    $prior=if(Test-Path -LiteralPath $save){(Get-FileHash -LiteralPath $save).Hash}else{''}
    $null=Req "quicksave $slotName"
    $until=[DateTime]::UtcNow.AddSeconds(36)
    do{
        Start-Sleep -Milliseconds 350
        $after=if(Test-Path -LiteralPath $save){(Get-FileHash -LiteralPath $save).Hash}else{''}
        if($after -and $after -cne $prior) {
            Start-Sleep -Milliseconds 650
            if((Get-FileHash -LiteralPath $save).Hash -cne $after){continue}
            "$label $after"|Add-Content -LiteralPath (Join-Path $run 'checkpoint-hashes.txt')
            return $after
        }
    }while([DateTime]::UtcNow -lt $until)
    throw "Not saved: $label"
}
function Witness {
    foreach($row in @(Select-String -LiteralPath $script:out -Pattern 'FREIGHT052_NATIVE (\{.+\})')){
        $row.Matches[0].Groups[1].Value|ConvertFrom-Json
    }
}
function Good($r,[int]$cargo,[int]$stock){
 return $null -ne $r.cargo -and $r.cargo -eq $cargo -and $null -ne $r.targetStock -and
     $r.targetStock -eq $stock -and $null -ne $r.decoyStock -and $r.decoyStock -eq $seed.decoy -and
     $null -ne $r.wallet -and $r.wallet -eq $seed.wallet -and $r.playerCats -eq $seed.playerCats -and
     $r.carrier -ceq $seed.carrier -and $r.target -ceq $seed.depotId
}
function Warm($need){
    for($i=0;$i -lt 140;$i++){
        if(Log 'unexpected native transfer|native cargo differs|live cargo differs|warehouse balance differs'){throw 'Native guard stopped the fixture.'}
        $rows=@(Witness)
        if(& $need $rows){return}
        Advance 45
    }
    throw "Witness did not meet bounded physical criteria; inspect $script:out"
}
try{
    if($CityFixture -eq 'ShoBattai'){
        Start-Stage seed -Fresh
    }else{
        Start-Stage bootstrap -Fresh
        $tp=Ask 'tp Admag';if(!$tp.ok){$tp=Ask 'tp Адмаг'};if(!$tp.ok){$null=Req 'tp -89232 15330'}
        $null=Req 'camera focus -89232 15330'
        function Assert-AdmagPlayer {
            $w=Req 'observe --radius 100'
            $here=$w.data.squad[0].position
            if($here.Count -ne 3 -or [Math]::Pow($here[0]+89232,2)+[Math]::Pow($here[2]-15330,2) -gt 1000*1000){
                throw 'Admag was not the actual player position; no freight fixture armed.'
            }
        }
        # Teleport acknowledgement is an enqueue, not proof the published frame or save moved.
        Advance 120
        Assert-AdmagPlayer
        $null=Checkpoint 'bootstrap';End
        # Initial simulation footprint follows the save position on a fresh process.
        Start-Stage seed
        Assert-AdmagPlayer
    }
    # Allow async terrain/navigation and population streaming independently of manual tick steps.
    $null=Req 'speed 1'; Start-Sleep -Seconds 10; $null=Req 'speed 0'
    $line=$null
    for($i=0;$i -lt 95 -and !$line;$i++){
        if(Log 'FREIGHT052_SEED_FAIL'){throw 'Could not produce fixture.'}
        $line=Select-String -LiteralPath $script:out -Pattern 'FREIGHT052_SEED (\{.+\})'|Select-Object -Last 1
        if(!$line){Advance 100}
    }
    if(!$line){throw 'No eligible carrier/source/warehouse in this run; inspect separately labeled seed diagnostics.'}
    $seed=$line.Matches[0].Groups[1].Value|ConvertFrom-Json
    if($seed.sourceBefore-$seed.sourceAfter -ne $seed.units -or $seed.distance -lt 420 -or $seed.distance -gt 1750){throw 'Seed protocol wrong.'}

    if($QaBirthCourier){
        $pre=@(Select-String -LiteralPath $script:out -Pattern 'FREIGHT052_QA_BIRTH (\{.+\})')
        $live=@(Select-String -LiteralPath $script:out -Pattern 'FREIGHT052_QA_BIRTH_WITNESS (\{.+\})')
        $moved=@(Select-String -LiteralPath $script:out -Pattern 'FREIGHT052_QA_BIRTH_CARGO (\{.+\})')
        if($pre.Count -ne 1 -or $live.Count -ne 1 -or $moved.Count -ne 1){
            throw 'Need exactly one independent QA birth, native actor witness, and conserved source transfer.'
        }
        $b=$pre[0].Matches[0].Groups[1].Value|ConvertFrom-Json
        $c=$live[0].Matches[0].Groups[1].Value|ConvertFrom-Json
        $x=$moved[0].Matches[0].Groups[1].Value|ConvertFrom-Json
        if(!$seed.qaBirth -or !$b.qaPrepared -or $b.naturalEmergence -ne $false -or
           $b.platoon -ne $seed.platoon -or $b.faction -ne $seed.faction -or $b.town -ne $seed.townSite -or
           $b.configuredMoney -ne 0 -or $b.configuredMaxMembers -ne 1 -or $b.stockBefore -ne $b.stockAfter -or
           $b.sellerBefore -ne $b.sellerAfter -or $b.playerBefore -ne $b.playerAfter -or
           !$c.qaPrepared -or $b.tick -ge $c.tick -or $c.platoon -ne $seed.platoon -or $c.stable -cne $seed.carrier -or
           $c.members -ne 1 -or $c.selectedCargoBefore -ne 0 -or $c.carrierMoney -ne 0 -or $c.selectedSku -cne $seed.item -or
           !$x.qaPrepared -or !$x.nativeTransfer -or $x.purchase -ne $false -or $x.tick -lt $c.tick -or
           $x.platoon -ne $seed.platoon -or $x.stable -cne $seed.carrier -or $x.sku -cne $seed.item -or
           $x.source -cne $seed.source -or $x.sourceBefore -ne $seed.sourceBefore -or $x.sourceAfter -ne $seed.sourceAfter -or
           $x.carrierBefore -ne 0 -or $x.carrierAfter -ne $seed.units -or
           $x.sellerBefore -ne $x.sellerAfter -or $x.carrierWalletBefore -ne 0 -or $x.carrierWalletAfter -ne 0 -or
           $x.playerBefore -ne $x.playerAfter){
            throw 'QA birth/source/cargo/money evidence diverged. Do not save this fixture.'
        }
    } elseif($seed.qaBirth) { throw 'Natural fixture unexpectedly produced a QA-born actor.' }

    $seedHash=Checkpoint 'seed'
    End
    $mod=Join-Path $game 'mods\LEBFreight052Only'
    $plan=[ordered]@{
        SaveFolder=$slot;SeedSaveSha256=$seedHash;Carrier=([UInt64]::Parse($seed.carrier));Faction=$seed.faction;
        DepotId=$seed.depotId;DepotRecord=$seed.depotRecord;TownSite=$seed.townSite;Item=$seed.item;
        Units=$seed.units;X=$seed.x;Y=$seed.y;Z=$seed.z;Batch=1
    }
    [IO.File]::WriteAllText((Join-Path $mod 'freight052.json'),($plan|ConvertTo-Json -Compress),$utf)
    $obs=[ordered]@{SaveFolder=$slot;Carrier=([UInt64]::Parse($seed.carrier));Faction=$seed.faction;Item=$seed.item;DepotId=$seed.depotId;DecoyDepotId=$seed.decoyDepotId}
    [IO.File]::WriteAllText((Join-Path $mod 'freight052-observe.json'),($obs|ConvertTo-Json -Compress),$utf)

    Start-Stage outbound
    Warm {
        param($rows)
        if(Log 'cumulative=1/2'){throw 'Missed pre-delivery slot.'}
        if(!(Log 'dispatched carrier=')){return $false}
        $base=@($rows|Where-Object { (Good $_ 2 $seed.target) -and $null -ne $_.realX })
        if($base.Count -lt 2){return $false}
        $a=$base[0];$b=$base[-1]
        $moved=[Math]::Pow($a.realX-$b.realX,2)+[Math]::Pow($a.realZ-$b.realZ,2)
        $away=[Math]::Pow($b.realX-$seed.x,2)+[Math]::Pow($b.realZ-$seed.z,2)
        return $moved -gt 25*25 -and $away -gt 60*60
    }
    $null=Checkpoint 'in-transit';End

    Start-Stage cold-partial
    if(!(Log 'resumed 0/2')){throw 'No cold resumed dispatch receipt.'}
    Warm {
        param($rows)
        if(Log 'dispatched carrier=|cumulative=2/2'){throw 'Replay or partial window missed.'}
        return (Log 'cumulative=1/2') -and @($rows|Where-Object{Good $_ 1 ($seed.target+1)}).Count -gt 0
    }
    $null=Checkpoint 'after-one-unload';End

    Start-Stage cold-finish
    if(!(Log 'resumed 1/2')){throw 'No cold partial receipt.'}
    Warm {
        param($rows)
        if(Log 'dispatched carrier=|cumulative=1/2'){throw 'Unexpected replay.'}
        return (Log 'cumulative=2/2') -and @($rows|Where-Object{Good $_ 0 ($seed.target+2)}).Count -gt 0
    }
    $null=Checkpoint 'delivered';End

    Start-Stage cold-replay
    if(!(Log 'already delivered 2; no replay')){throw 'No completed saved receipt.'}
    for($i=0;$i -lt 8;$i++){Advance 75}
    $r=@(Witness|Where-Object{Good $_ 0 ($seed.target+2)})|Select-Object -Last 1
    if(!$r -or (Log 'dispatched carrier=|cumulative=')){throw 'Replay changed state or final state unverifiable.'}
    End
    $kind=if($QaBirthCourier){'test-prepared native crew; not autonomous birth or procurement'}else{'natural existing crew; test-prepared cargo'}
    "PASS LEB052 native freight ($kind): in-transit and partial cold continuation; cargo 2->1->0; stock $($seed.target)->$($seed.target+1)->$($seed.target+2); both wallets and decoy unchanged; no replay. $run"
}
finally{
    if($script:tcp){$script:tcp.Dispose()}
    if($script:proc -and !$script:proc.HasExited){Stop-Process -Id $script:proc.Id}
    $env:LEB052_FREIGHT_STAGE=''
    $env:LEB052_FREIGHT_CITY=''
    $env:LEB052_FREIGHT_QA_BIRTH=''
}
