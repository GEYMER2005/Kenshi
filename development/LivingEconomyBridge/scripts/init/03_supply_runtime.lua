local Store=require('save_store')
-- Live engine observations and save integration for finite_supply.
-- Native quantities are authoritative. Observation is NOT authorization to mint.
local Codec=require('state_codec')
local Supply=require('finite_supply')
local Bulletin=require('market_bulletin')
local R={version='0.3-dev',engine=nil,dirty=true,frames=0,lastSample=-15,stationSamples={},errors=0}
_G.LEBSupplyRuntime=R
local KEY='LivingEconomyBridge.supply_runtime.v1'
local function fresh()return{schema=1,markets={},production={},people={},events={},nextEvent=1,counters={snapshots=0,stockChanges=0,crafted=0,ownership=0,work=0,craftEvents=0},truncated=false}end
R.state=fresh()
local function log(s)print('[LEBSupply] '..s)end
local function finite(n)return type(n)=='number'and n==n and n~=math.huge and n~=-math.huge end
local function identifier(s)return type(s)=='string'and #s>0 and #s<=512 end
local function count(t)local n=0;for _ in pairs(t)do n=n+1 end;return n end
local function checked(fn)
 local ok,err=pcall(fn)
 if not ok then R.errors=R.errors+1;if R.errors<=8 then log('ERROR '..tostring(err):sub(1,350))end end
 return ok
