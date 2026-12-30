# Explicit orchestration seam for the already-owned, paused native QA process.
# No direct process creation here. Caller must be a reviewed independently
# staged D-only runner with exact socket/lease and separately sealed cold observer.
Set-StrictMode -Version Latest
$script:WarehouseProductSlot='Bridge-QA-WarehouseProduct052'
. (Join-Path $PSScriptRoot 'PreSaveEvidence.ps1')
function Assert-PlainDPath([string]$Path,[switch]$AllowMissingLeaf) {
    $root='D:\Kenshi-LEB-Test'; $full=[IO.Path]::GetFullPath($Path)
    if(!$full.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only independent D lab paths'}
    $p=$full
    if($AllowMissingLeaf -and !(Test-Path -LiteralPath $p)){$p=Split-Path -Parent $p}
    while($p){
        $node=Get-Item -LiteralPath $p -Force -ErrorAction Stop
        if($node.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected lab input'}
        if($p -ieq $root){return $full}
        $p=Split-Path -Parent $p
    }
    throw 'Path lacks exact lab ancestry'
}
function Get-WarehouseTreeSeal([string]$Slot) {
    $slot=Assert-PlainDPath $Slot
    $pending=[Collections.Generic.Queue[string]]::new();$pending.Enqueue($slot)
    $map=[Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
    while($pending.Count){
        foreach($f in Get-ChildItem -LiteralPath ($pending.Dequeue()) -Force){
            $safe=Assert-PlainDPath $f.FullName
            if($f.PSIsContainer){$pending.Enqueue($safe)}else{
                $key=[IO.Path]::GetRelativePath($slot,$safe).Replace('\','/')
                if($key -match '[\r\n:]'){throw 'Invalid save member key'}
                $map.Add($key,(Get-FileHash -LiteralPath $safe -Algorithm SHA256).Hash)
            }
        }
    }
    if(!$map.ContainsKey('quick.save') -or $map.Count -lt 2){throw 'No complete native save tree'}
    $body=($map.GetEnumerator()|ForEach-Object {$_.Key+':'+$_.Value}) -join "`n"
    $seal=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($body)))
    [pscustomobject]@{seal=$seal;quick=$map['quick.save'];count=$map.Count;entries=$body}
}
function Test-ExactProductWitness($Witness,$Put,[string]$Generation) {
    if(!$Witness -or $Witness.Generation -cne $Generation -or $Witness.RuntimeNonce -cnotmatch '^[A-F0-9]{32,64}$' -or
       $Witness.Product -cne $Put.product -or $Witness.Units -ne 1 -or $Witness.Digest -cnotmatch '^[A-F0-9]{64}$' -or
       $Witness.X -ne $Put.x -or $Witness.Y -ne $Put.y -or $Witness.Tick -ne $Put.Tick -or
       !$Witness.Site -or $Witness.Site.Owner -cne '18205502-LEBWarehousePorter052QA.mod' -or
       $Witness.Site.Instance -cne '18205514-LEBWarehousePorter052QA-INGAME' -or
       !$Witness.Site.WorldLineage){throw 'Missing exact adjacent native physical variant witness'}
    $true
}
function Invoke-WarehouseProductSaveCut {
    param([Parameter(Mandatory)][string]$WarmProfile,[Parameter(Mandatory)][string]$WarmLog,
         [Parameter(Mandatory)][long]$RouteTick,[Parameter(Mandatory)][long]$FinalTick,
         [Parameter(Mandatory)][string]$Generation,
         [Parameter(Mandatory)][scriptblock]$AssertOwned,[Parameter(Mandatory)][scriptblock]$Ask,
         [Parameter(Mandatory)][scriptblock]$AssertRawAndRoute,
         [ValidateRange(1,90)][int]$SaveSeconds=60,[switch]$VerifyOnly,[switch]$LaunchApproved)
    if($VerifyOnly -eq $LaunchApproved){throw 'Exactly one VerifyOnly or LaunchApproved required'}
    $profile=Assert-PlainDPath $WarmProfile;$log=Assert-PlainDPath $WarmLog
    if((Split-Path -Leaf $profile) -cne 'profile' -or (Split-Path -Leaf (Split-Path -Parent $profile)) -cnotmatch '^WarehouseProductCustody052-Paired-[0-9]{8}-[0-9]{9}-active-two$' -or
       (Split-Path -Parent $log) -ine (Split-Path -Parent $profile) -or (Split-Path -Leaf $log) -cne 'stdout.txt'){throw 'Exact isolated active custody profile/log required'}
    $saveDir=Join-Path $profile 'save';$slot=Join-Path $saveDir $script:WarehouseProductSlot
    if(Test-Path -LiteralPath $saveDir){$null=Assert-PlainDPath $saveDir;if(@(Get-ChildItem -LiteralPath $saveDir -Force).Count){throw 'Nonvirgin warm save tree'}}
    if((Get-Item -LiteralPath $log).Length -gt 33554432){throw 'Oversized native custody log'}
    $lines=Get-Content -LiteralPath $log
    if(@($lines|Where-Object {$_ -cmatch 'WAREHOUSE_COLD052 WARM '}).Count -ne 1){throw 'Missing unique native warm variant marker'}
    $nativeLine=@($lines|Where-Object {$_ -cmatch 'WAREHOUSE_COLD052 WARM '})[0]
    if($nativeLine -cnotmatch 'WAREHOUSE_COLD052 WARM (?<json>\{.*\})\s*$'){throw 'Malformed native warm marker'}
    $NativeWitness=$Matches.json|ConvertFrom-Json
    $receipt=Confirm-WarehouseCustodyEdges052 -Lines $lines -RouteTick $RouteTick -FinalTick $FinalTick
    $put=@(Read-WarehouseCustody052 $lines|Where-Object Kind -CEQ PUT)
    if($put.Count -ne 1 -or !(Test-ExactProductWitness $NativeWitness $put[0].D $Generation)){throw 'Native product cut refused'}
    if($VerifyOnly){return [pscustomobject]@{verified=$true;slot=$slot;noCommand=$true;receipt=$receipt;witness=$NativeWitness}}
    # These are actual owned-host interrogations. No fabricated CleanExit/NoSaves
    # claims are used to authorize the warm command; caller must also prove the
    # raw+route receipt using the original independent native evidence reader.
    & $AssertOwned
    if(!(& $AssertRawAndRoute)){throw 'Missing actual raw and route independent receipt'}
    $paused=& $Ask 'observe --radius 1800'
    if($paused.paused -ne $true -or [long]$paused.tick -ne $FinalTick){throw 'Native adjacent paused terminal lost'}
    $markBefore=@($lines|Where-Object {$_ -match 'save\s+.*Bridge-QA-WarehouseProduct052: captured .* written in'})
    if($markBefore.Count){throw 'Existing save marker'}
    & $AssertOwned
    $null=& $Ask "quicksave $script:WarehouseProductSlot"
    $until=[DateTime]::UtcNow.AddSeconds($SaveSeconds)
    do{
        & $AssertOwned
        $matches=@(Select-String -LiteralPath $log -Pattern 'save\s+.*Bridge-QA-WarehouseProduct052: captured .* written in')
        if($matches.Count -gt 1){throw 'Duplicate native save marker'}
        if($matches.Count -eq 1){break}
        if([DateTime]::UtcNow -gt $until){throw 'Native Save As did not finish'}
        Start-Sleep -Milliseconds 250
    }while($true)
    $last=& $Ask 'observe --radius 1800'
    if($last.paused -ne $true -or [long]$last.tick -ne $FinalTick){throw 'Native clock advanced after custody'}
    if(!(Test-Path -LiteralPath (Join-Path $slot 'quick.save') -PathType Leaf)){throw 'Missing completed save slot'}
    # Caller must native quit and verify clean process exit before archive or cold.
    [pscustomobject]@{slot=$slot;warmReceipt=$receipt;witness=$NativeWitness;finalTick=$FinalTick;saveCompleted=$true}
}
function Copy-WarehouseProductColdSlot {
    param([Parameter(Mandatory)]$WarmCut,[Parameter(Mandatory)][string]$ColdProfile,
          [Parameter(Mandatory)][scriptblock]$AssertWarmCleanExit,[switch]$VerifyOnly,[switch]$LaunchApproved)
    if($VerifyOnly -eq $LaunchApproved){throw 'Exactly one VerifyOnly or LaunchApproved required'}
    if(!$WarmCut.saveCompleted -or !$WarmCut.warmReceipt.pass -or $WarmCut.witness.Units -ne 1){throw 'No real completed warm product cut'}
    $src=Assert-PlainDPath $WarmCut.slot;$dst=Assert-PlainDPath $ColdProfile
    if((Split-Path -Leaf $src) -cne $script:WarehouseProductSlot -or (Split-Path -Leaf $dst) -cne 'profile' -or
       (Split-Path -Leaf (Split-Path -Parent $dst)) -cnotmatch '^WarehouseProductCold052-Run-[0-9]{8}-[0-9]{9}$' -or
       $dst -ieq (Split-Path -Parent (Split-Path -Parent $src))){throw 'Wrong distinct cold test slot'}
    $root=Join-Path $dst 'save';$slot=Join-Path $root $script:WarehouseProductSlot
    if(Test-Path -LiteralPath $root){throw 'Cold save root not virgin'}
    $foot=Get-WarehouseTreeSeal $src
    if($VerifyOnly){return [pscustomobject]@{verified=$true;noCopy=$true;source=$foot;slot=$slot}}
    if(!(& $AssertWarmCleanExit)){throw 'Warm native process did not cleanly exit'}
    $null=New-Item -ItemType Directory -Path $root
    Copy-Item -LiteralPath $src -Destination $root -Recurse
    $copied=Get-WarehouseTreeSeal $slot
    if($copied.entries -cne $foot.entries -or (Get-WarehouseTreeSeal $src).entries -cne $foot.entries){throw 'Native cold copy mismatch'}
    [pscustomobject]@{sourceSlot=$src;coldSlot=$slot;tree=$foot;warmWitness=$WarmCut.witness;coldReadOnly=$true}
}
function Confirm-WarehouseProductCold {
    param([Parameter(Mandatory)]$Copy,[Parameter(Mandatory)]$Disk,[Parameter(Mandatory)]$Cold,
          [Parameter(Mandatory)][scriptblock]$AssertColdCleanExit,[switch]$VerifyOnly,[switch]$LaunchApproved)
    if($VerifyOnly -eq $LaunchApproved){throw 'Exactly one VerifyOnly or LaunchApproved required'}
    $w=$Copy.warmWitness
    if(!$Copy.coldReadOnly -or !$Disk.exact -or !$Disk.nonempty -or $Disk.treeSeal -cne $Copy.tree.seal -or
       $Disk.digest -cne $w.Digest -or $Disk.units -ne 1 -or $Disk.product -cne $w.Product -or $Disk.x -ne $w.X -or $Disk.y -ne $w.Y -or
       !$Cold.pass -or $Cold.generation -ceq $w.Generation -or $Cold.runtimeNonce -ceq $w.RuntimeNonce -or
       $Cold.digest -cne $w.Digest -or $Cold.units -ne 1 -or $Cold.product -cne $w.Product -or $Cold.x -ne $w.X -or $Cold.y -ne $w.Y -or
       $Cold.aliases -ne 0 -or $Cold.sourceCount -ne 0 -or $Cold.bagUnits -ne 0 -or $Cold.emptyBootstrap -ne $false -or $Cold.transfers -ne 0 -or $Cold.saves -ne 0){throw 'Cold native nonempty receipt refused'}
    if((Get-WarehouseTreeSeal $Copy.sourceSlot).entries -cne $Copy.tree.entries -or (Get-WarehouseTreeSeal $Copy.coldSlot).entries -cne $Copy.tree.entries){throw 'Native slot bytes changed'}
    if(!$VerifyOnly -and !(& $AssertColdCleanExit)){throw 'Cold native process not cleanly exited'}
    [pscustomobject]@{pass=$true;mode='nonempty-warehouse-native-cold';verifyOnly=[bool]$VerifyOnly;treeSeal=$Copy.tree.seal;product=$w.Product;units=1;digest=$w.Digest}
}

function Invoke-WarehouseProductColdRead {
    param([Parameter(Mandatory)]$Copy,[Parameter(Mandatory)][string]$ColdLog,
          [Parameter(Mandatory)][scriptblock]$AssertLease,[Parameter(Mandatory)][scriptblock]$StartColdReadOnly,
          [Parameter(Mandatory)][scriptblock]$Ask,[Parameter(Mandatory)][scriptblock]$AssertColdCleanExit,
          [ValidateRange(1,360)][int]$WallSeconds=180,[switch]$VerifyOnly,[switch]$LaunchApproved)
    if($VerifyOnly -eq $LaunchApproved){throw 'Exactly one VerifyOnly or LaunchApproved required'}
    if(!$Copy.coldReadOnly -or !$Copy.warmWitness -or $Copy.warmWitness.Units -ne 1 -or
       (Get-WarehouseTreeSeal $Copy.sourceSlot).entries -cne $Copy.tree.entries -or
       (Get-WarehouseTreeSeal $Copy.coldSlot).entries -cne $Copy.tree.entries){throw 'Missing exact sealed authentic cold copy'}
    $run=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent (Assert-PlainDPath $Copy.coldSlot)))
    $log=Assert-PlainDPath $ColdLog -AllowMissingLeaf
    if((Split-Path -Parent $log) -ine $run -or (Split-Path -Leaf $log) -cne 'stdout.txt'){throw 'Cold log not owned by exact cold run'}
    if($VerifyOnly){return [pscustomobject]@{verified=$true;noStart=$true;slot=$Copy.coldSlot}}
    & $AssertLease
    # This callback is the reviewed D-only native host launch, not an
    # arbitrary process request. It must load stock .52 + data + ONLY the
    # read-only cold observer under the existing exact D mutex/socket/CPU guard.
    & $StartColdReadOnly $Copy.coldSlot
    & $AssertLease
    $null=& $Ask 'speed 0';$step=& $Ask 'step 15';$last=[long]$step.tick;$first=$last
    $deadline=[DateTime]::UtcNow.AddSeconds($WallSeconds)
    while($true){
        & $AssertLease
        if(!(Test-Path -LiteralPath $log -PathType Leaf)){throw 'Missing cold native stdout'}
        $null=Assert-PlainDPath $log
        if((Get-Item -LiteralPath $log).Length -gt 33554432){throw 'Oversized cold log'}
        $lines=Get-Content -LiteralPath $log
        if(@($lines|Where-Object {$_ -cmatch 'WAREHOUSE_COLD052 REFUSED '}).Count){throw 'Native cold observer refused initialization'}
        $ends=@($lines|Where-Object {$_ -cmatch 'WAREHOUSE_COLD052 END '})
        if($ends.Count){
            if($ends.Count -ne 1 -or $ends[0] -cnotmatch 'WAREHOUSE_COLD052 END (?<json>\{.*\})\s*$'){throw 'Bad terminal marker'}
            $end=$Matches.json|ConvertFrom-Json
            $disks=@($lines|Where-Object {$_ -cmatch 'WAREHOUSE_COLD052 DISK '})
            if($disks.Count -ne 1 -or $disks[0] -cnotmatch 'WAREHOUSE_COLD052 DISK (?<json>\{.*\})\s*$'){throw 'Bad disk marker'}
            $disk=$Matches.json|ConvertFrom-Json
            if($end.Tick -gt $last -or $disk.Tick -gt $end.Tick){throw 'Cold marker outside native tick cut'}
            $null=& $Ask 'quit'
            if(!(& $AssertColdCleanExit)){throw 'Cold native quit not clean'}
            return Confirm-WarehouseProductCold -Copy $Copy -Disk $disk -Cold $end -AssertColdCleanExit $AssertColdCleanExit -LaunchApproved
        }
        if($last-$first -ge 1950 -or [DateTime]::UtcNow -gt $deadline){throw 'Bounded cold native result absent'}
        $next=& $Ask 'step 150'
        if([long]$next.tick -le $last -or [long]$next.tick-$last -gt 150){throw 'Cold native clock discontinuity'}
        $last=[long]$next.tick
    }
}

