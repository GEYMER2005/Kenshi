[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dotnet,
      [Parameter(Mandatory)][string]$Simulation,
      [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$SimulationSha,[switch]$SpectatorReceipt)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test'
$sdk=Join-Path $root 'client\0.52.0'
$Simulation=[IO.Path]::GetFullPath($Simulation)
if($Simulation -inotmatch '^D:\\Kenshi-LEB-Test\\(?:DryNativeEngine052Build-[0-9]{8}-[0-9]{9}\\(?:DryEngineTests\\)?bin\\Release\\net11\.0\\Meitou\.Simulation\.dll|DryWorkshop052-Host-[0-9]{8}-[0-9]{9}\\Meitou\.Simulation\.QA-REVIEW-ONLY\.dll)$'){
    throw 'Only the reviewed private D engine build is permitted.'
}
foreach($start in @($Simulation,$sdk)){
    for($p=$start;;$p=Split-Path -Parent $p){
        if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected D input: $p"}
        if($p -ieq $root){break}
    }
}
if((Get-FileHash -LiteralPath $Simulation).Hash -cne $SimulationSha -or
   $SimulationSha -ceq '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'){
    throw 'Expected exact non-vanilla D overlay digest.'
}
if([Reflection.AssemblyName]::GetAssemblyName($Simulation).FullName -cne 'Meitou.Simulation, Version=0.52.0.0, Culture=neutral, PublicKeyToken=null'){
    throw 'Reviewed engine assembly identity must match .52.'
}
$enc=[Text.UTF8Encoding]::new($false)
$vanilla=Join-Path $PSScriptRoot '..\Observer052'
function ReadSource([string]$leaf,[string]$want) {
    $s=[IO.File]::ReadAllText((Join-Path $vanilla $leaf)).Replace([string][char]13+[char]10,[string][char]10)
    if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($enc.GetBytes($s))) -cne $want){throw "Vanilla observer source changed: $leaf"}
    $s
}
function Once([string]$s,[string]$old,[string]$new){
    if([regex]::Matches($s,[regex]::Escape($old)).Count -ne 1){throw "Paired observer splice ambiguous: $old"}
    $s.Replace($old,$new)
}
$before=ReadSource 'Observer.cs' '5305A0716629D79D156617FF1D3DD95E4BD000B56665B10287898216D44B1CE2'
$project=ReadSource 'Observer.csproj' '559262874BD2224053E24F7DA4A402A3AC2A9AE214FE40CEAC06A0D1B4854903'
$guard=@'
    const string NativeDll="__EXACT_OVERLAY_SHA__";
    static bool ExactArm(string name,string game)
    {
        string? arm=Environment.GetEnvironmentVariable("LEB052_DRY_MODE");
        if(arm is not ("control" or "active" or "diagnose" or "control-two" or "active-two")||!name.EndsWith("-"+arm,StringComparison.Ordinal))return false;
        string mod=Path.Combine(game,"mods",Fixture), level=Path.Combine(mod,"leveldata");
        return Sha(Path.Combine(mod,Fixture+".mod"),"0B15A611A2D72FFBD8C8184939E61E629190C40E10886A6DD961B4D3CCB42790")&&
            Sha(Path.Combine(level,"leveldata.level"),"CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6")&&
            Sha(Path.Combine(level,"zone.44.11.zone"),"B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F")&&
            Sha(Path.Combine(game,"mods",Mod,Mod+".mod"),"488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5");
    }
'@
$guard=$guard.Replace('__EXACT_OVERLAY_SHA__',$SimulationSha)
$after=Once $before '    const string NativeDll="3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4";' $guard
$after=Once $after '"OBSERVE-QUARRY-ONLY"' '"OBSERVE-PAIRED-DRY-CARRY"'
$after=Once $after '@"^DryWorkshop052-Run-[0-9]{8}-[0-9]{9}$"' '@"^DryWorkshop052-Paired-[0-9]{8}-[0-9]{9}-(control|active|diagnose|control-two|active-two)$"'
$after=Once $after '!VerifiedAssets(game,run)||' '!ExactArm(Path.GetFileName(run),game)||!VerifiedAssets(game,run)||'
if($SpectatorReceipt){
    $original='ctx.AddSystem("leb-dry-workshop-052-observe-only",_=>new Watch(ctx.Log),SystemAnchor.End);'
    $extra='if(Environment.GetEnvironmentVariable("LEB052_DRY2_SPECTATOR_RECEIPT")=="1"&&Environment.GetEnvironmentVariable("LEB052_DRY_MODE") is ("active-two" or "control-two")) ctx.AddSystem("leb-dry-two-native-spectator",_=>new SpectatorReceipt(ctx.Log),SystemAnchor.End);'
    $after=Once $after $original ($original+[Environment]::NewLine+'            '+$extra)
    $project=Once $project '<Compile Include="Observer.cs"/>' '<Compile Include="Observer.cs"/><Compile Include="SpectatorReceipt.cs"/>'
}
$cut='    sealed class Watch('
if($before.Substring($before.IndexOf($cut,[StringComparison]::Ordinal)) -cne $after.Substring($after.IndexOf($cut,[StringComparison]::Ordinal))){
    throw 'Independent native quarry witness logic was modified.'
}
$out=Join-Path $root ('DryWorkshop052-PairedObserver-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
if(Test-Path -LiteralPath $out){throw 'Not a clean D build destination.'}
$null=New-Item -ItemType Directory -Path $out
[IO.File]::WriteAllText((Join-Path $out 'Observer.cs'),$after,$enc)
[IO.File]::WriteAllText((Join-Path $out 'Observer.csproj'),$project,$enc)
if($SpectatorReceipt){Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SpectatorReceipt.cs') -Destination (Join-Path $out 'SpectatorReceipt.cs')}
& $Dotnet build (Join-Path $out 'Observer.csproj') -c Release "-p:SdkDir=$sdk"
if($LASTEXITCODE){throw 'Paired read-only observer compile failed.'}
$observer=Join-Path $out 'bin\Release\net11.0\LebDryWorkshopObserve052.dll'
[pscustomobject]@{build=$out;observer=$observer;observerSha=(Get-FileHash -LiteralPath $observer).Hash;simulationSha=$SimulationSha;readOnly=$true;mounted=$false}|ConvertTo-Json -Compress
