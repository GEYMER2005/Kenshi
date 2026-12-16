local Store=require('save_store')
-- Background economy for cities whose real machine/inventory footprint has
-- been observed. Unvisited cities are NOT assigned invented native buildings.
local Coordinator=require('regional_coordinator');local Inventory=require('native_regional_inventory');local Native=require('native_industry');local Codec=require('state_codec');local Rules=require('regional_rules');local Policy=require('production_policy')
local Requirements=require('production_requirements');local Construction=require('native_construction')
local B={coordinator=nil,errors=0,cycles=0,frames=0,lastHour=nil,disabled=false,metadata={},notices={},ownerIndex={},dirtyQueue={},dirtyQueued={}};_G.LEBRegional=B
local KEY='LivingEconomyBridge.regional.v1'
local function count(t)local n=0;for _ in pairs(t or{})do n=n+1 end;return n end
local function method(o,k,...)if o and type(o[k])=='function'then return o[k](o,...)end end
local function faction(o)local f=method(o,'getFaction');return f and f.data and f.data.stringID end
local function safe(fn)local ok,err=pcall(fn);if not ok then B.errors=B.errors+1;if B.errors<=8 then print('[LEBRegional] ERROR '..tostring(err))end;if B.errors>=8 then B.disabled=true end end;return ok end
local function resolveTown(id)
 local player=getPlayerInterface();local seed=player and player:getAnyPlayerCharacter();if not seed then return end
 local h=seed:getHandle();h:fromString(id);return h:getTown()
end
function B.locked(city)
 if not B.coordinator then return false end
 for region,meta in pairs(B.metadata)do if(meta.nativeCity or region)==city then local model=B.coordinator.region.state.cities[region];if B.coordinator:locked(region)or(model and not model.online)then return true end end end
 return false
end
function B.restock_horizon()return Rules.managedRestockHours or 24*365*10 end
function B.manages_trader_key(merchant)
 if B.disabled or not B.coordinator or Rules.guardManagedRestock~=true then return false end
 for region,meta in pairs(B.metadata)do local model=B.coordinator.region.state.cities[region]
  if meta.guardSafe==true and meta.merchants and meta.merchants[merchant]and model and B.coordinator.bindings[region]and B.coordinator.bindings[region].finiteOwned==true and not B.coordinator:locked(region)then return true end
 end
 return false
end
function B.price_factor(npc,sid)
 if B.disabled or not B.coordinator then return nil end
 local town=method(npc,'getCurrentTownLocation')or method(npc,'isResident');if not town then return nil end
 local city=Native.key(town);local cheapest
 for region,meta in pairs(B.metadata)do if(meta.nativeCity or region)==city then
  local c=B.coordinator.region.state.cities[region]
  if c and not B.coordinator:locked(region)then for _,recipe in pairs(c.recipes)do if recipe.output[sid]then
   local base,current,complete=0,0,true
   for input,n in pairs(recipe.input)do
    local nominal=c.prices[input];local quoted=B.coordinator.region:quote(region,input)
    if not nominal or not quoted then complete=false;break end
    base=base+nominal*n;current=current+quoted*n
   end
   if complete and base>0 then local factor=math.max(1,math.min(5,current/base));if not cheapest or factor<cheapest then cheapest=factor end end
  end end end
 end end
 return cheapest