function Complete-WarehouseProductWarmCut {
    param([Parameter(Mandatory)]$Cut,[Parameter(Mandatory)][string]$WarmLog,
         [Parameter(Mandatory)][scriptblock]$AssertOwned,[Parameter(Mandatory)][scriptblock]$Ask,
         [Parameter(Mandatory)][scriptblock]$AssertCleanExit,[switch]$LaunchApproved)
    if(!$LaunchApproved -or !$Cut.saveCompleted -or !$Cut.warmReceipt.pass -or $Cut.witness.Units -ne 1){throw 'No authorized completed authentic warm save'}
    $log=Assert-PlainDPath $WarmLog;$run=Split-Path -Parent $log
    if($Cut.slot -ine (Join-Path $run 'profile\save\Bridge-QA-WarehouseProduct052') -or
       (Split-Path -Leaf $run) -cnotmatch '^WarehouseProductCustody052-Paired-[0-9]{8}-[0-9]{9}-active-two$'){throw 'Wrong warm run scope'}
    $out=Join-Path $run 'WAREHOUSE-PRODUCT-SAVE-CUT.json'
    if(Test-Path -LiteralPath $out){throw 'Refuse replacing warm receipt'}
    & $AssertOwned
    $null=& $Ask 'quit'
    if(!(& $AssertCleanExit)){throw 'Warm native process did not cleanly exit'}
    $tree=Get-WarehouseTreeSeal $Cut.slot
    $receipt=[ordered]@{saveCompleted=$true;cleanExit=$true;exitCode=0;slot=$Cut.slot;warmReceipt=$Cut.warmReceipt;
        witness=$Cut.witness;finalTick=$Cut.finalTick;treeSeal=$tree.seal;quickSha=$tree.quick;stdoutSha=(Get-FileHash -LiteralPath $log).Hash}
    $receipt|ConvertTo-Json -Depth 20|Set-Content -LiteralPath $out -Encoding utf8NoBOM
    [pscustomobject]@{receipt=$out;receiptSha=(Get-FileHash -LiteralPath $out).Hash;treeSeal=$tree.seal}
}
