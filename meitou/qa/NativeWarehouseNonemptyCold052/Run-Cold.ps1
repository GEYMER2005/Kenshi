[CmdletBinding()]param([string]$WarmReceipt,[string]$ReviewedWarmReceiptSha,[switch]$VerifyOnly,[switch]$LaunchApproved,[ValidateRange(35000,49000)][int]$Port=38488)
$ErrorActionPreference='Stop'
if($VerifyOnly -eq $LaunchApproved){throw 'Exactly one VerifyOnly or LaunchApproved required'}
. (Join-Path $PSScriptRoot 'ColdDriver.ps1')
$lab='D:\Kenshi-LEB-Test';$package=Join-Path $lab 'WarehouseProductCold052-Package-20261230-030747513'
$pkgSha='D44026645E02D02219A672F359BB8F4CF89E8F9976299895B79599896303FEAC'
$enc=[Text.UTF8Encoding]::new($false)
function Hash([string]$path,[string]$want){$null=Assert-PlainDPath $path;if($want -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath $path).Hash -cne $want){throw "Exact lab bytes refused: $path"}}
Hash (Join-Path $package 'PINS.json') $pkgSha
$null=& (Join-Path $PSScriptRoot 'Build-ObserverPackage.ps1') -Output $package -VerifyOnly
$pins=Get-Content -LiteralPath (Join-Path $package 'PINS.json') -Raw|ConvertFrom-Json -AsHashtable
$fp=Get-Content -LiteralPath (Assert-PlainDPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
$sdk=Join-Path $lab 'client\0.52.0';$base=Join-Path $lab 'game'
Hash (Join-Path $sdk 'Meitou.Simulation.dll') '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
Hash (Join-Path $sdk 'MeitouClient.exe') $fp.testClient
Hash (Join-Path $base 'kenshi_x64.exe') $fp.steamExecutable
Hash (Join-Path $base 'data\gamedata.base') $fp.steamGameData
if(!$WarmReceipt){
    if(!$VerifyOnly){throw 'No authentic required nonempty warm receipt; no process or staging'}
    'VERIFIED exact cold-only packet and stock .52; BLOCKED pending authentic warm product custody Save As. No staging, lease, or process.';return
}
Hash $WarmReceipt $ReviewedWarmReceiptSha
$receipt=Get-Content -LiteralPath $WarmReceipt -Raw|ConvertFrom-Json
$warmRun=Split-Path -Parent (Assert-PlainDPath $WarmReceipt)
if((Split-Path -Parent $warmRun) -ine $lab -or (Split-Path -Leaf $warmRun) -cnotmatch '^WarehouseProductCustody052-Paired-[0-9]{8}-[0-9]{9}-active-two$' -or
   (Split-Path -Leaf $WarmReceipt) -cne 'WAREHOUSE-PRODUCT-SAVE-CUT.json' -or !$receipt.cleanExit -or $receipt.exitCode -ne 0 -or
   !$receipt.saveCompleted -or !$receipt.warmReceipt.pass -or $receipt.witness.Units -ne 1 -or
   $receipt.slot -ine (Join-Path $warmRun 'profile\save\Bridge-QA-WarehouseProduct052')){throw 'Wrong authentic reviewed warm cut'}
$log=Join-Path $warmRun 'stdout.txt';Hash $log $receipt.stdoutSha
$lines=Get-Content -LiteralPath $log
$nativeProof=Confirm-WarehouseCustodyEdges052 -Lines $lines -RouteTick $receipt.warmReceipt.routeCut -FinalTick $receipt.finalTick
# This validates the *earlier* custody event cut before the native save marker,
# never substitutes for the independent warm clean-exit receipt.
$marker=@($lines|Where-Object {$_ -cmatch 'WAREHOUSE_COLD052 WARM '})
if(!$nativeProof.pass -or $marker.Count -ne 1 -or $marker[0] -cnotmatch 'WAREHOUSE_COLD052 WARM (?<json>\{.*\})\s*$'){throw 'Missing authentic native warm marker'}
$witness=$Matches.json|ConvertFrom-Json
$put=@(Read-WarehouseCustody052 $lines|Where-Object Kind -CEQ PUT)
if($put.Count -ne 1 -or !(Test-ExactProductWitness $witness $put[0].D $receipt.witness.Generation) -or
   ($witness|ConvertTo-Json -Compress -Depth 20) -cne ($receipt.witness|ConvertTo-Json -Compress -Depth 20) -or
   @($lines|Where-Object {$_ -match 'save\s+.*Bridge-QA-WarehouseProduct052: captured .* written in'}).Count -ne 1){throw 'Warm save evidence mismatch'}
$sourceFoot=Get-WarehouseTreeSeal $receipt.slot
if($sourceFoot.seal -cne $receipt.treeSeal -or $sourceFoot.quick -cne $receipt.quickSha){throw 'Warm save source bytes changed'}
if($VerifyOnly){'VERIFIED authentic reviewed warm custody log and native complete Save As tree; no staging, lease, or process.';return}

. (Join-Path $PSScriptRoot '..\Shared052\DLabSlot.ps1')
$lease=$null;$script:owned=$null;$script:tcp=$null;$script:seq=0;$run=$null;$exe=$null
$keys='MEITOU_DATA_DIR','KENSHI_PATH','MEITOU_LOG_NAME','LEB052_WAREHOUSE_PRODUCT_COLD';$old=@{};foreach($k in $keys){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
try{
    $lease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $lease
    $run=Join-Path $lab ('WarehouseProductCold052-Run-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin cold stage'}
    $profile=Join-Path $run 'profile';$game=Join-Path $run 'game';$client=Join-Path $run 'client';$mods=Join-Path $game 'mods'
    $null=New-Item -ItemType Directory -Path $profile,$client,$mods
    foreach($asset in 'data','locale'){
        $src=Assert-PlainDPath (Join-Path $base $asset)
        $j=New-Item -ItemType Junction -Path (Join-Path $game $asset) -Target $src
        if($j.LinkType -cne 'Junction' -or $j.ResolveLinkTarget($false).FullName -ine $src){throw 'Wrong D asset junction'}
    }
    foreach($name in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        $src=Join-Path $base $name;if(Test-Path -LiteralPath $src -PathType Leaf){Copy-Item -LiteralPath (Assert-PlainDPath $src) -Destination $game}
    }
    & robocopy.exe $sdk $client /E /R:0 /W:0 /MT:1 /XJ /NFL /NDL /NJH /NJS /NP|Out-Null
    if($LASTEXITCODE -ge 8){throw 'Independent D stock client copy failed'}
    $exe=Join-Path $client 'MeitouClient.exe'
    Hash $exe $fp.testClient;Hash (Join-Path $client 'Meitou.Simulation.dll') '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
    foreach($key in $pins.Keys){$dst=Join-Path $mods $key;$null=New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force;Copy-Item -LiteralPath (Join-Path $package $key) -Destination $dst;Hash $dst $pins[$key]}
    $cfg=Join-Path $run 'cold.mods.cfg';[IO.File]::WriteAllLines($cfg,[string[]]@('LEBWarehousePorter052QA.mod','LEBWarehousePorterStart052QA.mod','LEBWarehouseProductCold052QA.mod'),$enc)
    $copy=Copy-WarehouseProductColdSlot -WarmCut $receipt -ColdProfile $profile -AssertWarmCleanExit {Assert-LEB052DLabIdle $lease;[bool]($receipt.cleanExit -and $receipt.exitCode -eq 0)} -LaunchApproved
    if($copy.tree.seal -cne $sourceFoot.seal){throw 'Copy tree changed before start'}
    $dataKeys=@($pins.Keys|Where-Object {$_ -cnotlike 'LEBWarehouseProductCold052QA\*'}|Sort-Object)
    @{Warm=$witness;TreeSeal=$copy.tree.seal;QuickSha=$copy.tree.quick;DataFiles=$dataKeys;DataShas=@($dataKeys|ForEach-Object {$pins[$_]})}|ConvertTo-Json -Depth 20|Set-Content -LiteralPath (Join-Path $run 'COLD-WITNESS.json') -Encoding utf8NoBOM
    $log=Join-Path $run 'stdout.txt'
    function Listen {@(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)}
    function AssertOwnedLease {
        if(!$lease -or !$LaunchApproved -or $VerifyOnly){throw 'No authorized D lease'}
        if($script:owned -and !$script:owned.HasExited -and $script:owned.MainModule.FileName -ine $exe){throw 'Wrong owned executable'}
    }
    function StartCold([string]$slot){
        AssertOwnedLease;Assert-LEB052DLabIdle $lease
        if(@(Listen).Count -or $slot -cne $copy.coldSlot){throw 'Wrong cold socket/slot'}
        $env:MEITOU_DATA_DIR=$profile;$env:KENSHI_PATH=$game;$env:MEITOU_LOG_NAME='warehouse-product-cold052.log';$env:LEB052_WAREHOUSE_PRODUCT_COLD='READONLY-AUTHENTIC-PRODUCT'
        $argv=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $cfg),'--load',('"{0}"' -f $slot),'--quit-after','900')
        $script:owned=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $argv -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError (Join-Path $run 'stderr.txt') -PassThru
        $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
        $allowed=[long]$script:owned.ProcessorAffinity;$mask=[long]0
        for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$mask) -lt 2;$i++){$bit=[long]1 -shl $i;if($bit -band $allowed){$mask=$mask -bor $bit}}
        if(!$mask){throw 'No CPU mask'};$script:owned.ProcessorAffinity=[IntPtr]$mask
        if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $mask){throw 'Cold process limits not confirmed'}
        $until=[DateTime]::UtcNow.AddSeconds(360)
        do{
            if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Bounded native cold boot failed'}
            Start-Sleep -Milliseconds 500;$ports=@(Listen)
        }until($ports.Count -and (Select-String -LiteralPath $log -Pattern '3 enabled, 3 loaded, 0 problems') -and (Select-String -LiteralPath $log -Pattern '1 code mod\(s\) enabled'))
        if(@($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){throw 'Cold socket owner mismatch'}
        $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port);$stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
        $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
    }
    function Ask([ValidatePattern('^(speed 0|step 15|step 150|quit)$')][string]$cmd){
        AssertOwnedLease;if(!$script:tcp){throw 'No owned socket'}
        $id='warehouse-cold-'+(++$script:seq);$script:writer.WriteLine("$id $cmd")
        for($i=0;$i -lt 256;$i++){
            $line=$script:reader.ReadLine();if(!$line){throw 'No native reply'}
            [IO.File]::AppendAllText((Join-Path $run 'control.jsonl'),$line+[Environment]::NewLine,$enc);$j=$line|ConvertFrom-Json
            if($j.id -ceq $id){if(!$j.ok){throw "Native command refused $cmd"};return $j.data}
        }
        throw 'Cold native reply limit'
    }
    $result=Invoke-WarehouseProductColdRead -Copy $copy -ColdLog $log -AssertLease {AssertOwnedLease} -StartColdReadOnly {param($slot) StartCold $slot} -Ask {param($cmd) Ask $cmd} -AssertColdCleanExit {$script:owned.WaitForExit(60000) -and $script:owned.ExitCode -eq 0} -LaunchApproved
    $result|ConvertTo-Json -Depth 12|Set-Content -LiteralPath (Join-Path $run 'RESULT.json') -Encoding utf8NoBOM
    $result
}catch{
    if($run -and (Test-Path -LiteralPath $run)){@{pass=$false;error=$_.Exception.Message;boundedNegative=$true}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $run 'RESULT.json') -Encoding utf8NoBOM}
    throw
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($lease){Stop-LEB052OwnedDChild $lease $script:owned $exe}}
    finally{foreach($key in $keys){[Environment]::SetEnvironmentVariable($key,$old[$key])};if($lease){Exit-LEB052DLabSlot $lease $script:owned}}
}
