# Meitou 0.52 native freight observation

QA only. The probe does not spawn, move, order, buy, reserve, deliver or give actors persistent IDs. Map coordinates alone are not proof of an eligible live carrier or cargo.

1. Prepare LOCALAPPDATA/Kenshi-FreightScout052-Run-yyyyMMdd-HHmmssfff with ordinary game, game/mods and profile directories. Use an isolated Kenshi game shell. Only data and locale may be read-only QA asset junctions. Never pass the ordinary game or profile.
2. Run Build-Scout.ps1 -RunRoot PATH -ClientDirectory PATH_TO_0.52.0 -Dotnet PATH_TO_DOTNET11. It stages scout.mods.cfg and one QA package; it does not launch a client.
3. Set KENSHI_PATH to the isolated game, MEITOU_DATA_DIR to the isolated profile, and LEB052_SCOUT_MODE to LEB052-NATIVE-FREIGHT-SCOUT. On the exclusive QA slot, use the existing isolated Meitou driver with --mods-cfg pointing to scout.mods.cfg, a unique loopback control port, and a native populated city start (Empire Citizen for Sho-Battai). Confirm one loaded mod and FREIGHT052_SCOUT armed readOnly=True. Alternatively load the exact Bridge-QA-FreightScout052 slot in the isolated profile, prepared from a verified authorized QA copy. No ordinary saves or concurrent game clients.
4. Keep a test player character selected. Advance real world frames. SOURCE shows exact native shop, town, faction, quantity and already-existing SKU. MAP shows a free native non-campaign platoon coordinate. To verify a candidate, move only the observer externally and look for LIVE on the same ID. LIVE confirms stable native leader, position and item counts; sameSku and sameVariant are evidence only, not a reservation. Zero matching stock does not prove a loaded shipment.

The map radius is bounded at 64k from the witnessed merchant; that source does not change while the observer moves. The probe samples every 300 world ticks and stops at 160 samples. It does not write save state or attest a commercial or delivery result.
