# Exact authored-depot route diagnostics, read-only

Use one separate native code mod plus the V2 private authored depot data mod
on a copied QA warm slot in a virgin `Kenshi-DepotCargo052-Run-*/profile`.
Set `LEB052_DEPOT_ROUTE_QA=read`. Do not enable the cargo mod or save in this
diagnostic phase. Build with `Build-Package.ps1 -ClientDirectory
<versions/0.52.0> -Dotnet <.NET 11 SDK> -NewPackageRoot
<new %LOCALAPPDATA%/Kenshi-DepotRoute052-Package-*>`. The observer scopes to
`Bridge-QA-AuthoredDepot052-Warm`, exact sole selected actor record
`1533661-rebirth.mod`, exact native Sho-Battai town and authored V2 parent,
confirmed active/loaded/requested zone, and the same two specific endpoints.
The diagnostic never moves actors, selects targets, runs a trade, changes
doors, edits world state or saves. The operator owns the exclusive slot.

The first sample occurs after native setup (minimum 180 ticks, generally
about tick 240); later samples only at least 120 ticks apart, after 25 units
of actual observed movement or 900 ticks elapsed, maximum 12 samples.
`DEPOT_ROUTE052_ORIGIN` reports actual actor XYZ and native terrain height,
surface state, stockist XYZ/interior and depot fixture XYZ/interior.
`DEPOT_ROUTE052_DOOR` reads each exact native door's center, foot, outward
vector, lock and motion. The probe samples both sides using
`FloorNear(x,z,terrainY,16)`, rejects interior points and widely mismatched
elevations, and prints found/partial/provisional path details for eligible
outside-to-contact candidates. It samples two nearby proposed exterior
waypoints, and compares any resolved vendor/exterior-to-depot/exterior route.

A usable candidate requires navigation ready and found, exact/non-provisional
result, and endpoint residual near zero. Report real traveled route only if
the same observer actually reaches the waypoints under native orders and
subsequently reaches both exact interior contacts, not merely because the
query suggests a path. If initial picked Y is off-surface, explicitly label
the one-actor debug reseating as QA arrival positioning. Never count either
a successful path query or staged positioning as natural delivery evidence.
