param(
  [Parameter(Mandatory=$true)] [string] $QaRoot,
  [Parameter(Mandatory=$true)] [string] $SourceCopy,
  [Parameter(Mandatory=$true)] [ValidatePattern('^[a-z0-9][a-z0-9-]{0,62}$')] [string] $RunName,
  [Parameter(Mandatory=$true)] [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9_-]{0,62}$')] [string] $Addon,
  [Parameter(Mandatory=$true)] [ValidatePattern('^[a-zA-Z0-9_]{1,60}$')] [string] $Mode,
  [ValidateRange(30,600)] [int] $Timeout = 135,
  [ValidatePattern('^[A-Z0-9_]{3,80}$')] [string] $Evidence = 'QA_END',
  [switch] $Preflight
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $QaRoot).Path.TrimEnd('\')
$origin=(Resolve-Path -LiteralPath $SourceCopy).Path
$game=Join-Path $root 'test-game'
$client=Join-Path $root 'client'
$mods=Join-Path $game 'mods'
$mod=Join-Path $mods $Addon
$run=Join-Path $root $RunName
if(-not $origin.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only a source inside the isolated QA root is accepted'}
if(-not(Test-Path (Join-Path $origin 'quick.save') -PathType Leaf)){throw 'Exact source is not an existing QA save'}
if(Test-Path -LiteralPath $run){throw 'Use a fresh destination'}
$marker=Join-Path $root '.bridge-market-qa'
foreach($p in @($root,$game,$client,$mods,$mod,$origin,$marker)){
 if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked filesystem paths are not accepted'}
}
if((Get-Content -LiteralPath $marker -Raw).Trim() -ne 'BRIDGE-MARKET-QA/1'){throw 'Isolated QA marker absent'}
if(Get-ChildItem -LiteralPath $origin -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }){throw 'The source QA save contains a linked resource'}
$binary=Join-Path $client 'MeitouClient.exe'
$manifest=Join-Path $mod ($Addon+'.mod')
foreach($f in @($binary,$manifest)){
 if(!(Test-Path -LiteralPath $f -PathType Leaf) -or ((Get-Item -LiteralPath $f).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Server and production-game paths are not supported'}
}
if($Preflight){'Preflight passed; no writes or launches';return}
if(Get-Process -Name 'Kenshi_x64','Kenshi','MeitouClient' -ErrorAction SilentlyContinue){throw 'A game or another QA trial is already running'}
$sourceSum=(Get-FileHash -LiteralPath (Join-Path $origin 'quick.save') -Algorithm SHA256).Hash
$profile=Join-Path $run 'profile'
$saveFolder=Join-Path $profile 'save'
$slot=Join-Path $saveFolder 'Bridge-QA-Limits'
$control=Join-Path $run 'control'
New-Item -ItemType Directory -Path $saveFolder,$control | Out-Null
Copy-Item -LiteralPath $origin -Destination $slot -Recurse
if((Get-FileHash -LiteralPath (Join-Path $slot 'quick.save') -Algorithm SHA256).Hash -ne $sourceSum){throw 'Save copy did not match'}
$cfg=Join-Path $run 'mods.cfg'
($Addon+'.mod')|Set-Content -LiteralPath $cfg -Encoding ASCII
$out=Join-Path $run 'stdout.log'
$err=Join-Path $run 'stderr.log'
$known=@('KENSHI_PATH','MEITOU_DATA_DIR','LEB_LIMIT_MODE','LEB_LIMIT_SAVE')
$restore=@{}
foreach($entry in (Get-ChildItem Env: | Where-Object Name -Match '^(MEITOU_|KENSHI_|LEB_LIMIT_)')) {
 $restore[$entry.Name]=$entry.Value
 [Environment]::SetEnvironmentVariable($entry.Name,$null,'Process')
}
$env:KENSHI_PATH=$game
$env:MEITOU_DATA_DIR=$profile
$env:LEB_LIMIT_MODE=$Mode
$env:LEB_LIMIT_SAVE=$slot
$own=$null
try{
 $opts=@('--no-gpu','--low-end','--no-audio','--no-steam-online','--action-log','off',
    '--mods-cfg',('"'+$cfg+'"'),'--control-dir',('"'+$control+'"'),'--load',('"'+$slot+'"'))
 $own=Start-Process -FilePath $binary -ArgumentList $opts -WorkingDirectory $client -RedirectStandardOutput $out -RedirectStandardError $err -WindowStyle Hidden -PassThru
 $stop=(Get-Date).AddSeconds($Timeout)
 $started=$false;$match=$false
 while((Get-Date) -lt $stop){
   $own.Refresh(); if($own.HasExited){break}
   if(!$started -and (Select-String -Path $out -Pattern 'world ready' -Quiet)){
      '12 speed 5'|Set-Content -LiteralPath (Join-Path $control 'send.tmp') -Encoding ASCII
      Move-Item -LiteralPath (Join-Path $control 'send.tmp') -Destination (Join-Path $control 'cmd') -Force
      $started=$true
   }
   if(Select-String -Path $out,$err -Pattern $Evidence -Quiet){$match=$true;break}
   Start-Sleep -Milliseconds 250
 }
 "evidence=$match nativeWorldReady=$started"
 if(!$match){throw 'Bounded run did not produce the configured evidence marker'}
}
finally{
 if($null -ne $own){
    $own.Refresh()
    if(!$own.HasExited){
      '90 quit'|Set-Content -LiteralPath (Join-Path $control 'send.tmp') -Encoding ASCII
      Move-Item -LiteralPath (Join-Path $control 'send.tmp') -Destination (Join-Path $control 'cmd') -Force
      if(!$own.WaitForExit(10000)){$own.Kill();$own.WaitForExit()}
    }
 }
 foreach($n in $known){[Environment]::SetEnvironmentVariable($n,$null,'Process')}
 foreach($n in $restore.Keys){[Environment]::SetEnvironmentVariable($n,$restore[$n],'Process')}
 if((Get-FileHash -LiteralPath (Join-Path $origin 'quick.save') -Algorithm SHA256).Hash -ne $sourceSum){throw 'Source QA save hash changed'}
}
