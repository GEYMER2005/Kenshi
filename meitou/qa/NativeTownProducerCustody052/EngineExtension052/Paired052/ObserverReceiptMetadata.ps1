# Metadata only; does not execute or load the observer assembly.
function Assert-DrySpectatorObserverMetadata([string]$Path,[switch]$Startup) {
    Add-Type -AssemblyName System.Reflection.Metadata
    $fs=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try{
        $pe=[Reflection.PortableExecutable.PEReader]::new($fs)
        try{
            if(!$pe.HasMetadata){throw 'Observer has no managed metadata.'}
            $r=[Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            if(!$r.IsAssembly -or $r.GetString($r.GetAssemblyDefinition().Name) -cne 'LebDryWorkshopObserve052'){
                throw 'Wrong native observer assembly identity.'
            }
            $spectator=@($r.TypeDefinitions|Where-Object {
                $d=$r.GetTypeDefinition($_)
                $r.GetString($d.Name) -ceq 'SpectatorReceipt' -and
                    $r.GetString($d.Namespace) -ceq 'LivingEconomyBridge.Qa.DryWorkshop'
            })
            if($spectator.Count -ne 1){throw 'Requested spectator protocol requires the compiled native SpectatorReceipt type.'}
            $d=$r.GetTypeDefinition($spectator[0])
            $methods=@($d.GetMethods()|ForEach-Object {$r.GetString($r.GetMethodDefinition($_).Name)})
            foreach($required in '.ctor','Ready','SlowWorld'){
                if(@($methods|Where-Object {$_ -ceq $required}).Count -ne 1){
                    throw "Compiled spectator receipt missing exact method $required."
                }
            }
            if($Startup){
                $fields=@($r.TypeDefinitions|ForEach-Object {
                    $ty=$r.GetTypeDefinition($_)
                    $props=@($ty.GetProperties()|ForEach-Object {$r.GetString($r.GetPropertyDefinition($_).Name)})
                    if(@('tick','actor','record','floorAttested','zoneActive','zoneLoaded','zoneRequested','meshPending','navReady'|
                         Where-Object {$_ -cnotin $props}).Count -eq 0){$ty}
                })
                if($fields.Count -ne 1){throw 'Startup spectator protocol requires compiled explicit navigation frame fields.'}
            }
        }finally{$pe.Dispose()}
    }finally{$fs.Dispose()}
}
