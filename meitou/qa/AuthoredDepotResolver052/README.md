# Authored private furniture depot resolver (source-only Meitou 0.52 QA)

This deliberately has no mod entry, no package, no runtime mount and no
connection to the existing machine, catalog, order, freight or save codecs.
An internal caller must supply independently approved private authority for
the exact save/business/lineage, town instance/model, native owner, stable
authored parent plus model/XZ, exact interior layout, child ordinal, fixture
model and native declared storage dimensions. There is no discovery fallback
by name/faction, and merely constructing a binding is not evidence that QA
route, custody or private business authority has been enrolled.

The resolver checks the exact active/loaded/requested town parent, one
native layout child and declaration, one live reference with matching
ownership/floor/canonical container key, verified same parent interior and
position, unlocked and nonmerchant storage. It denies residential, shop,
platform and ambiguous/machine/other-grid aliases using the native checks
proved useful by the existing isolated depot cargo and route observers.
The output is detached metadata only; no Inventory, Fixture handle,
mutating or deferred action, shipping/withdrawal authority, save writer,
mount, fixture spec constants or V3 live claim. Child grid dimensions attest
declared capability, not exact-variant free capacity or carrier contact.
No resolver return authorizes entering a locked parent or traversing a door.
Any later writable use needs separate native contact, recipient capacity,
ownership authorization, access and nonempty native cold custody proof.

From repository root, against the installed 0.52.0 client metadata:

```powershell
$sdk=(Get-ChildItem "$env:USERPROFILE\Documents\ChatGPT\*\.tools\dotnet11\dotnet.exe"|Select-Object -First 1).FullName
$d="./meitou/qa/AuthoredDepotResolver052"
& $sdk build "$d/AuthoredDepotResolver052.csproj" -p:MeitouClientDirectory="$env:LOCALAPPDATA\Meitou\versions\0.52.0"
& $sdk run --project "$d/Tests/AuthorityTests.csproj"
```

Pure tests cover canonicalization, denial of wrong scope and misleading
aliases, negative declaration descriptors, and identity separation. Native
home/shop/platform and geometry guards were compile-checked, not simulated
or exercised live. Before any use, run those negative controls against
actual native examples alongside an exact authorized positive specimen.
