# Eyesocket static discovery regression

Run against the physically separate audited .52 SDK and vanilla D data:

    dotnet run --project EyesocketStatic.csproj -p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0

Native GameDatabase, WorldLevelData, terrain and TownBuildings owner resolution
must tie Eyesocket 158-rebirth-INGAME/964-gamedata.base, Slave Traders owner
1084-gamedata.base, authored Well III 43.29:2175-Newwworld-INGAME and exact
Cactus Farm XL 43.29:2299-rebirth-INGAME. A unique actual consumer recipe input
takes the actual well output 1914-gamedata.base (Water), rate 1 at section 0;
the target recipe output is 42304-changes_otto.mod. No same-record duplicate
of either exact pinned building in that town/owner scope was found. Three
actual alternate wells of the same record as *one another* (1921-gamedata.base)
and ten alternate compatible water consumers are recorded by the test.
In a detached model of the normalized records, alternative well 3456 is not
aliased by real same-record 3458, and a missing exact site never falls back
to any compatible alternate. Fractional example values are synthetic only,
rejected by integral dry assumptions and not installed in the world.

This witness reads static/native data and runs pure checks. It does not create
machines, items or actors, modify the authored layer, mount an observer,
claim real owner authorization, witness weather/live water/farm stock, or
test a working path or transfer.
