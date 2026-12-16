-- Our explicit economy tuning. Applied only to observed existing machines.
-- Recipe quantities are independent rules; unknown recipe/ingredient changes
-- are not guessed. Rates are configured capacity, not measured native speed.
return {
 schema=1,requireObservedRoutes=true,guardManagedRestock=true,managedRestockHours=24*365*10,cityTreasury=10000,warehouseHeadroom=128,genericRate=1,
 output={
  ['1866-gamedata.base']={input={},rate=1,workers=1,naturalSource='existing iron mine'},
  ['42158-gamedata.base']={input={},rate=1,workers=1,naturalSource='existing copper mine'},
  ['1914-gamedata.base']={input={},rate=2,workers=1,naturalSource='water extraction'},
  ['1965-gamedata.base']={input={['1914-gamedata.base']=1},rate=3,workers=1},
  ['1913-gamedata.base']={input={['1914-gamedata.base']=1},rate=1,workers=1},
  ['584-gamedata.base']={input={['1965-gamedata.base']=1},rate=1,workers=1,variants={{['42178-rebirth.mod']=1}}},
  ['1932-gamedata.base']={input={['1913-gamedata.base']=1},rate=1,workers=1},
  ['1946-gamedata.base']={input={['1932-gamedata.base']=1,['1914-gamedata.base']=1},rate=1,workers=1},
  ['209-gamedata.base']={input={['584-gamedata.base']=1},rate=1,workers=1},
  ['515-gamedata.base']={input={['584-gamedata.base']=2},rate=.5,workers=1}
 }
}
