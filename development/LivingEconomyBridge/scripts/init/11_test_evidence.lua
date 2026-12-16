-- Read-only diagnostics. Only data already copied by adapters is inspected.
local E=require('test_evidence');local Readiness=require('test_readiness')
local D={sequence=0,frames=0,errors=0};_G.LEBEvidence=D
local run=tostring(os.time())
function D.capture(reason)
 local ok,err=pcall(function()
  local r=LEBSupplyRuntime or{};local state=r.state or{};local i=LEBNativeIndustry or{};local l=LEBLogistics or{};local intel=LEBIntel or{};local regional=LEBRegional or{};local coordinator=regional.coordinator
  local stations,cut=E.bounded(i.stations,256);local markets,cut2=E.bounded(state.markets,128)
  local routes=l.routes and l.routes.state or{}
  D.sequence=D.sequence+1
  local record={schema=1,run=run,sequence=D.sequence,reason=reason,session=LEBTest and LEBTest.sequence or 0,active=LEBTest and LEBTest.active or false,
   preflight=Readiness.snapshot(),metrics=LEBTest and LEBTest.metrics and LEBTest.metrics()or{},stations=stations,production=E.bounded(state.production,256),markets=markets,events=state.events or{},counters=state.counters or{},routes=routes,supplyEndpoints=l.lastScan and E.bounded(l.lastScan.endpoints,512)or{},supplyWorkers=l.lastScan and l.lastScan.workers or{},
   regional=coordinator and{clock=coordinator.region.state.clock,cities=E.bounded(coordinator.region.state.cities,128),shipments=E.bounded(coordinator.region.state.shipments,128),bindings=E.bounded(coordinator.bindings,128),metadata=E.bounded(regional.metadata,128),disabled=regional.disabled,catchupRemaining=regional.catchupRemaining}or{},
   restockGuard=LEBRestockGuard and{enabled=LEBRestockGuard.enabled,pins=LEBRestockGuard.pins,rollbacks=LEBRestockGuard.rollbacks,conflicts=LEBRestockGuard.conflicts}or{},industryEnabled=i.enabled,routeBlocked=l.blocked,truncated=cut or cut2 or state.truncated or false,
   features={offlineCities='observed_native_footprints_only_unverified',nativeReconciliation='receipt_checked_experimental',unvisitedWorldCities='not_initialized',nativePrices='connected',existingMachines='connected_unverified',localPhysicalFreight='connected_unverified',nativeCraftQueue='connected_unverified',existingBlueprintConstruction='native_ai_orders_and_actual_material_pickup_unverified',autonomousBuilding='not_connected',intercityCaravans='physical_same_faction_loaded_endpoints_unverified',vanillaRestockReplacement='managed_canonical_shop_timers_only_unverified'},
   knowledge=intel.book and {known=E.bounded(intel.book.state.known,256),receipts=intel.book.state.receipts}or{}}
  print('[LEBEvidence] '..E.json(record))
 end)
 if not ok then D.errors=D.errors+1;print('[LEBEvidenceError] '..tostring(err))end
end
Events.on('GameWorld::charsUpdate',function()
 D.frames=D.frames+1
 if LEBTest and LEBTest.active and D.frames%600==0 then D.capture('sample')end
end)
Events.on('PlayerInterface::serialise',function()D.capture('save')end)
print('[LEBEvidence] '..E.json({schema=1,run=run,sequence=0,reason='ready'}))
