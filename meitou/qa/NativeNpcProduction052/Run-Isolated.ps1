[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$Dotnet,
      [ValidateRange(35000,49000)][int]$Port=38441,
      [string]$ReplaySource,
      [switch]$LaunchApproved)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
if(!$LaunchApproved){throw 'Use only the exclusive isolated QA client slot.'}
function CheckSlot {
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Game/QA client slot occupied.'}
}
CheckSlot
$tag=Get-Date -Format yyyyMMdd-HHmmssfff
$source=Resolve-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Kenshi-LEB-052-QA\qa052\game')
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$run=Join-Path $env:LOCALAPPDATA "Kenshi-NpcProduction052-Run-$tag"
$package=Join-Path $env:LOCALAPPDATA "Kenshi-NpcProduction052-Package-$tag"
& (Join-Path $PSScriptRoot 'Build-Package.ps1') -ClientDirectory $client -Dotnet $Dotnet -NewPackageRoot $package
$game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$runClient=Join-Path $run 'client'
$slot=Join-Path $profile 'save\Bridge-QA-NpcProduction052'
New-Item -ItemType Directory -Path $game,$profile,$runClient,(Join-Path $game 'mods')|Out-Null
"QA root: $run"
foreach($name in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $source $name)
    $assetRoot=if($asset.LinkType){@($asset.Target)[0]}else{$asset.FullName}
    New-Item -ItemType Junction -Path (Join-Path $game $name) -Target $assetRoot|Out-Null
}
Get-ChildItem -LiteralPath $source -File|Where-Object Name -Match '^(?:kenshi(_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|Copy-Item -Destination $game
Get-ChildItem -LiteralPath $client|Where-Object {
    (!$_.LinkType -or $_.LinkType -eq 'HardLink') -and (($_.PSIsContainer -and $_.Name -in @('Assets','locale','licenses')) -or (!$_.PSIsContainer -and $_.Name -match '\.(dll|exe|so|json|dat|bin)$'))
}|Copy-Item -Destination $runClient -Recurse
Copy-Item -LiteralPath (Join-Path $package 'LEBNpcProduction052QA') -Destination (Join-Path $game 'mods') -Recurse
$config=Join-Path $package 'mods.cfg'
$old=@{}; foreach($key in 'KENSHI_PATH','MEITOU_DATA_DIR','LEB052_NPC_PRODUCTION','LEB052_NPC_SITE','LEB052_NPC_ACTOR'){$old[$key]=[Environment]::GetEnvironmentVariable($key)}
$seq=0
function Ask([string]$cmd,[switch]$AllowRefusal){
    $id="npcp"+(++$script:seq)
    $script:writer.WriteLine("$id $cmd")
    do {
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No response: $cmd"}
        [IO.File]::AppendAllText("$script:outFile.jsonl",$line+[Environment]::NewLine)
        $result=$line|ConvertFrom-Json
    }until($result.id -eq $id)
    if(!$AllowRefusal -and !$result.ok){throw "Native command refused: $cmd"}
    return $result
}
function Run-Phase([string]$phase){
    CheckSlot
    $env:LEB052_NPC_PRODUCTION=$phase
    $script:outFile=Join-Path $run "$phase.out.txt"
    $err=Join-Path $run "$phase.err.txt"
    $args=@('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f $config),'--control-port',"$Port",'--quit-after','300')
    if($phase -eq 'warm'){$args+=@('--new-game','"Гражданин Империи"')}else{$args+=@('--load',('"{0}"' -f $slot))}
    $clientProcess=Start-Process -FilePath (Join-Path $runClient 'MeitouClient.exe') -ArgumentList $args -WorkingDirectory $profile -WindowStyle Hidden -RedirectStandardOutput $script:outFile -RedirectStandardError $err -PassThru
    $socket=$null
    try {
        try{$clientProcess.PriorityClass='BelowNormal'}catch{}
        $until=[DateTime]::UtcNow.AddSeconds(115)
        while(!(Select-String -LiteralPath $script:outFile -Pattern 'no-gpu\s+world ready' -Quiet)){
            if($clientProcess.HasExited -or [DateTime]::UtcNow -gt $until){throw "$phase world did not boot"}
            Start-Sleep -Milliseconds 250
        }
        if(!(Select-String -LiteralPath $script:outFile -SimpleMatch '1 enabled, 1 loaded, 0 problems' -Quiet)){throw 'Unexpected resolved mods.'}
        $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
        $stream=$socket.GetStream();$stream.ReadTimeout=28000
        $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
        $null=Ask 'speed 0'
        if($phase -eq 'warm'){$null=Ask 'speed 1';Start-Sleep -Seconds 8;$null=Ask 'speed 0'}
        $marker=$null
        for($i=0;$i -lt 100 -and !$marker;$i++){
            $null=Ask 'step 600'; Start-Sleep -Milliseconds 130
            $marker=Select-String -LiteralPath $script:outFile -Pattern 'NPCPROD052_END (.+)' | Select-Object -Last 1
        }
        if(!$marker -or $marker.Line -notmatch "NPCPROD052_END pass=True $phase=True "){
            throw "$(if($marker){$marker.Line}else{'No bounded qualification marker'})"
        }
        if($phase -eq 'warm'){
            $arm=Select-String -LiteralPath $script:outFile -Pattern 'NPCPROD052_ARM .* site=([0-9A-Za-z.:-]+) worker=([0-9]+) ' | Select-Object -Last 1
            if(!$arm -or (Test-Path -LiteralPath $slot)){throw 'Exact run witness/virgin save missing'}
            $env:LEB052_NPC_SITE=$arm.Matches[0].Groups[1].Value
            $env:LEB052_NPC_ACTOR=$arm.Matches[0].Groups[2].Value
            $null=Ask 'quicksave Bridge-QA-NpcProduction052'
            $wall=[DateTime]::UtcNow.AddSeconds(35)
            while(!(Test-Path -LiteralPath (Join-Path $slot 'quick.save'))){
                if($clientProcess.HasExited -or [DateTime]::UtcNow -gt $wall){throw 'Native QA save did not appear'}
                Start-Sleep -Milliseconds 250
            }
        }
        try{$null=Ask 'quit' -AllowRefusal}catch{if(!$clientProcess.HasExited){throw}}
        if(!$clientProcess.WaitForExit(25000) -or $clientProcess.ExitCode -ne 0){throw "$phase process did not exit cleanly"}
        return $marker.Matches[0].Groups[1].Value
    }finally{
        if($socket){$socket.Dispose()}
        if(!$clientProcess.HasExited){Stop-Process -Id $clientProcess.Id}
    }
}
try {
    $env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile
    $hash=$null
    if($ReplaySource){
        $previous=(Resolve-Path -LiteralPath $ReplaySource).Path
        if(!(Split-Path -Parent $previous).Equals($env:LOCALAPPDATA,[StringComparison]::OrdinalIgnoreCase) -or
           (Split-Path -Leaf $previous) -cnotmatch '^Kenshi-NpcProduction052-Run-[0-9]{8}-[0-9]{9}$'){
            throw 'Replay only an independently witnessed isolated NPC qualification run.'
        }
        $oldProfile=Join-Path $previous 'profile';$oldSave=Join-Path $oldProfile 'save'
        $origin=Join-Path $oldSave 'Bridge-QA-NpcProduction052'
        foreach($dir in $previous,$oldProfile,$oldSave,$origin){
            $entry=Get-Item -LiteralPath $dir -Force
            if(!$entry.PSIsContainer -or ($entry.Attributes-band [IO.FileAttributes]::ReparsePoint)){throw 'Replay source must be a physical QA directory.'}
        }
        if(Get-ChildItem -LiteralPath $origin -Recurse -Force | Where-Object { $_.Attributes-band [IO.FileAttributes]::ReparsePoint }){
            throw 'Replay source has a redirected file or directory.'
        }
        $priorWarm=Select-String -LiteralPath (Join-Path $previous 'warm.out.txt') -Pattern 'NPCPROD052_END (pass=True warm=True .*site=([0-9A-Za-z.:-]+) worker=([0-9]+) .*output=1.*)' | Select-Object -Last 1
        if(!$priorWarm){throw 'Source lacks a positive native warm witness.'}
        $warm=$priorWarm.Matches[0].Groups[1].Value
        $env:LEB052_NPC_SITE=$priorWarm.Matches[0].Groups[2].Value
        $env:LEB052_NPC_ACTOR=$priorWarm.Matches[0].Groups[3].Value
        $hash=(Get-FileHash -LiteralPath (Join-Path $origin 'quick.save') -Algorithm SHA256).Hash
        New-Item -ItemType Directory -Path (Split-Path -Parent $slot) | Out-Null
        Copy-Item -LiteralPath $origin -Destination $slot -Recurse
        if((Get-FileHash -LiteralPath (Join-Path $slot 'quick.save') -Algorithm SHA256).Hash -cne $hash){throw 'Replay copy differs.'}
    }else{
        $warm=Run-Phase warm
    }
    $cold=Run-Phase cold
    if($hash -and (Get-FileHash -LiteralPath (Join-Path $slot 'quick.save') -Algorithm SHA256).Hash -cne $hash){throw 'Cold witness changed the copied save.'}
    @{"warm"=$warm;"cold"=$cold} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'PASS.json') -Encoding utf8NoBOM
    "PASS warm and cold native-production qualification: $run"
}finally{foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}}