end
local function scan(town,characters,world,playerFaction)
 local manager=town:getBuildingsManager();if not manager then return{}end
 local city=Native.key(town);local position=town:getPosition();local groups={}
 for building in pairs(manager.buildingEntities)do
  local ownerFaction=faction(building);local id=Native.key(building);local usable=method(building,'getUseableStuff');local inv=method(usable,'getInventory')or method(building,'getInventory')
  local info=Native.describe(building);local fn=method(building,'getSpecialFunction')
  local shopRoot=type(BuildingFunction)=='table'and fn==BuildingFunction.BF_SHOP and method(building,'getInventoryInterface',false)
  if shopRoot then inv=method(shopRoot,'getInventory')or inv end
  local storage=type(BuildingFunction)=='table'and(fn==BuildingFunction.BF_RESOURCE_STORAGE or fn==BuildingFunction.BF_SHOP)
  if inv and id and ownerFaction and ownerFaction~=playerFaction and(info or storage)then
   local g=groups[ownerFaction]
   if not g then
    local previous=B.metadata[city..'|'..ownerFaction];local workers={}
    if previous then for key in pairs(previous.observedWorkers or{})do workers[key]=true end end
    g={owners={},seen={},recipes={},demand={},construction={},prices={},population=0,unsupported=0,merchants={},guardSafe=true,observedWorkers=workers};groups[ownerFaction]=g
   end
   if not g.seen[id]then
    g.seen[id]=true;local object,inventory=building,inv
    local outputs={};if info then for _,out in ipairs(info.outputs)do outputs[out.sid]=true end;for _,input in ipairs(info.inputs)do outputs[input.sid]=true end end
    local utility,isShop=usable,type(BuildingFunction)=='table'and fn==BuildingFunction.BF_SHOP
    g.owners[#g.owners+1]={getHandle=function()return object:getHandle()end,getInventory=function()return inventory end,
     canAccept=function(_,data)return outputs[data.stringID]or isShop or method(utility,'canHaveSomeOfThese',data)==true end}
    if shopRoot then local merchant=method(shopRoot,'getTrader');local merchantId=merchant and Native.key(merchant);if merchantId then g.merchants[merchantId]=true end end
    local contents=inv:getAllItems();local length=type(contents)=='table'and #contents or contents:size();assert(length<=4096,'shop inventory limit')
    for i=1,length do local item=contents[i];local d=item and item:getGameData();if d and not Policy.allows(d.stringID)then g.guardSafe=false end end
    local construction=Construction.inspect(building)
    if construction and construction.status=='needs_materials'then for sid,n in pairs(construction.missing)do g.construction[sid]=(g.construction[sid]or 0)+n end end
    if info then for _,worker in ipairs(info.operatorIds or{})do if g.observedWorkers[worker]or count(g.observedWorkers)<512 then g.observedWorkers[worker]=true end end end
    if info and LEBIntel and LEBIntel.book then for _,out in ipairs(info.outputs)do
     LEBIntel.book:resource(out.sid,out.name);LEBIntel.book:record(out.sid,city,town:getKnownName(),{producer=id,status=info.status,evidence='loaded native city machine observation'})
    end end
    if info then for _,output in ipairs(info.outputs)do
     local definition=Rules.output[output.sid];local data=world.gamedata.gamedataSID[output.sid]
     if not definition and info.inputsComplete~=false and #info.inputs>0 and Rules.genericRate then
      local input,valid={},true
      for _,i in ipairs(info.inputs)do local d=world.gamedata.gamedataSID[i.sid];if not d or not Policy.native_allows(d)or d.type~=itemType.ITEM then valid=false else input[i.sid]=1 end end
      if valid then definition={input=input,rate=Rules.genericRate,workers=1}end
     end
     if definition and data and Policy.native_allows(data)and data.type==itemType.ITEM and not info.needsQueue then
      local inputs={};for _,input in ipairs(info.inputs)do inputs[input.sid]=true end
      if definition.variants then
       for _,variant in ipairs(definition.variants)do
        local fits=true;for sid in pairs(variant)do if not inputs[sid]then fits=false end end;for sid in pairs(inputs)do if not variant[sid]then fits=false end end
        if fits then definition={input=variant,rate=definition.rate,workers=definition.workers};break end
       end
      end
      local matches=true;for sid in pairs(definition.input)do if not inputs[sid]then matches=false end end
      for sid in pairs(inputs)do if not definition.input[sid]then matches=false end end
      if matches and info.inputsComplete~=false then
       local name=id..'|'..output.sid;local available=info.status~='broken'and info.status~='disabled'and info.status~='no_power'and info.status~='dismantled'and info.status~='under_construction'and info.status~='invalid_inputs'
       g.recipes[name]={input=definition.input,output={[output.sid]=1},rate=definition.rate,workers=definition.workers,available=available,credit=0}
       for sid,n in pairs(definition.input)do g.demand[sid]=math.max(g.demand[sid]or 0,n*8)end
       g.demand[output.sid]=math.max(g.demand[output.sid]or 0,2)
      else g.unsupported=g.unsupported+1 end
     else g.unsupported=g.unsupported+1 end
    end end
   end
  end
 end
 for _,person in ipairs(characters)do
  local resident=method(person,'isResident');local group=groups[faction(person)]
  if group and resident and Native.key(resident)==city and method(person,'isDead')==false and method(person,'isPlayerCharacter')==false and not method(person,'isAnimal')then
   local data=person:getGameData()
   if(type(CharacterTypeEnum)=='table'and data and data.idata and data.idata['NPC class']==CharacterTypeEnum.OT_CIVILIAN)or group.observedWorkers[Native.key(person)]then group.population=group.population+1 end
  end
 end
 local results={}
 for ownerFaction,g in pairs(groups)do
  local adapter=Inventory.new(g.owners,world.gamedata.gamedataSID,root);local _,stock=adapter.snapshot();local total=0
  for sid,n in pairs(stock)do total=total+n;local data=world.gamedata.gamedataSID[sid];local base=data and data.idata and data.idata.value;if type(base)=='number'and base>0 and base<=2147483647 then g.prices[sid]=math.floor(base)end end
  local prior=B.coordinator and B.coordinator.region.state.cities[city..'|'..ownerFaction]
  local baseline=math.max(1,g.population,prior and prior.basePopulation or 0)
  g.demand=Requirements.calculate(g.recipes,g.population,baseline,g.construction)
  for sid in pairs(g.demand)do local data=world.gamedata.gamedataSID[sid];local base=data and data.idata and data.idata.value;if type(base)=='number'and base>0 and base<=2147483647 then g.prices[sid]=math.floor(base)end end
  local limits={};for sid in pairs(g.demand)do limits[sid]=(stock[sid]or 0)+adapter.capacity(sid,Rules.warehouseHeadroom)end
  local spec={nativeCity=city,stock=stock,limits=limits,capacity=total+Rules.warehouseHeadroom,population=g.population,basePopulation=math.max(1,g.population),cash=Rules.cityTreasury,
   recipes=g.recipes,demand=g.demand,prices=g.prices,consumption={},position={x=position.x,z=position.z}}
  results[#results+1]={city=city..'|'..ownerFaction,spec=spec,adapter=adapter,population=g.population,
   metadata={nativeCity=city,faction=ownerFaction,name=town:getKnownName(),machines=count(g.recipes),unsupported=g.unsupported,population=g.population,merchants=g.merchants,guardSafe=g.guardSafe,observedWorkers=g.observedWorkers}}
 end
 return results
