# Dry native resource storage sibling (data-only)
Build/run this author as an offline .NET 11 console against the physically duplicated, fingerprinted D vanilla 0.52 assets, never with the original QA dry-workshop fixture loaded at the same time:

```powershell
dotnet run --project WarehouseAuthor/WarehouseAuthor.csproj -c Release "-p:SdkDir=D:\Kenshi-LEB-Test\client\0.52.0" -- ("D:\Kenshi-LEB-Test\DryWarehouse052-Package-"+(Get-Date -Format yyyyMMdd-HHmmssfff))
```

The unique new FCS namespace is LEBDryWarehouse052QA and its unforced new game start is LEB QA Dry Warehouse Scout. The native source record 2940-gamedata.base (Storage: Building Materials, not its legacy 1871 counterpart) is a resource-storage building with a real 6x3 grid for product 580, whose detached native canary also measures 6x3. No authored stock. Real native PopulationData resolves all 3 placements to one unique faction (index 103 in this scratch decode); ProductionSystem.TownWork at t0 creates empty exact quarry, refinery and resource storage; repeated lookup returns identical machine and other faction fails OwnTownMachineOf. These are native constructor and map decode checks, not a loaded-world or persistence result. Exactly one native voluntary resident has ordinary role 189 and home 43; no custom assignment or code mod is in this package. Existing original content/fixtures unchanged. No game launched or loaded.

The exterior resource-storage grid is useful for warm native custody; previous dynamic TownWork cold losses mean a durable cold proof must be independent, not extrapolated from this constructor. If that path fails, use the separate authored V3-style true fixture warehouse, not a fabricated inventory or forced transfer.
