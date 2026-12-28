$ErrorActionPreference='Stop'
$s=Get-Content (Join-Path $PSScriptRoot 'Probe.cs') -Raw
$warm=$s.Split('if(cargoCut)')[1].Split('var batch=')[0]
$cold=$s.Split('sealed class ColdCargo')[1].Split('sealed class Paid')[0]
if(!$warm.Contains('receipts==1&&rawCallbacks==1') -or !$warm.Contains('goods.Length==2') -or
   !$warm.Contains('End("pass=True isolated paid cargo cut; no save or machine deposit by probe");') -or
   $warm -match 'Enqueue|Defer|PutInMachine\('){throw 'Warm refusal/branch isolation changed'}
if(!$cold.Contains('goods.Length!=2') -or !$cold.Contains('Cargo(goods)!=cargo') -or
   !$cold.Contains('Equals(w.Start.SaveFolder,save') -or !$s.Contains('!Sha(Path.Combine(cold,"quick.save"),Env("COLD_SHA256"))') -or
   $cold -match 'Enqueue|Defer|PutInMachine\('){throw 'Cold save/cargo boundary changed'}
'PASS: structural guards for missing native receipt, duplicate cargo, wrong loaded slot and no writes in cut/watch branches'
