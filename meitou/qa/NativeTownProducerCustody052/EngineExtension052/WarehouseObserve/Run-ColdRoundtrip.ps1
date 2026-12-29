[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package,[switch]$VerifyOnly,[switch]$LaunchApproved,
      [ValidateRange(35000,49000)][int]$Port=38466,[ValidateRange(3,18)][int]$WallMinutes=12)
$ErrorActionPreference='Stop'
if($VerifyOnly -eq $LaunchApproved){throw 'Choose exactly one of VerifyOnly or LaunchApproved.'}

$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$fixture='LEBDryWarehouse052QA';$mod='LEBDryWarehouseObserve052QA'
$baseline='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
$enc=[Text.UTF8Encoding]::new($false)
$script:owned=$null;$script:tcp=$null;$script:stdout=$null;$script:seq=0;$lease=$null;$stage=$null
function Plain([string]$p){$f=Get-Item -LiteralPath $p -Force;if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA input: $p"};$f}
function Confined([string]$p){
    $p=[IO.Path]::GetFullPath($p)
    if(!$p.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only independent physical D lab inputs are permitted.'}
    $f=Plain $p; while($p -ine $lab){$null=Plain $p;$p=Split-Path -Parent $p};$null=Plain $lab;$f.FullName
}
function Hash([string]$path,[string]$want){
    if($want -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath (Plain $path).FullName).Hash -cne $want){throw "Exact D QA hash mismatch: $path"}
}
function Entries([string]$where,[string[]]$expected){
    $ls=@(Get-ChildItem -LiteralPath (Confined $where) -Force)
    if($ls.Count -ne $expected.Count -or @($ls|Where-Object {$_.Name -cnotin $expected -or $_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){
        throw "Unexpected QA package entries in $where"
    }
}
function Stage([bool]$cold=$false) {
    $pkg=Confined $Package
    if((Split-Path -Parent $pkg) -ine $lab -or (Split-Path -Leaf $pkg) -cnotmatch '^DryWarehouse052-Observer-[0-9]{8}-[0-9]{9}$'){throw 'Exact isolated D two-mod package required.'}
    $dataAt=Join-Path $pkg $fixture;$codeAt=Join-Path $pkg $mod
    Entries $pkg @($fixture,$mod,"OBSERVER-PINS.json")
    Entries $dataAt @("$fixture.mod",'leveldata');Entries (Join-Path $dataAt 'leveldata') @('leveldata.level','zone.44.11.zone')
    Entries $codeAt @("$mod.mod",'meitou.json','LebDryWarehouseObserve052.dll')
    $pins=@{
        "$fixture\$fixture.mod"='96038120A9AD3E7946486292842377BF19BC8715031642C44CC95249EBA53C54'
        "$fixture\leveldata\leveldata.level"='7EF192EA09A957018B5148846FBC029F46660C80899031474AA80D98A1D05349'
        "$fixture\leveldata\zone.44.11.zone"='9DCC3E00619429314BE2B4204CE800C96793B126E83817288E17669B26AD2180'
        "$mod\$mod.mod"='F913572728652C78FAF181A9B7805A1AC93F8D2CD49A11F9E1063B287D1C86DF'
        "$mod\meitou.json"='480E716D3C31C15F369DDE95EB16B628C3C13C371C39890DE4BA98952465DDA6'
        "$mod\LebDryWarehouseObserve052.dll"='FDE87EFBA7F41A570294E4C6A2515ACF43378D44D71D0E6BA11A07DA4B73885C'
    }
    foreach($key in $pins.Keys){Hash (Confined (Join-Path $pkg $key)) $pins[$key]}
    Hash (Confined (Join-Path $pkg "OBSERVER-PINS.json")) "8BA82BB7C771D47A9EBB592744FA7462EC40F7A884B2BD56A37D9FB81AE3BEE1"
    $fp=Get-Content -LiteralPath (Confined (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
    $null=Confined $sourceGame;$null=Confined $sourceClient
    Hash (Confined (Join-Path $sourceGame 'data\gamedata.base')) $fp.steamGameData
    Hash (Confined (Join-Path $sourceGame 'kenshi_x64.exe')) $fp.steamExecutable
    Hash (Confined (Join-Path $sourceClient 'MeitouClient.exe')) $fp.testClient
    Hash (Confined (Join-Path $sourceClient 'Meitou.Simulation.dll')) $baseline
    if($VerifyOnly){return [pscustomobject]@{Verified=$pkg;NoProcess=$true}}
    $run=Join-Path $lab ($(if($cold){"DryWarehouse052-Cold-"}else{"DryWarehouse052-Register-"})+(Get-Date -Format yyyyMMdd-HHmmssfff))
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin D workshop observer run.'}
    $game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$client=Join-Path $run 'client'
    $mods=Join-Path $game 'mods'
    $null=New-Item -ItemType Directory -Path (Join-Path $mods "$fixture\leveldata"),(Join-Path $mods $mod),$profile,$client
    foreach($asset in 'data','locale'){
        $src=Confined (Join-Path $sourceGame $asset)
        $node=New-Item -ItemType Junction -Path (Join-Path $game $asset) -Target $src
        if($node.LinkType -cne 'Junction' -or (Plain $node.ResolveLinkTarget($false).FullName).FullName -ine $src){throw 'Unexpected shared D asset target.'}
    }
    foreach($name in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        $src=Join-Path $sourceGame $name
        if(Test-Path -LiteralPath $src -PathType Leaf){Copy-Item -LiteralPath (Confined $src) -Destination $game}
    }
    & robocopy.exe $sourceClient $client /E /R:0 /W:0 /MT:1 /XJ /NFL /NDL /NJH /NJS /NP|Out-Null
    if($LASTEXITCODE -ge 8){throw 'Independent D-only client copy failed.'}
    $exe=Join-Path $client 'MeitouClient.exe'
    Hash $exe $fp.testClient;Hash (Join-Path $game 'kenshi_x64.exe') $fp.steamExecutable
    Hash (Join-Path $client 'Meitou.Simulation.dll') $baseline
    foreach($key in $pins.Keys){
        Copy-Item -LiteralPath (Join-Path $pkg $key) -Destination (Join-Path $mods $key)
        Hash (Confined (Join-Path $mods $key)) $pins[$key]
    }
    $cfg=Join-Path $run 'observer.mods.cfg';[IO.File]::WriteAllLines($cfg,[string[]]@("$fixture.mod","$mod.mod"),$enc)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg}
}
$vars='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_DRY_WAREHOUSE','LEB052_DRY_WAREHOUSE_SAVE_SHA'
$old=@{};foreach($k in $vars){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
function Match([string]$pattern){
    if($script:stdout -and (Test-Path -LiteralPath $script:stdout -PathType Leaf)){
        Select-String -LiteralPath $script:stdout -Pattern $pattern|Select-Object -Last 1
    }
}
function Listen {@(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)}
function Start-Stage($item,[bool]$cold=$false){
    if(!$LaunchApproved -or $VerifyOnly -or !$lease){throw 'Launch needs explicit permission and isolated D lease.'}
    Assert-LEB052DLabIdle $lease
    if(@(Listen).Count){throw "D-only port $Port already used."}
    $env:KENSHI_PATH=$item.Game;$env:MEITOU_DATA_DIR=$item.Profile;$env:MEITOU_LOG_NAME='dry-warehouse-observe052.log'
    $env:LEB052_DRY_WAREHOUSE=if($cold){'COLD-EMPTY-READONLY'}else{'REGISTER-EMPTY-GRID-ONLY'};$script:coldPhase=$cold
    $script:stdout=Join-Path $item.Run 'stdout.txt';$err=Join-Path $item.Run 'stderr.txt'
    $script:responses=Join-Path $item.Run 'control.jsonl'
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $item.Config),
          '--quit-after','1250')
    if($cold){$arg+=@('--load',('"{0}"' -f (Join-Path $item.Profile 'save\Bridge-QA-DryWarehouseEmpty052')))}
    else{$arg+=@('--new-game','"LEB QA Dry Warehouse Scout"')}
    $script:owned=Start-Process -FilePath $item.Exe -WorkingDirectory $item.Profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:stdout -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $allowed=[long]$script:owned.ProcessorAffinity;$mask=[long]0
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$mask) -lt 2;$i++){
        $bit=[long]1 -shl $i;if($bit -band $allowed){$mask=$mask -bor $bit}
    }
    if(!$mask){throw 'No CPU mask for test child.'};$script:owned.ProcessorAffinity=[IntPtr]$mask
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $mask){throw 'Test child limits readback failed.'}
    $until=[DateTime]::UtcNow.AddSeconds(360)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Exact isolated native child did not boot.'}
        Start-Sleep -Milliseconds 500;$ports=@(Listen)
    }until($ports.Count -and (Match '2 enabled, 2 loaded, 0 problems') -and (Match '1 code mod\(s\) enabled') -and
            (Match 'mod\s+leb-native-dry-warehouse-052-qa: loaded from LEBDryWarehouseObserve052QA'))
    if(@($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){throw 'Wrong loopback owner.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
}
function Ask([ValidatePattern('^(speed 0|step (?:15|150)|quit|quicksave Bridge-QA-DryWarehouseEmpty052)$')][string]$cmd){
    if(!$LaunchApproved -or $VerifyOnly -or !$lease -or !$script:tcp){throw 'No authorized owned D read-only session.'}
    if($script:coldPhase -and $cmd -like "quicksave*"){throw "Cold is strictly read-only."}
    $id="warehouse-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do {
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No owned native reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$enc);$item=$line|ConvertFrom-Json
    }until($item.id -ceq $id)
    if(!$item.ok){throw "Owned native command refused: $cmd"}
    $item.data
}
function Footprint([string]$slot){
    $slot=Confined $slot
    # Enumerate each immediate directory only after verifying it is plain; never follow reparse nodes.
    $todo=[Collections.Generic.Queue[string]]::new();$todo.Enqueue($slot)
    $files=[Collections.Generic.List[string]]::new()
    while($todo.Count){
        foreach($f in Get-ChildItem -LiteralPath ($todo.Dequeue()) -Force){
            $safe=Confined $f.FullName
            if($f.PSIsContainer){$todo.Enqueue($safe)}else{
                $files.Add(([IO.Path]::GetRelativePath($slot,$safe)+":"+(Get-FileHash -LiteralPath $safe).Hash))
            }
        }
    }
    if(!($files | Where-Object {$_ -like 'quick.save:*'})){throw 'Exact QA quick.save missing.'}
    ($files|Sort-Object) -join [Environment]::NewLine
}
function ColdMarker([string]$name){
    $prefix="WAREHOUSECOLD052 "+$name+" "
    $hits=@(Select-String -LiteralPath $script:stdout -Pattern $prefix)
    if($hits.Count -ne 1){return $null}
    try{$hits[0].Line.Substring($hits[0].Line.IndexOf($prefix)+$prefix.Length)|ConvertFrom-Json}catch{$null}
}
function Test-ColdEvidence($disk,$grid,$end){
    [bool]($disk -and $disk.pass -eq $true -and $disk.storage -ceq '44.11:18205540-LEBDryWarehouse052QA-INGAME' -and
       $disk.owner -ceq '18205532-LEBDryWarehouse052QA.mod' -and $disk.disk.ExactPlacement -eq $true -and $disk.disk.ExactOwner -eq $true -and
       $disk.disk.BuildingState -and $disk.disk.Items -eq 0 -and $disk.disk.InventoryRecords -in @(0,1) -and
       $grid -and $grid.storage -ceq $disk.storage -and $grid.owner -ceq $disk.owner -and $grid.registered -eq $false -and
       $grid.valid -eq $true -and $grid.logicalMachine -ceq ("townwork:"+$grid.storage) -and $grid.units -eq 0 -and $grid.aliases -eq 0 -and
       $end -and $end.Tick -eq $grid.Tick -and $end.Tick -ge $disk.Tick -and $end.pass -eq $true -and
       $end.outcome -ceq 'native-cold-empty-grid-present' -and $end.registered -eq $false)
}function Test-WarehouseEvidence($arm,$grid,$geometry,$terminal,[bool]$registered){
    [bool]($arm -and $arm.registerOnly -eq $false -and $grid -and $geometry -and $terminal -and $terminal.pass -eq $true -and
        $grid.storage -ceq '44.11:18205540-LEBDryWarehouse052QA-INGAME' -and $geometry.storage -ceq $grid.storage -and
        $grid.owner -ceq '18205532-LEBDryWarehouse052QA.mod' -and $grid.gridKind -ceq 'container-fixture' -and
        $grid.fixtureAlias -and $grid.Width -eq 6 -and $grid.Height -eq 3 -and $grid.units -eq 0 -and $grid.serializedUnits -eq 0 -and
        $grid.didRegister -eq $false -and $grid.quarry -eq 0 -and $grid.refinery -eq 0 -and $grid.raw -eq 0 -and
        $geometry.exterior -eq $true -and $geometry.prospectiveContact -eq $true -and $geometry.routeProved -eq $false -and
        $grid.Tick -eq $geometry.Tick -and $geometry.Tick -eq $terminal.Tick -and $terminal.ordersIssued -eq 0 -and
        $terminal.transfers -eq 0 -and $terminal.stockStaged -eq 0 -and $terminal.didRegister -eq $false -and
        !$registered)
}
function Test-RegisteredEvidence($arm,$grid,$geometry,$terminal,$absence,$registered){
    [bool]($arm -and $arm.registerOnly -eq $true -and $grid -and $geometry -and $terminal -and $terminal.pass -eq $true -and
       $terminal.outcome -ceq 'native-explicit-empty-town-machine-registration-only' -and
       @($absence).Count -eq 2 -and $registered -and $absence[0].firstTick -eq $absence[0].Tick -and
       $absence[1].firstTick -eq $absence[0].Tick -and $absence[1].Tick-$absence[0].Tick -ge 30 -and
       @($absence|Where-Object {$_.storage -cne '44.11:18205540-LEBDryWarehouse052QA-INGAME' -or
          $_.owner -cne '18205532-LEBDryWarehouse052QA.mod' -or $_.physicalAliases -ne 0 -or $_.machineAliases -ne 0}).Count -eq 0 -and
       $registered.Tick -eq $absence[1].Tick -and $registered.storage -ceq $absence[1].storage -and
       $registered.kind -ceq 'native-empty-grid-constructor-only' -and $grid.Tick-$registered.Tick -ge 15 -and
       $grid.storage -ceq $registered.storage -and $geometry.storage -ceq $grid.storage -and
       $grid.owner -ceq $absence[1].owner -and $grid.gridKind -ceq 'town-machine' -and
       !$grid.fixtureAlias -and $grid.machineAlias -ceq ("townwork:"+$grid.storage) -and
       $grid.Width -eq 6 -and $grid.Height -eq 3 -and $grid.units -eq 0 -and $grid.serializedUnits -eq 0 -and
       $grid.didRegister -eq $true -and $grid.quarry -eq 0 -and $grid.refinery -eq 0 -and $grid.raw -eq 0 -and
       $geometry.exterior -eq $true -and $geometry.prospectiveContact -eq $true -and $geometry.routeProved -eq $false -and
       $grid.Tick -eq $geometry.Tick -and $geometry.Tick -eq $terminal.Tick -and $terminal.ordersIssued -eq 0 -and
       $terminal.transfers -eq 0 -and $terminal.stockStaged -eq 0 -and $terminal.didRegister -eq $true)
}function Marker([string]$name){
    $hits=@(Select-String -LiteralPath $script:stdout -Pattern ("WAREHOUSE052 "+$name+" "))
    if($hits.Count -ne 1){return $null}
    $json=$hits[0].Line.Substring($hits[0].Line.IndexOf("WAREHOUSE052 "+$name+" ")+("WAREHOUSE052 "+$name+" ").Length)
    try{$json|ConvertFrom-Json}catch{$null}
}try{
    if($LaunchApproved){
        . (Join-Path $PSScriptRoot '..\..\..\Shared052\DLabSlot.ps1')
        $lease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $lease
    }
    $stage=Stage
    if($VerifyOnly){"VERIFIED exact separate two-mod D warehouse package without staging/lease/process: $($stage.Verified)";return}
    Start-Stage $stage
    $null=Ask 'speed 0'
    $step=Ask 'step 15'
    if(!(Match 'WAREHOUSE052 ARMED .*"town":"18205530-LEBDryWarehouse052QA-INGAME"')){throw 'Exact warehouse observer did not arm.'}
    $last=[long]$step.tick
    $wall=[DateTime]::UtcNow.AddMinutes($WallMinutes)
    while([DateTime]::UtcNow -lt $wall -and $last -lt 1950){
        if(Match 'WAREHOUSE052 END '){break}
        $step=Ask 'step 150'
        if([long]$step.tick -le $last -or [long]$step.tick-$last -gt 150){throw 'Lost native tick continuity.'}
        $last=[long]$step.tick
    }
    $arm=Marker 'ARMED';$grid=Marker 'GRID';$geometry=Marker 'GEOMETRY';$terminal=Marker 'END'
    $registered=Marker 'REGISTER'
    $absence=@(Select-String -LiteralPath $script:stdout -Pattern 'WAREHOUSE052 ABSENCE ' | ForEach-Object {
        $_.Line.Substring($_.Line.IndexOf('WAREHOUSE052 ABSENCE ')+('WAREHOUSE052 ABSENCE ').Length)|ConvertFrom-Json
    })
    $warmPass=Test-RegisteredEvidence $arm $grid $geometry $terminal $absence $registered
    if(!$warmPass){$null=Ask 'quit';$null=$script:owned.WaitForExit(60000);throw 'Warm registration receipt refused; save not authorized.'}
    $save=Join-Path $stage.Profile 'save\Bridge-QA-DryWarehouseEmpty052'
    if(Test-Path -LiteralPath $save){throw 'Refuse replacing an existing QA save.'}
    $null=Ask 'quicksave Bridge-QA-DryWarehouseEmpty052'
    $until=[DateTime]::UtcNow.AddSeconds(60)
    while(!(Match 'save\s+.*Bridge-QA-DryWarehouseEmpty052: captured .* written in')){
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'No completed native Save As.'}
        Start-Sleep -Milliseconds 250
    }
    $null=Ask 'quit'
    if(!$script:owned.WaitForExit(60000) -or $script:owned.ExitCode -ne 0){throw 'Warm owned child did not quit cleanly.'}
    if($script:tcp){$script:tcp.Dispose();$script:tcp=$null}
    $before=Footprint $save
    $warmRun=$stage.Run
    $stage=Stage $true
    $coldRoot=Join-Path $stage.Profile 'save'
    $null=New-Item -ItemType Directory -Path $coldRoot
    Copy-Item -LiteralPath (Confined $save) -Destination (Confined $coldRoot) -Recurse
    $coldSlot=Join-Path $coldRoot 'Bridge-QA-DryWarehouseEmpty052'
    if((Footprint $coldSlot) -cne $before){throw 'Copied QA cold slot differs.'}
    $env:LEB052_DRY_WAREHOUSE_SAVE_SHA=(Get-FileHash -LiteralPath (Confined (Join-Path $coldSlot 'quick.save'))).Hash
    Start-Stage $stage $true
    $null=Ask 'speed 0';$step=Ask 'step 15';$last=[long]$step.tick
    $cut=$last;$wall=[DateTime]::UtcNow.AddMinutes($WallMinutes)
    while([DateTime]::UtcNow -lt $wall -and $last-$cut -lt 1950){
        if(Match 'WAREHOUSECOLD052 END '){break}
        $step=Ask 'step 150'
        if([long]$step.tick -le $last -or [long]$step.tick-$last -gt 150){throw 'Cold tick discontinuity.'}
        $last=[long]$step.tick
    }
    $disk=ColdMarker 'DISK';$coldGrid=ColdMarker 'GRID';$coldEnd=ColdMarker 'END'
    $pass=Test-ColdEvidence $disk $coldGrid $coldEnd
    $null=Ask 'quit'
    if(!$script:owned.WaitForExit(60000) -or $script:owned.ExitCode -ne 0){throw 'Cold owned child did not quit cleanly.'}
    if((Footprint $save) -cne $before -or (Footprint $coldSlot) -cne $before){throw 'Native save bytes changed in cold observer.'}
    @{mode='native-empty-grid-cold-readonly';pass=[bool]$pass;warmRun=$warmRun;warmGrid=$grid;warmEnd=$terminal;
        disk=$disk;grid=$coldGrid;terminal=$coldEnd;lastTick=$last;unchangedSlot=$true;registrationCold=$false;transfersIssued=0;npcOrdersIssued=0;saves=1}|
        ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $stage.Run 'WAREHOUSE-COLD-OBSERVATION.json') -Encoding utf8NoBOM
    "WAREHOUSE EMPTY COLD OBSERVATION ONLY: $($stage.Run) | Native cold grid pass=$([bool]$pass)"}finally{
    try{
        try{if($script:tcp){$script:tcp.Dispose()}}finally{if($lease){Stop-LEB052OwnedDChild $lease $script:owned $stage.Exe}}
    }finally{
        try{foreach($k in $old.Keys){if($null -eq $old[$k]){[Environment]::SetEnvironmentVariable($k,[NullString]::Value)}else{[Environment]::SetEnvironmentVariable($k,$old[$k])}}}finally{if($lease){Exit-LEB052DLabSlot $lease $script:owned}}
    }
}
