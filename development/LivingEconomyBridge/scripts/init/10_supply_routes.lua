local Store=require('save_store')
-- Our local supply dispatcher: station -> carrier -> station/store/shop.
-- The shipment is always real native inventory; no timed/virtual delivery.
local Routes=require('supply_routes');local Native=require('native_industry');local Freight=require('native_freight');local Codec=require('state_codec');local Policy=require('production_policy')
local L={routes=Routes.new(),errors=0,blocked=false,cycles=0,moved=0,lastScan={endpoints={},workers={}}};_G.LEBLogistics=L
local KEY='LivingEconomyBridge.supply_routes.v1'
local function faction(o)local f=o:getFaction();return f and f.data and f.data.stringID end
local function near(a,b)local p,q=a:getPosition(),b:getPosition();local x,z=p.x-q.x,p.z-q.z;return x*x+z*z<=40*40 and math.abs(p.y-q.y)<8 end
local function resolve(id,kind)
 local pc=getPlayerInterface():getAnyPlayerCharacter();if not pc then return end
 local h=pc:getHandle();h:fromString(id)
 if kind=='worker'then return h:getCharacter()end
 return h:getBuilding()
end
local function inventory(building)local usable=building and building:getUseableStuff();return usable and usable:getInventory()end
local function reset()L.routes=Routes.new();L.blocked=false;L.cycles=0;L.moved=0;L.lastScan={endpoints={},workers={}} end
function L.reserved(id)return L.routes:reserved(id)end
local function advance(world)
 local catalog=world.gamedata.gamedataSID
 local now=type(world.getTimeStamp_inGameHours)=='function'and world:getTimeStamp_inGameHours():getTotalHours()or 0
 local ids={};for id in pairs(L.routes.state.routes)do ids[#ids+1]=id end;table.sort(ids)
 for _,id in ipairs(ids)do
  local r=L.routes.state.routes[id];local carrier=resolve(r.worker,'worker')
  local locked=LEBRegional and(LEBRegional.locked(r.city)or(r.phase=='pickup'and LEBRegional.locked(r.originCity or r.city)))
  if carrier and not locked then
   if carrier:isDead()then L.routes:finish(id,r.delivered,r.loaded-r.delivered,'stranded')
   elseif not carrier:isUnconcious()and not carrier:isKidnapped()and not carrier:isInCombatMode(true,true)then
    local endpoint=resolve(r.phase=='pickup'and r.origin or r.destination,'building')
    if endpoint and faction(carrier)==faction(endpoint)then
     if not near(carrier,endpoint)then
      if carrier:getMovement():isIdle()and carrier:getPermajobCount()==0 and(not r.nextMoveAt or now>=r.nextMoveAt)then carrier:addOrder(endpoint,TaskType.MOVE_ON_FREE_WILL,endpoint,true,false,endpoint:getPosition());r.nextMoveAt=now+1 end
     else
      r.nextMoveAt=nil
      local data=catalog[r.sid];local storage=inventory(endpoint);local bag=carrier:getInventory()
      if data and storage and bag then
       local amount,reason,fatal=0,nil,false
       if r.phase=='pickup'then
        local baseline=bag:countItems(data)
        local available=math.min(r.quantity,storage:countItems(data))
        if available==0 then L.routes:finish(id,0,0,'interrupted')else amount,reason,fatal=Freight.move(storage,bag,data,available)end
        if amount>0 then r.departedAt=now;L.routes:loaded(id,amount,baseline)elseif not fatal and reason=='empty'then L.routes:finish(id,0,0,'interrupted')end
       else
        if not r.reachedDestinationAt then r.reachedDestinationAt=now end
        local remaining=math.min(r.loaded-r.delivered,math.max(0,bag:countItems(data)-r.baseline))
        if remaining==0 then L.routes:finish(id,r.delivered,r.loaded-r.delivered,'delivered')
        else
         amount,reason,fatal=Freight.move(bag,storage,data,remaining)
         if amount>0 then
          -- A partial acceptance keeps the remaining real cargo on the carrier.
          r.delivered=r.delivered+amount
          if amount==remaining then L.routes:finish(id,r.delivered,r.loaded-r.delivered,'delivered')end
         end
        end
       end
       L.moved=L.moved+(amount or 0)
       if fatal then error('native freight stopped: '..tostring(reason))end
      end
     end
    end
   end
  end
 end
end
function L.cycle(world,characters,towns)
 if L.blocked then return end
 local ok,err=pcall(function()
  advance(world)
  if LEBIntel and LEBIntel.book then for _,receipt in ipairs(L.routes.state.history)do
   if receipt.intercity and receipt.phase=='delivered'and receipt.delivered>0 and receipt.departedAt and receipt.reachedDestinationAt and receipt.reachedDestinationAt>receipt.departedAt then
    LEBIntel.book:record_link(receipt.originCity,receipt.city,math.max(.25,receipt.reachedDestinationAt-receipt.departedAt))
   end
  end end
  local endpoints,workers,live={},{},{}
  for townID,town in pairs(towns)do
   local manager=town:getBuildingsManager()
   if manager and not(LEBRegional and LEBRegional.locked(townID))then for building in pairs(manager.buildingEntities)do
    local usable=building:getUseableStuff();local inv=usable and usable:getInventory()
    if inv then
    local owner=faction(building)
    local info=Native.describe(building);local fn=building:getSpecialFunction()
    if inv and owner and(info or fn==BuildingFunction.BF_RESOURCE_STORAGE or fn==BuildingFunction.BF_SHOP)then
     local snapshot=LEBSupplyRuntime.snapshot_inventory(inv)
     if snapshot.complete then
      local produces,needs={},{}
      if info then for _,out in ipairs(info.outputs)do if Policy.allows(out.sid)then produces[out.sid]=true end end;for _,input in ipairs(info.inputs)do if Policy.allows(input.sid)then needs[input.sid]=4 end end end
      local p=building:getPosition();local id=Native.key(building)
      live[id]=building
      endpoints[id]={stock=snapshot.stock,needs=needs,produces=produces,kind=info and'producer'or(fn==BuildingFunction.BF_SHOP and'shop'or'warehouse'),city=townID,cityName=town:getKnownName(),faction=owner,position={x=p.x,y=p.y,z=p.z},name=building:getName()}
     end
    end
    end
   end end
  end
  -- Stores/shops request actual observed producer outputs they can accept.
  local produced={}
  for _,source in pairs(endpoints)do local k=source.faction;produced[k]=produced[k]or{};for sid in pairs(source.produces)do produced[k][sid]=true end end
  for id,target in pairs(endpoints)do if target.kind~='producer'then
   local usable=live[id]:getUseableStuff()
   for sid in pairs(produced[target.faction]or{})do if usable:canHaveSomeOfThese(world.gamedata.gamedataSID[sid])then target.needs[sid]=4 end end
  end end
  for _,character in ipairs(characters)do
   local town=character:isResident();local city=town and Native.key(town)
   if city then for id,endpoint in pairs(endpoints)do if endpoint.city==city then
    local object=live[id]
    if object and Native.eligible(character,object,town)then workers[#workers+1]={id=Native.key(character),city=city,faction=faction(character)};break end
   end end end
  end
  L.lastScan={endpoints=endpoints,workers=workers}
  local created=L.routes:plan(endpoints,workers,{intercity=true});L.cycles=L.cycles+1
  if #created>0 then print('[LEBRoutes] PLANNED '..#created..' physical local shipments; no virtual stock')end
 end)
 if not ok then L.errors=L.errors+1;L.blocked=true;print('[LEBRoutes] BLOCKED '..tostring(err))end
end
Events.on('PlayerInterface::_CONSTRUCTOR',reset)
Events.on('PlayerInterface::loadFromSerialise',function(_,data)
 reset();local ok,result=pcall(function()local blob=Store.read(data,KEY);if blob and blob~=''then return Routes.restore(Codec.decode(blob))end end)
 if ok then if result then L.routes=result end else L.blocked=true;print('[LEBRoutes] LOAD_ERROR '..tostring(result))end
end)
Events.on('PlayerInterface::serialise',function(_,data)Store.write(data,KEY,Codec.encode(L.routes.state))end)
print('[LEBRoutes] READY physical intra/intercity same-faction dispatcher; native cargo receipts required; unloaded destinations wait; cross-faction trade and new construction not connected')
