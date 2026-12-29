# Missing spectator observer was a packet-build mistake

Control 014127828, packet 013205527, native CONTROL t36000,
quit36001, no save or stderr. Formal pass=false Missing exact receipt
endpoints, zero DRY2_SPECTATOR052 FRAME. The observer build command
did not opt into SpectatorReceipt, despite the packet declaring /3.
No active arm was launched. No gameplay or route inference.
New prospective builder/preflight rejects malformed compiled observer
types before staging. Old packet stays rejected and is not reused.

- stdout 9FF1EBF84E8AD62A3CC4AC3BA3794C359A71031C333B577B7BD4294411198D80
- journal 12116D085B31419D19B9CE92E01E95F8C00B609C24075120F44756683BD98ACE
- failure B00FB8057732A5A5D63341BFBBB079EA6DA12A5D978850D7EC9F1F9512AC9DE0
