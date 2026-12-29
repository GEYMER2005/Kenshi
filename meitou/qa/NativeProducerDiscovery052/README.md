# Native producer discovery, offline QA only

NativeRead.Observe binds an explicitly supplied pair of native building keys
and machine Site keys inside one exact Town/Faction owner scope. It reads
only existing TownWorkOf instances and requires live native meshes. A matching
Data.Id does not alias two live machines. Missing, foreign, unloaded,
duplicate and wrong-site candidates never fall back to another source.

The donor's actual Output.Recipe.Item and positive stock are authoritative
for discovery. Match only one native destination section by its live item,
Takes, rate, capacity, and current FillOrder. Exact-cut readback includes
same native object/slot identities, tick/registry version, source output
and all destination slots and output shape/count. This read-only observation
is not a permit, transaction, stable save identity or lossless item-variant
assertion about an output counter. There is no live runner or mounted writer.

Fractional irrigation remains visible as a candidate, but it does not satisfy
even the pure dry-compatibility check. Runtime rates never authorize the
existing stone writer. MatchesDryAssumptions is only a negative prefilter;
all original exact mutation-time fixture, item, actor, path and custody gates
remain required and this project cannot call them. Shops and storage were not
included in this first producer-output contract.

Offline: dotnet run --project Tests/Discovery.Tests.csproj (19 controls).
Compile NativeProducerDiscovery052.csproj against audited native .52 SDK with
-p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0.