end
function B.reindex()
 B.ownerIndex={};if not B.coordinator then return end
 for region,binding in pairs(B.coordinator.bindings)do
  for owner in binding.identity:gmatch('[^|]+')do B.ownerIndex[owner]=region end
  local meta=B.metadata[region];if meta then for merchant in pairs(meta.merchants or{})do B.ownerIndex[merchant]=region end end
 end
end
function B.mark_inventory(inventory)
 if B.busy or B.disabled or not B.coordinator then return end
 local owner=method(inventory,'getOwner');local key=owner and Native.key(owner)
 local region=key and B.ownerIndex[key]
 if not region then local merchant=method(owner,'getTrader');region=merchant and B.ownerIndex[Native.key(merchant)]end
 if not region then
  local town=method(owner,'getCurrentTownLocation')or method(owner,'getTown');local group=town and faction(owner)and(Native.key(town)..'|'..faction(owner))
  if group and B.coordinator.bindings[group]then region=group end
 end
 if not region then return end
 B.coordinator:mark_native_dirty(region)
 if not B.dirtyQueued[region]then B.dirtyQueue[#B.dirtyQueue+1]=region;B.dirtyQueued[region]=true end
end
function B.flush_dirty()
 if B.busy or B.disabled or not B.coordinator or #B.dirtyQueue==0 then return end
 local region=table.remove(B.dirtyQueue,1);B.dirtyQueued[region]=nil
 local binding=B.coordinator.bindings[region];local model=B.coordinator.region.state.cities[region];local meta=B.metadata[region]
 if not binding or not model or not meta or not model.online or not binding.nativeDirty then return end
 B.busy=true
 safe(function()
  local town=resolveTown(meta.nativeCity or region);if not town or method(town,'isActive')~=true then return end
  local player=getPlayerInterface();local seed=player and player:getAnyPlayerCharacter();if not seed then return end
  local owners={}
  for key in binding.identity:gmatch('[^|]+')do
   local h=seed:getHandle();h:fromString(key);local building=h:getBuilding()
   if not building or faction(building)~=meta.faction then B.coordinator:suspend(region,'inventory footprint changed during observation');return end
   local usable=method(building,'getUseableStuff');local inv=method(usable,'getInventory')or method(building,'getInventory')
   if type(BuildingFunction)=='table'and method(building,'getSpecialFunction')==BuildingFunction.BF_SHOP then local interface=method(building,'getInventoryInterface',false);inv=method(interface,'getInventory')or inv end
   if not inv then B.coordinator:suspend(region,'native inventory unavailable before unload');return end
   local object,storage=building,inv;owners[#owners+1]={getHandle=function()return object:getHandle()end,getInventory=function()return storage end}
  end
  local world=getGameWorld();local adapter=Inventory.new(owners,world.gamedata.gamedataSID,root);local identity,stock=adapter.snapshot()
  B.coordinator:refresh_native(region,identity,stock);B.nativeFlushes=(B.nativeFlushes or 0)+1
 end)
 B.busy=false
end
local function prepareOwnership(city,results)
 local present,identities={},{};local prior={}
 for _,r in ipairs(results)do present[r.city]=true;identities[r.city]=select(1,r.adapter.snapshot())end
 for key,meta in pairs(B.metadata)do if(meta.nativeCity or key)==city and B.coordinator.bindings[key]then prior[#prior+1]=key end end
 table.sort(prior);table.sort(results,function(a,b)return a.city<b.city end)
 -- Initial city budget is split once; a change of owner never issues new cats.
 for index,r in ipairs(results)do
  if #prior==0 then r.spec.cash=math.floor(Rules.cityTreasury/math.max(1,#results))+(index==1 and Rules.cityTreasury%math.max(1,#results)or 0)
  elseif not B.coordinator.bindings[r.city]then r.spec.cash=0 end
 end
 for _,r in ipairs(results)do if not B.coordinator.bindings[r.city]then
  for _,old in ipairs(prior)do local binding=B.coordinator.bindings[old]
   if binding and not present[old]and binding.identity==identities[r.city]then
    B.coordinator:rename_owner(old,r.city);B.metadata[r.city]=B.metadata[old];B.metadata[old]=nil;B.notices[old]=nil;present[old]=true;break
   end
  end
 end end
 local conflict=false;local newConflict=false
 for _,old in ipairs(prior)do local binding=B.coordinator.bindings[old]
  if binding then
   local model=B.coordinator.region.state.cities[old]
   if not present[old]or(not model.online and identities[old]~=binding.identity)then
    if not model.suspended then B.coordinator:suspend(old,'native inventory ownership/footprint changed');newConflict=true end;conflict=true
   elseif model.suspended and identities[old]==binding.identity then B.coordinator.region:atomic(function()B.coordinator.region.state.cities[old].suspended=false end)end
  end
 end
 if newConflict then print('[LEBRegional] OWNERSHIP_CONFLICT city='..city..' no inventories or city budgets duplicated')end
 return not conflict
end
function B.cycle(world,characters,towns)
 if B.disabled or B.busy then return end
 B.busy=true
 safe(function()
  local now=world:getTimeStamp_inGameHours():getTotalHours()
  if B.lastHour and now>=B.lastHour and now-B.lastHour<.25 then return end
  B.lastHour=now
  if not B.coordinator then B.coordinator=Coordinator.new(now)end
  local player=getPlayerInterface();local pc=player and player:getAnyPlayerCharacter();if not pc then return end
  local playerFaction=faction(pc);if not playerFaction then return end
  local observed={}
  for _,town in pairs(towns)do
   if method(town,'isActive')~=false then
    local cityId=Native.key(town);local results=scan(town,characters,world,playerFaction)
    if prepareOwnership(cityId,results)then for _,result in ipairs(results)do
     local city=result.city;observed[city]=true;B.metadata[city]=result.metadata
     local prior=B.notices[city];local status=B.coordinator:observe(city,result.spec,result.adapter,result.population);B.notices[city]=status
     local binding=B.coordinator.bindings[city]
     if binding and result.population>0 and next(result.spec.recipes)then binding.finiteOwned=true end
     if status=='conflict'and prior~='conflict'then print('[LEBRegional] CONFLICT city='..city..' automatic overwrites stopped')end
    end end
   end
  end
  for city in pairs(B.coordinator.bindings)do if not observed[city]then
   -- Absence from the loaded-character scan is not proof of unloading.
   local meta=B.metadata[city];local town=resolveTown(meta and meta.nativeCity or city)
   if town and method(town,'isActive')==false then B.coordinator:offline(city)end
  end end
  if LEBRestockGuard and type(LEBRestockGuard.set_managed)=='function'then
   for _,person in ipairs(characters)do local id=Native.key(person)
    if id and B.manages_trader_key(id)then LEBRestockGuard.set_managed(person,true)end
   end
  end
  local book=LEBIntel and LEBIntel.book
  local revision=book and book.state.cityLinkRevision or 0
  if B.routeRevision~=revision or B.routeRevision==nil then B.coordinator.region:set_links(book and book.state.cityLinks or{},Rules.requireObservedRoutes==true);B.routeRevision=revision end
  local result=B.coordinator.region:advance(now);B.catchupRemaining=result.remaining;B.cycles=B.cycles+1;B.reindex()
 end)
 B.reindex();B.busy=false
end
function B.reset()B.coordinator=nil;B.errors=0;B.cycles=0;B.lastHour=nil;B.routeRevision=nil;B.disabled=false;B.metadata={};B.notices={};B.ownerIndex={};B.dirtyQueue={};B.dirtyQueued={};B.busy=false;B.nativeFlushes=0 end
Events.on('PlayerInterface::_CONSTRUCTOR',B.reset)
Events.on('PlayerInterface::loadFromSerialise',function(_,data)
 B.reset()
 local ok,err=pcall(function()local blob=Store.read(data,KEY);if not blob or blob==''then return end;local state=Codec.decode(blob);assert(state.schema==1,'invalid regional save');if state.disabled then B.disabled=true;return end;B.coordinator=Coordinator.restore(state.coordinator);B.metadata=state.metadata or{};B.reindex()end)
 if not ok then B.disabled=true;print('[LEBRegional] LOAD_ERROR '..tostring(err))end
end)
Events.on('PlayerInterface::serialise',function(_,data)
 if B.disabled then
  Store.write(data,KEY,Codec.encode({schema=1,disabled=true}));return
 end
 if B.coordinator then local ok,err=pcall(function()Store.write(data,KEY,Codec.encode({schema=1,coordinator=B.coordinator:checkpoint(),metadata=B.metadata}))end)
  if not ok then
   B.disabled=true;print('[LEBRegional] SAVE_ERROR '..tostring(err))
   -- Never leave an old active ledger in a save after a failed checkpoint.
   Store.write(data,KEY,Codec.encode({schema=1,disabled=true}))
  end
 end
end)
-- Observer arguments may include destroyed/merged Items; never inspect them.
Events.on('Inventory::_NV__sectionAddItemCallback',function(inventory)safe(function()B.mark_inventory(inventory)end)end)
Events.on('Inventory::_NV__sectionRemoveItemCallback',function(inventory)safe(function()B.mark_inventory(inventory)end)end)
Events.on('Inventory::_NV__sectionUpdateItemCallback',function(inventory)safe(function()B.mark_inventory(inventory)end)end)
Events.on('Inventory::_NV_dropItem',function(inventory)safe(function()B.mark_inventory(inventory)end)end)
Events.on('GameWorld::charsUpdate',B.flush_dirty)
print('[LEBRegional] READY observed native machines only; offline rules and receipt-checked handoff; unvisited cities and new factories not initialized')
