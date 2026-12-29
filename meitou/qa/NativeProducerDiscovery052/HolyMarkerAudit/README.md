# Holy Farm marker static diagnosis

Actual live 011144002 had first eligible free farmer by t3930 but pooled native
marker/floor refusal then terminal t18030. Positive physical well6, farm output13,
input0, wet0, free owner census10. No path submitted. The old probe cannot
distinguish which endpoint refused.

This offline executable resolves exact authored placement and owner from native
base GameDatabase, actual TownBuildings, typed read-only FixtureRegistry.UseNodes
and UseNodeIds; transforms using native SimRotation.AroundY. It found 8 distinct
noncentral native well nodes and **no native NODE_USE on the wheat farm**.
WorkFunctionality.MarkerOf, native .52 source lines 91–107, deliberately returns
building.Position when nodes.Length==0; that is the native semantic chosen
center, not a model-node rejection. The same center result can also be returned
for multiple nodes all failing IsWalkable. A single native node can coincide
with center. The previous probe refuses all of these intentionally.
For this specific farm, center is expected regardless of actor, but live nav,
surface, elevation and valid operator contact are not thereby proven. No current
guard relaxation. Separate endpoint-level runtime diagnostics should record
actual marker and distinct use node count/walkability, floor sample, surface and
stand height. Do not query or claim second leg from a refused first marker.
No launch, no save, no movement, no stock. Run with native SDK:
dotnet run --project HolyMarkerAudit.csproj -p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0
