# Authored-route qualification only (D NPC freight)

The exact D result 040008149 bound carrier 1259756148920156161 at tick 1140
and measured 113 samples with max XZ displacement 0, two physical rum units and
unchanged purses. Natural movement did not start in this bounded scope. Do not
repeat that passive route wait or issue NPC commands to make this evidence pass.

## One existing material candidate

The V3 QA-authored Empire **private** annex is distinct from dynamic 43.11
dock IDs 1/2. Use the existing exact, isolated V3 data-only layer, not a new
building or any residential inventory. Frozen prior evidence:
Kenshi-DepotAnnex052-Run-20261228-034331741/cold.out.txt. Its data package under
game/mods/LEBAuthoredDepot052QA has these SHA-256 values:

- LEBAuthoredDepot052QA.mod: CCDB2F5CC17874A1DB94CF24F25CF824E8E7FB24264900F538E20FD778233D5F
- interiors.level: A5C7B2242B8FED4DB3C61948C4595F255365154BD51DE998ED004FF1135BECD0
- leveldata.level: EB6704D6B91D674A8BCDA73821CC60E60AC4606933ABB946BBD705AF45FA3CE6
- zone.44.11.zone: 055142DB663BF7E268992A9091821A4D5182E3EC506357BF81FB71152CF3ACE2

Town 18205206-LEBAuthoredDepot052QA-INGAME, parent
18205201-LEBAuthoredDepot052QA-INGAME, state suffix -S23, layout LEB QA Depot,
owner defaultEmpireFactionSID, native container record 654-gamedata.base,
fixture 44.11:18205201-LEBAuthoredDepot052QA-INGAME/0 at
(55375.297,992.86957,-94973.37); door #0 of that same full parent key.
Prior local path: proven outdoor approach (55383.7,988.8585,-94834.414) to
contact (55381.297,993.56323,-94973.37), native endpoint
(55382.17,993.56323,-94973.37); independent real player arrived
(55385.78,993.5686,-94972.2). Prior path logged Closed / unlocked, not open,
and is neither NPC route/access nor current open-door evidence. Source carrier
to approach is about 811 world XZ units. No continuous native path across
the zone boundary has yet been independently witnessed.

## Read-only comparison before any output or order work

1. Stage only a hash-pinned unchanged copy of this exact data-only V3 layer
   and read-only observers in a fresh D shell and separate *copy* of the
   already authorized NPC archive. Never merge/link/edit the old saves;
   keep original/source/slot file manifests unchanged. No seed/old freight
   writer, no observer/player movement issued by this probe. If the copied
   old save masks newly loaded authored assets or does not request/load 44.11,
   mark unavailable. Annex-only prior positive is not evidence in this copy.
2. Require coexisting exact live carrier/two variant slots/purses and exact
   annex native site/grid. Use PopulationSystem actual owner; require native
   requested, loaded and active / no AwaitMesh in both 43.11 and 44.11. Bind
   level parent, layout, exact native fixture and unique owner relation;
   reject home/merchant aliases, nonempty/missing/replaced grid and unknown
   ownership. Read only DoorsByBuilding/DoorSpotOf. Require intact real door,
   unlocked and Motion Open (not Closed/Moving nor locked). Do not open it or
   assume open on basis of NPC/owner. If it never opens in bounded samples,
   qualify the exterior only. Do not infer the interior as walkable for this NPC.
3. Independently validate the carrier start, approach and exact contact with
   live IsOnSurface + TryStand, correct exterior and exact contact interior,
   no stale terrain fallback; strict contact endpoint within 1 world unit of
   verified stand, physically <= 12 from target fixture and height <= 5.
   Check actual cross-zone route with read-only async path calculation for
   this NPC's native radius/water/road settings and policy, then approach→
   contact via the one exact open native portal; require full ready/non-
   provisional both legs, no snap/residual beyond 1 and correct portal crossing.
   Existing Annex Probe Walkability.FindPath can provide geometric-only control;
   do not conflate generic geometry with exact NPC path settings or authority.
   Report preparation/route geometry only. Neither arm jobs nor move any actor
   to force evidence. Same faction owner does not grant custody or unloading.
4. Negative outcomes to keep separate: authored asset masked by saved town,
   zone inactive/unmeshed, exact grid ambiguous, door unopened, no full NPC
   route, or unsupported access. The old runtime carrier idle result and
   Annex prior native player arrival remain independent facts.

Live combined D 040829286-annex: both packages passed the native load gate and
the archive and clone stayed byte-identical after a clean exit. The exact
carrier never resolved in this combined load (first=-1, live samples=0).
No verified door/contact or path gate was reached; do not infer a blocked
door or missing FCS shell from this. Same archive bound at t1140 in the
observer-only 040008149 run. Investigate the combined native load/identity
difference before another runtime attempt. RESULT.json SHA-256 EAD3BEB7D7579829DF6C7DAB0ECDA88B011C1BC697F4415CFD88202E060F84EE.

Live paced D 041232014-annex: exact carrier bound at t1080. At t1200 and
t1800 the player/carrier zone 43.11 was loaded and active; 44.11 was
requested but not loaded or active and still awaited mesh. The paced
readiness bound stopped cleanly before any route query or door check. Same
archive and clone hashes unchanged, no commands to actors or stock. This
distinguishes live carrier restoration from a pending destination mesh;
no path, access failure or delivery is claimed. RESULT.json SHA-256 81394B1207D6012216B3A5F46AEE80C26C0DCA8FCA448D750E6763B65BE98FD7.

Live same-profile cached restart 041232014: at t750 native READY reported
the exact live courier/cargo and both usable meshes. Across eight gates
(t750–4950), the required open and unlocked annex door was not observed.
The route window exhausted and quit cleanly. No path query was accepted,
no door command or save occurred, and original evidence/cache/save and
archive trees passed their pins. RESULT.json SHA-256 635F23659E1C4FD59D4F0F9DE2D1BA782E0A4E4C99E07D146767D20F94DB768B.

Live exterior-only D 042337627 was a clean bounded negative before any path
query: 43.11 loaded/active; the separately staged 44.11 was still requested
and awaiting mesh at t1800. Own native caches finalized on shutdown. This
does not show the exterior route is blocked. Do not copy caches across
packages; any replay must retain this profile and only use its pin-verified
cache. RESULT.json SHA-256 5C006736FFF010FADA8CA494FD1E23D39032E8D52F0AA0AC7460D5F26C6F2125.

Live exterior same-profile replay 042337627: exact courier, cargo and native
mesh READY at t1230. The independent native query found a complete
817.49475-unit exterior path from the real courier position to the exact
stand point outside, two points, zero endpoint residual; the observer's
exterior active-mesh sample checks passed. No actor moved, no door was
queried or changed, no interior leg ran, no custody was authorized. Clean
exit, archive and clone unchanged. RESULT.json SHA-256 67154CCDD432CACE7A9E67EC26ADC17B8516544253B758F53DE995EF062CC7ED.