end
local function event(kind,fields)
 fields.kind=kind;fields.sequence=R.state.nextEvent;R.state.nextEvent=R.state.nextEvent+1
 local events=R.state.events;events[#events+1]=fields
 if #events>256 then table.remove(events,1)end
end
local function handle(object)return object:getHandle():toString()end
function R.snapshot_inventory(inv)
 local stock,names,functions={}, {},{};local complete=true
 local list=inv:getAllItems();local length=type(list)=='table'and #list or list:size()
 if length>4096 then complete=false;length=4096 end
 for i=1,length do
  local item=list[i];local data=item and item:getGameData();local sid=data and data.stringID
  if identifier(sid)then
   if stock[sid]==nil then
    local quantity=inv:countItems(data)
    if finite(quantity)and quantity>=0 and quantity==math.floor(quantity)and quantity<=2147483647 then
     stock[sid]=quantity;names[sid]=tostring(data.name or ''):sub(1,200);functions[sid]=item.itemFunction
    else complete=false end
   end
  else complete=false end
 end
 local cash=inv:getMoney();if not finite(cash)or cash<0 then cash=nil end
 return{stock=stock,names=names,functions=functions,cash=cash,complete=complete}
end
function R.observe_trade()
 local owner=InventoryGUI.isTradingForMoney_static();local npc=InventoryGUI.getNPCTrader()
 if not owner or not npc then return end
 local ownerId=handle(npc);if not identifier(ownerId)then return end
 if not R.state.markets[ownerId]and count(R.state.markets)>=512 then R.state.truncated=true;return end
 local inv=owner:getInventory();if not inv then return end
 local snapshot=R.snapshot_inventory(inv);R.state.counters.snapshots=R.state.counters.snapshots+1
 if not snapshot.complete then R.state.truncated=true;event('incomplete_inventory',{owner=ownerId});return end
 local previous=R.state.markets[ownerId]
 if previous then
  local goods={};for sid in pairs(previous.stock)do goods[sid]=true end;for sid in pairs(snapshot.stock)do goods[sid]=true end
  for sid in pairs(goods)do
   local before,after=previous.stock[sid]or 0,snapshot.stock[sid]or 0
   if before~=after then
    R.state.counters.stockChanges=R.state.counters.stockChanges+1
    event('native_stock_change',{owner=ownerId,sid=sid,before=before,after=after,delta=after-before,provenance='not yet established'})
   end
  end
 else event('market_discovered',{owner=ownerId,initialization='observed existing inventory; not newly issued goods'})end
 -- Retain bounded item labels even when the last stack has disappeared.
 if previous and type(previous.names)=='table'then
  local labels=count(snapshot.names)
  for sid,name in pairs(previous.names)do
   if snapshot.names[sid]==nil and labels<4096 then snapshot.names[sid]=name;labels=labels+1 end
  end
 end
 -- Bounded pure Lua data only: no native pointers survive a frame or a save.
 R.state.markets[ownerId]=snapshot
end
function R.crafted(building,item)
 -- The SDK invokes this callback AFTER native addFinishedCraftItem. The
 -- incoming Item may have merged into a stack and been destroyed. Never read it.
 local producer=handle(building);if not identifier(producer)then return end
 if not R.state.production[producer]and count(R.state.production)>=512 then R.state.truncated=true;return end
 local station=R.state.production[producer]
 if not station then station={outputs={},workObserved=0};R.state.production[producer]=station end
 station.craftEvents=(station.craftEvents or 0)+1
 R.state.counters.craftEvents=R.state.counters.craftEvents+1
 event('native_craft_callback',{producer=producer,quantityVerified=false,inputsVerified=false})
 R.dirty=true
end
-- Net station inventory changes are evidence, never automatic mint authority.
function R.observe_station(building,producer,station)
 local last=R.stationSamples[producer]
 if last and R.frames-last<60 then return end
 R.stationSamples[producer]=R.frames
 if type(building.getInventory)~='function'then return end
 local inventory=building:getInventory();if not inventory then return end
 local snapshot=R.snapshot_inventory(inventory)
 if not snapshot.complete then R.state.truncated=true;return end
 local prior=station.inventorySnapshot
 if prior then
  local goods={};for sid in pairs(prior.stock)do goods[sid]=true end;for sid in pairs(snapshot.stock)do goods[sid]=true end
  for sid in pairs(goods)do
   local before,after=prior.stock[sid]or 0,snapshot.stock[sid]or 0
   if before~=after then event('native_station_stock_change',{producer=producer,sid=sid,before=before,after=after,delta=after-before,inputsVerified=false,provenance='net change during station activity; manual movement not excluded'})end
  end
 end
 station.inventorySnapshot=snapshot
end
function R.work(building,worker,amount)
 if not finite(amount)or amount<=0 then return end
 local producer=handle(building);local station=R.state.production[producer]
 if not station then
  if count(R.state.production)>=512 then R.state.truncated=true;return end
  station={outputs={},workObserved=0};R.state.production[producer]=station
 end
 station.workObserved=station.workObserved+amount;R.state.counters.work=R.state.counters.work+1
 checked(function()R.observe_station(building,producer,station)end)
 -- Work is evidence of activity, not proof of a produced quantity or input cost.
end
function R.person(character,newOwner)
 if not character or not newOwner then return end
 local person,owner=handle(character),newOwner:toString()
 if not identifier(person)or not identifier(owner)then return end
 if not R.state.people[person]and count(R.state.people)>=4096 then R.state.truncated=true;return end
 local prior=R.state.people[person];R.state.people[person]={owner=owner,dead=prior and prior.dead or false}
 R.state.counters.ownership=R.state.counters.ownership+1
 event('native_person_owner',{person=person,previous=prior and prior.owner or 'unknown',owner=owner,priceVerified=false})
end
function R.person_died(character)
 local person=handle(character);if not identifier(person)then return end
 local record=R.state.people[person]
 if not record then
  if count(R.state.people)>=4096 then R.state.truncated=true;return end
  record={owner='unknown'};R.state.people[person]=record
 end
 if record.dead then return end
 record.dead=true;event('native_person_died',{person=person,carriedItemsAccounted=false})
end
function R.attach_engine(engine)
 assert(type(engine)=='table'and type(engine.verify)=='function','finite supply engine required');engine:verify()
 R.engine=engine;log('Finite ledger attached explicitly; native movement is still externally controlled')
end
function R.save(_,data)
 if R.dirty then checked(R.observe_trade);R.dirty=false end
 local payload={schema=1,observations=R.state,engine=R.engine and R.engine:checkpoint()or false}
 Store.write(data,KEY,Codec.encode(payload))
end
function R.load(_,data)
 local blob=Store.read(data,KEY)
 if not blob or blob==''then R.state=fresh();R.engine=nil;R.stationSamples={};R.lastSample=-15;R.frames=0;R.dirty=true;return end
 local payload=Codec.decode(blob)
 assert(type(payload)=='table'and payload.schema==1 and type(payload.observations)=='table','invalid supply save')
 local s=payload.observations
 assert(s.schema==1 and type(s.markets)=='table'and type(s.production)=='table'and type(s.people)=='table'and type(s.events)=='table'and type(s.counters)=='table','invalid observations')
 assert(count(s.markets)<=512 and count(s.production)<=512 and count(s.people)<=4096 and #s.events<=256,'oversized supply save')
 assert(finite(s.nextEvent)and s.nextEvent>=1 and s.nextEvent==math.floor(s.nextEvent),'invalid event sequence')
 for owner,snapshot in pairs(s.markets)do
  assert(identifier(owner)and type(snapshot)=='table'and type(snapshot.stock)=='table','invalid market snapshot')
  for sid,quantity in pairs(snapshot.stock)do assert(identifier(sid)and finite(quantity)and quantity>=0 and quantity==math.floor(quantity),'invalid saved stock')end
 end
 local function natural(n)return finite(n)and n>=0 and n==math.floor(n)and n<=9007199254740991 end
 if s.counters.craftEvents==nil then s.counters.craftEvents=0 end
 for _,key in ipairs({'snapshots','stockChanges','crafted','ownership','work','craftEvents'})do assert(natural(s.counters[key]),'invalid counter')end
 assert(type(s.truncated)=='boolean','invalid truncation flag')
 for owner,snapshot in pairs(s.markets)do
  assert(count(snapshot.stock)<=4096 and type(snapshot.names)=='table'and type(snapshot.functions)=='table'and snapshot.complete==true,'invalid market metadata')
  assert(count(snapshot.names)<=4096 and count(snapshot.functions)<=4096,'oversized market metadata')
  for sid,name in pairs(snapshot.names)do assert(identifier(sid)and type(name)=='string'and #name<=200,'invalid saved label')end
  assert(snapshot.cash==nil or(finite(snapshot.cash)and snapshot.cash>=0),'invalid market money')
  for sid,quantity in pairs(snapshot.stock)do
   assert(quantity<=2147483647 and type(snapshot.names[sid])=='string'and #snapshot.names[sid]<=200,'invalid stock metadata')
   assert(snapshot.functions[sid]==nil or finite(snapshot.functions[sid]),'invalid item function')
  end
 end
 for producer,station in pairs(s.production)do
  assert(identifier(producer)and type(station)=='table'and type(station.outputs)=='table'and count(station.outputs)<=128,'invalid station')
  assert(finite(station.workObserved)and station.workObserved>=0,'invalid work amount')
  assert(station.craftEvents==nil or natural(station.craftEvents),'invalid craft count')
  if station.inventorySnapshot~=nil then
   local snap=station.inventorySnapshot
   assert(type(snap)=='table'and snap.complete==true and type(snap.stock)=='table'and count(snap.stock)<=4096,'invalid station snapshot')
   for sid,n in pairs(snap.stock)do assert(identifier(sid)and natural(n)and n<=2147483647,'invalid station stock')end
  end
  for sid,quantity in pairs(station.outputs)do assert(identifier(sid)and natural(quantity),'invalid production output')end
 end
 for person,record in pairs(s.people)do
  assert(identifier(person)and type(record)=='table'and identifier(record.owner),'invalid person')
  assert(record.dead==nil or type(record.dead)=='boolean','invalid person status')
 end
 assert(count(s.events)==#s.events,'sparse event history')
 local previous=0
 for _,record in ipairs(s.events)do
  assert(type(record)=='table'and identifier(record.kind)and natural(record.sequence)and record.sequence>previous and record.sequence<s.nextEvent,'invalid event history')
  previous=record.sequence
 end
 local engine=payload.engine and Supply.restore(payload.engine)or nil
 R.state=s;R.engine=engine;R.stationSamples={};R.lastSample=-15;R.frames=0;R.dirty=true
 log('RESTORED supply observations; finite_ledger='..tostring(engine~=nil))
end
function R.bulletin()
 local baseline=type(KenshiNativeMarket)=='table'and KenshiNativeMarket.markets or{}
 local report=Bulletin.build(R.state.markets,baseline,5)
 log('CARAVAN BULLETIN: last observed stocks; recheck before travelling. No delivery or profit guaranteed.')
 if #report==0 then log('No observed shortage below half the initial stock.')end
 for _,need in ipairs(report)do
  log('RUMOR '..need.status..' item='..tostring(need.name)..' market='..need.owner..' stock='..need.stock..' initial='..need.reference)
  if need.lead then log('TRADE LEAD market='..need.lead.owner..' last_seen_stock='..need.lead.observedStock..' possible_quantity='..need.lead.maximumObservedSupply..' arrival_not_verified')end
 end
 return report
end
function R.report()
 log('STATUS version='..R.version..' markets='..count(R.state.markets)..' producers='..count(R.state.production)..' stock_changes='..R.state.counters.stockChanges..' craft_events='..R.state.counters.craftEvents..' historical_output='..R.state.counters.crafted..' persons='..count(R.state.people)..' errors='..R.errors..' ledger='..tostring(R.engine~=nil)..' truncated='..tostring(R.state.truncated))
end
if type(Events)=='table'and type(Events.on)=='function'then
 Events.on('InventoryGUI::addTradePartner',function()R.dirty=true end)
 Events.on('InventoryGUI::removeTradePartner',function()R.dirty=true end)
 Events.on('Inventory::buyItem',function()R.dirty=true;return nil end)
 Events.on('Inventory::_NV__sectionAddItemCallback',function()R.dirty=true end)
 Events.on('Inventory::_NV__sectionRemoveItemCallback',function()R.dirty=true end)
 Events.on('Inventory::_NV__sectionUpdateItemCallback',function()R.dirty=true end)
 Events.on('GameWorld::charsUpdate',function()
  R.frames=R.frames+1
  if (R.dirty and R.frames-R.lastSample>=15)or R.frames%300==0 then R.dirty=false;R.lastSample=R.frames;checked(R.observe_trade)end
 end)
 Events.on('CraftingBuilding::addFinishedCraftItem',function(building,item)checked(function()R.crafted(building,item)end)end)
 Events.on('CraftingBuilding::_NV_operate',function(building,worker,amount)checked(function()R.work(building,worker,amount)end)end)
 Events.on('ProductionBuilding::_NV_operate',function(building,worker,amount)checked(function()R.work(building,worker,amount)end)end)
 Events.on('Character::changeSlaveOwner',function(character,owner)checked(function()R.person(character,owner)end)end)
 Events.on('Character::declareDead',function(character)checked(function()R.person_died(character)end)end)
 Events.on('Character::eatItem',function()R.dirty=true end)
 Events.on('PlayerInterface::serialise',function(self,data)checked(function()R.save(self,data)end)end)
 Events.on('PlayerInterface::loadFromSerialise',function(self,data)
  if not checked(function()R.load(self,data)end)then R.state=fresh();R.engine=nil;R.stationSamples={};R.lastSample=-15;R.frames=0;R.dirty=true end
 end)
 Events.on('PlayerInterface::_CONSTRUCTOR',function()R.state=fresh();R.engine=nil;R.stationSamples={};R.lastSample=-15;R.frames=0;R.dirty=true end)
 log('READY native stock/production/ownership observation and world save integration; automatic issuance disabled')
end
