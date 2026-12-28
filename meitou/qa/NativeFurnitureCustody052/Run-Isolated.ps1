
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$Dotnet,
      [ValidateSet('Freight','Civic')][string]$Donor='Freight',
      [ValidateRange(35000,49000)][int]$Port=38446,
      [switch]$LaunchApproved)
$ErrorActionPreference='Stop'
if(!$LaunchApproved){throw 'Use only the exclusive isolated QA client slot.'}
$base=$env:LOCALAPPDATA
function CheckSlot {
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Game/QA client slot occupied.'}
    if([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $Port){throw 'Control port already occupied.'}
}
function Plain([string]$Path) {
    $item=Get-Item -LiteralPath $Path -Force
    if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA path: $Path"}
    $item
}
# Explicit traversal, including hidden nodes, so no recursion may follow an unchecked link.
function Inventory([string]$Path) {
    $queue=[Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($Path)
    $lines=[Collections.Generic.List[string]]::new()
    while($queue.Count){
        $dir=Plain ($queue.Dequeue())
        if(!$dir.PSIsContainer){throw "Expected a QA directory: $dir"}
        foreach($child in (Get-ChildItem -LiteralPath $dir.FullName -Force)){
            $item=Plain $child.FullName
            $rel=[IO.Path]::GetRelativePath($Path,$item.FullName)
            if($item.PSIsContainer){$queue.Enqueue($item.FullName);$lines.Add("D $rel")}
            else{$lines.Add("F $rel $($item.Length) $((Get-FileHash -LiteralPath $item.FullName).Hash)")}
        }
    }
    return (($lines | Sort-Object -CaseSensitive) -join "`n")
}
CheckSlot
$selected=switch($Donor){
    Freight{@('Kenshi-Freight052-Run-20261228-025326061','Bridge-QA-Freight052')}
    Civic{@('Kenshi-CivicProduction052-Run-20261228-025546447','Bridge-QA-CivicProduction052')}
}
$sourceSlot=$base
$cursor=[IO.DirectoryInfo]::new($base)
while($cursor){$null=Plain $cursor.FullName;$cursor=$cursor.Parent}
foreach($part in $selected[0],'profile','save',$selected[1]){
    $sourceSlot=Join-Path $sourceSlot $part
    if(!(Plain $sourceSlot).PSIsContainer){throw 'Unexpected donor path type.'}
}
$sourceSave=Join-Path $sourceSlot 'quick.save'
$donorBefore=Inventory $sourceSlot
$before=(Get-FileHash -LiteralPath (Plain $sourceSave).FullName).Hash
if((Plain $sourceSave).Length -le 0){throw 'Empty donor quick.save.'}
$tag=Get-Date -Format yyyyMMdd-HHmmssfff
$run=Join-Path $base "Kenshi-Furniture052-Run-$tag"
$package=Join-Path $base "Kenshi-Furniture052-Package-$tag"
if(Test-Path -LiteralPath $run){throw 'Run directory is not virgin.'}
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$shell=Join-Path $base 'Kenshi-LEB-052-QA\qa052\game'
& (Join-Path $PSScriptRoot 'Build-Package.ps1') -ClientDirectory $client -Dotnet $Dotnet -NewPackageRoot $package
$game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$runClient=Join-Path $run 'client'
$slot=Join-Path $profile 'save\Bridge-QA-Furniture052'
New-Item -ItemType Directory -Path (Join-Path $game 'mods'),(Join-Path $profile 'save'),$runClient|Out-Null
"QA root: $run"
Copy-Item -LiteralPath $sourceSlot -Destination $slot -Recurse -Force
$copiedSave=Join-Path $slot 'quick.save'
if((Inventory $slot) -cne $donorBefore -or (Get-FileHash -LiteralPath $copiedSave).Hash -cne $before){
    throw 'Full native donor copy does not match.'
}
foreach($name in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $shell $name)
    $assetRoot=if($asset.LinkType){@($asset.Target)[0]}else{$asset.FullName}
    New-Item -ItemType Junction -Path (Join-Path $game $name) -Target $assetRoot|Out-Null
}
Get-ChildItem -LiteralPath $shell -File|Where-Object Name -Match '^(?:kenshi(_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|Copy-Item -Destination $game
Get-ChildItem -LiteralPath $client|Where-Object {
    (!$_.LinkType -or $_.LinkType -eq 'HardLink') -and (($_.PSIsContainer -and $_.Name -in @('Assets','locale','licenses')) -or (!$_.PSIsContainer -and $_.Name -match '\.(dll|exe|so|json|dat|bin)$'))
}|Copy-Item -Destination $runClient -Recurse
$exe=Join-Path $runClient 'MeitouClient.exe'
$null=Plain $exe
Copy-Item -LiteralPath (Join-Path $package 'LEBFurnitureCustody052QA') -Destination (Join-Path $game 'mods') -Recurse
$config=Join-Path $package 'mods.cfg'
if(([IO.File]::ReadAllText($config)).Trim() -cne 'LEBFurnitureCustody052QA.mod'){throw 'Unexpected enabled mod list.'}

$out=Join-Path $run 'cold.out.txt';$err=Join-Path $run 'cold.err.txt'
$old=@{}; foreach($key in 'KENSHI_PATH','MEITOU_DATA_DIR','LEB052_FURNITURE_QA'){$old[$key]=[Environment]::GetEnvironmentVariable($key)}
$seq=0
function Ask([ValidatePattern('^(speed 0|step 120|quit)$')][string]$Command){
    $id="furniture"+(++$script:seq)
    $writer.WriteLine("$id $Command")
    do {
        $raw=$reader.ReadLine()
        if([string]::IsNullOrEmpty($raw)){throw "No response: $Command"}
        [IO.File]::AppendAllText((Join-Path $run 'control.jsonl'),$raw+[Environment]::NewLine)
        $response=$raw|ConvertFrom-Json
    }until($response.id -eq $id)
    if(!$response.ok){throw "Native command refused: $Command"}
}
$p=$null;$socket=$null
try {
    $env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile;$env:LEB052_FURNITURE_QA='read'
    CheckSlot
    $args=@('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f $config),'--load',('"{0}"' -f $slot),
            '--control-port',"$Port",'--quit-after','125')
    $p=Start-Process -FilePath $exe -ArgumentList $args -WorkingDirectory $profile -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
    try{$p.PriorityClass='BelowNormal'}catch{}
    $until=[DateTime]::UtcNow.AddSeconds(95)
    while(!(Select-String -LiteralPath $out -Pattern 'no-gpu\s+world ready' -Quiet)){
        if($p.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Cold world did not boot.'}
        Start-Sleep -Milliseconds 250
    }
    if(!(Select-String -LiteralPath $out -SimpleMatch '1 enabled, 1 loaded, 0 problems' -Quiet)){throw 'Unexpected resolved mods.'}
    $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$socket.GetStream();$stream.ReadTimeout=6000
    $writer=[IO.StreamWriter]::new($stream);$writer.AutoFlush=$true;$reader=[IO.StreamReader]::new($stream)
    Ask 'speed 0'
    $deadline=[DateTime]::UtcNow.AddSeconds(50)
    for($i=0;$i -lt 55 -and !$p.HasExited -and [DateTime]::UtcNow -lt $deadline;$i++){
        if(Select-String -LiteralPath $out -SimpleMatch 'FURNITURE052_END ' -Quiet){break}
        Ask 'step 120'
        Start-Sleep -Milliseconds 140
    }
    $ends=@(Select-String -LiteralPath $out -SimpleMatch 'FURNITURE052_END ')
    $marks=@(Select-String -LiteralPath $out -SimpleMatch 'FURNITURE052_EXACT ')
    try{Ask 'quit'}catch{if(!$p.WaitForExit(1500)){throw}}
    if(!$p.WaitForExit(12000) -or $p.ExitCode -ne 0){throw 'Cold client did not exit cleanly.'}
    $ownerRegex='owner=(\d+) units=[1-9]\d* entries=[1-9]\d* cactusRum='
    $tail=' layoutAttested=(?:True|False) shopReferences=0 exactNativeContainerJson=True\s*$'
    $target=@($marks|Where-Object Line -CMatch ('FURNITURE052_EXACT role=target parent=31-Newwworld-INGAME fixture=(?:43\.11:)?31-Newwworld-INGAME/3 record=\S+ '+$ownerRegex+'[1-9]\d*'+$tail))
    $control=@($marks|Where-Object Line -CMatch ('FURNITURE052_EXACT role=control parent=29-Newwworld-INGAME fixture=(?:43\.11:)?29-Newwworld-INGAME/3 record=\S+ '+$ownerRegex+'\d+'+$tail))
    if($ends.Count -ne 1 -or $ends[0].Line -cnotmatch 'FURNITURE052_END pass=True town=155-rebirth-INGAME twoDisjointNativeGrids=True exactDiskVariantsAndQuantities=True writes=False custodyAuthorized=False\s*$'){
        throw "Missing exact cold PASS: $($ends.Line -join '; ')"
    }
    if($marks.Count -ne 2 -or $target.Count -ne 1 -or $control.Count -ne 1 -or
       [regex]::Match($target[0].Line,$ownerRegex).Groups[1].Value -cne [regex]::Match($control[0].Line,$ownerRegex).Groups[1].Value){
        throw 'Missing unique independent exact same-owner furniture witnesses.'
    }
}finally{
    try{
        if($socket){$socket.Dispose()}
        if($p -and !$p.HasExited){Stop-Process -Id $p.Id;$null=$p.WaitForExit(5000)}
    }finally{
        foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}
        if((Inventory $sourceSlot) -cne $donorBefore -or (Inventory $slot) -cne $donorBefore -or
           (Get-FileHash -LiteralPath $sourceSave).Hash -cne $before -or
           (Get-FileHash -LiteralPath $copiedSave).Hash -cne $before){
            throw 'Cold comparison did not preserve the donor and copied full slot bytes.'
        }
    }
}
@{donor=$Donor;donorQuickSaveSha256=$before;copiedQuickSaveSha256=$before;target=$target[0].Line;
  control=$control[0].Line;terminal=$ends[0].Line;fullSlotUnchanged=$true;custodyAuthorized=$false}|
    ConvertTo-Json|Set-Content -LiteralPath (Join-Path $run 'PASS.json') -Encoding utf8NoBOM
"PASS read-only native residential furniture comparison: $run"
