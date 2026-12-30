# .52 native caravan lawful supply candidate and physical cold rebind

Source-only default-off SDK adapter, no mod mount, no world mutation,
no forced path/goal, purchase, cargo insertion, sale or save. Independent
of city porter/production role binder. No hardcoded faction, town,
actor, SKU, recipe or building records.

## Native sources and distinction from prior QA

- Ai/Blackboard.cs PackageClass.WanderingTrader is decoded from actual
  running package signal, not squad template name. Native InTown,
  Destination, TraderLeft and current TraderState are role-specific.
  AiSystem.Packages.cs:632 StepTrader finishes at ANY different town,
  not just Destination (unless explicitly VisitTown, which we do not
  issue). TraderLeft explicitly **not saved**. A route prediction is
  not arrival; the same prior leg cannot be reconstituted from any
  cold board or saved map goal.
- Population native direct wild sector membership and roaming platoon
  registry are distinct. NaturalCaravanRoute052 witnessed actual wild
  Hiver stock and motion (184.0 squad43, cloth) without a platoon or
  durable saved actor; old exact natural observer's template/SKU pins
  are QA qualification only, not universal carrier selection.
- Release052/Freight052 is exact preloaded QA writer using configured
  LastingId and named HoldPlatoon+SendPlatoon; it does not establish
  naturally chosen native merchant route. Historical .36 Admag transfer
  and .52 QA-born cold cargo retained are distinct proof, neither proves
  current natural native durable intercity delivery. Mod-born, held,
  pinned, guest, campaign, resident, mod-tagged or direct unknown
  squad are not eligible natural durable candidate here.
- LastingIds.GetOrGive mutates native state, never called. Existing
  CharacterCold.LastingId for every actual member, nonzero unique,
  actual registered exact loaded native roaming platoon; cold uses
  stable actor IDs not transient squad/platoon indices or native
  Platoon.Key (ModPlatoonSave only explicitly writes key for mod birth).
  Missing existing lasting ID: observe only, no durable enrollment.
- Native real worn Backpack.Contents, not shop.Stock/Window copies;
  full ordered physical pack refs/rows/cells/quantities/variant and
  both exact crew/leader/native package and purse. Any nested or aliased
  bag refuses rather than claim incomplete custody. Only same exact
  plain native SKU variant is a candidate (not unique, stolen, locked,
  death, nested, non-item). Multiple same-variant physical stacks across
  packs may count; unlike variants are not silently pooled. No native
  inventory changes.

## Reusable read-only nomination

NativeRead.Read gives a current actually loaded native squad, all live
free members on actual native surface with three zone sets ready, exact
native wild or platoon membership and physical pack identities. A
bounded scan of actual world holder refs refuses alternative native
machine/fixture/shop/character pack alias. Use one nominated candidate
at a time; no broad per-tick search/performance claim.

ProposeRoute reads stable authored origin/destination TownSite
instance+record+owner from actual native board/physical origin and
departure; needs actual physical displacement, not target flag alone.
Returns candidate compatible SKUs, not a permission or long leg proof.
DiscoverRecipeDemands reads only the bounded actual destination site's
registered machines, current unique native input slot, physical recipe
and native FillOrder/Takes/room. It returns all exact possible choices,
not nearest. Distinct machine sites with same Data.Id do not alias.
Fractional rate is a shortage, never authority for a fractional writer.

NativeRead.ShopDemand uses the already-audited exact .52 native
AiSystem.Places(int).Shops accessor shape and exact reference,
never raw IsShop. Native valid current living seller, actual physical
ordered HoldsShopStock grids and distinct Shop.Stock; complete owner/zone
checks. Read actual positive-weight VendorList entry and faction/trade
culture forbidden items from data; **do not call VendorTables.Fetch**
because native Fetch invokes PutBack and changes the shared draw table.
A shop's actual stock alone cannot invent a desired inventory target;
caller supplies explicit authorized low/target hysteresis policy. Exact
candidate carried row must witness one actual native shopper grid fit,
with unique physical capacity grid. HasRoomIn only tests one unit; no
bulk capacity claim. This nominates demand and not a paid sale.

Explicit scope contains world lineage and current load generation,
carrier owner and both stable towns/current indices, exact recipient
site/owner and SKU. Same-owner default; cross-owner nomination only
with explicit separate business consent, never infer authority from
town membership, native trader class, or peaceful relations. Actual
supplier sale/ownership and recipient receipt remain separate required
proof. ReadScoped re-resolves both stable site identities to their
current native index on each actual read; stale generation refused.
Journey keeps adjacent native ticks only, same objects/cargo/purse,
actual origin and native departure, bounds per-tick movement, rejects
intermediate city/changed route or any stock/trade confound. NativeEvents
is optional read-only pass-through IStockFillFilter/ITradeObserver seam,
not registered here. Caller must attach before actual measurement; a
gap/unknown becomes no evidence. Demand from the exact current tick
only, no stale remote snapshot. If destination not currently native
active/loaded/requested, no demand candidate (not zero stock). Candidate
may be absent in widely separated zones; do not activate zones or
force movement to manufacture a positive.

ColdSeal only builds a candidate identity from existing durable actor
IDs and independently verified exact whole archive hash. Restore requires
an independently verified new host generation, exact same stable town/
owner/template/package/roster/physical per-packer SKU variants/cells/counts
and purse, not old numeric IDs. It explicitly returns PhysicalCargo=true,
FreshNativeRoute=false even when current board matches. TradeLeg continuity
requires a new native origin/departure witness because TraderLeft is not
saved. No direct-wild cold claim, new identity or hold, route or delivery.

## Tests

dotnet run --project Audit.csproj -p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0

42 actual SDK detached native object and pure gate checks passed. Actual
Blackboard with arbitrary native signal16, Squad, Platoon, CharacterCold,
Inventory, Machine/InputSlot and native accessor shape; synthetic
roster and data only. Detached test setup sets lasting IDs by reflection
only (no actual World/actor). Native read wrapper compiles; not run.
Cases include default off, stable owners and distinct sites, two physical
packers, exact SKU from native recipe, route/geography, duplicate slot,
freshness, physical motion, event confound, same grid alias, new
generation and changed cargo/purse/owner, direct wild and missing
durability, independently verified archive. No actual dynamic shop
demand, natural trip, payment, custody transfer or cold acceptance
claimed.

Next live qualification on isolated scene (not run): first census
natural registered roaming merchant with preexisting durable actor IDs
and real source cargo. Real native exact origin + chosen distinct target,
continuous warm departure, actual compatible current destination demand;
separate later arrival+recipient contact+lawful paid or owner-authorized
physical transfer receipt. Actual sale may be consumed rather than
retained (NpcTrade KeepChance), and needs separate proof. If no eligible
candidate or target unloaded, bounded negative. No forced movement,
no spawn/mint, no replay of old .36 or QA-born scope.
