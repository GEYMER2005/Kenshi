local Store=require('save_store')
local Compatibility=require('compatibility')
-- Experimental timer guard for observed merchant platoons, not all item creation.
-- Disabled by default until production/delivery integration is ready.
local Codec=require('state_codec')
local MANAGED_KEY='LivingEconomyBridge.managed_restock.v1'
local G={conflicts=0,version='0.3-dev',enabled=false,records={},pending={},errors=0,frames=0,pins=0,rollbacks=0}
_G.LEBRestockGuard=G
local KEY='LivingEconomyBridge.restock_guard.v1'
local HORIZON=24*365*10
local function log(s)print('[LEBRestockGuard] '..s)end
local function finite(n)return type(n)=='number'and n==n and n~=math.huge and n~=-math.huge end
local function checked(fn)
 local ok,err=pcall(fn)
 if not ok then G.errors=G.errors+1;if G.errors<=8 then log('ERROR '..tostring(err))end end
 return ok
end
local function prototype()
 local world=getGameWorld()
 return world and world.player and world.player.playerCharacters[1]
end
local function resolve(key,r)
 if not r.handle then
  local p=prototype();if not p then return nil end
  local h=p:getHandle();h:fromString(key);r.handle=h
 end
 return r.handle:getPlatoon()
end
function G.apply(key,r,platoon)
 local clock=platoon.traderInventoryRefreshTime;assert(clock,'merchant refresh clock unavailable')
 local current=clock:getTotalHours();assert(finite(current),'invalid merchant clock')
 local managed=r.managed and LEBRegional and type(LEBRegional.manages_trader_key)=='function'and LEBRegional.manages_trader_key(r.npcKey)
 local priority=managed and Compatibility.managedRestockPriority==true
 if r.pinned and r.lastPinned~=nil and current~=r.lastPinned then
  G.conflicts=G.conflicts+1;r.pinned=false
  if priority then
   -- Keep the competing timer as the value to restore when we release ownership.
   r.foreign=false;r.original=current;r.lastPinned=nil
   if G.conflicts<=8 then log('CONFLICT managed merchant timer changed; reclaiming scoped priority')end
  else
   r.foreign=true;log('CONFLICT merchant timer changed externally; leaving value untouched');return
  end
 end
 if priority then r.foreign=false end
 if r.foreign then return end
 if G.enabled or managed then
  if not r.pinned then r.original=current;r.lastPinned=current;r.pinned=true end
  local horizon=HORIZON
  if managed and type(LEBRegional.restock_horizon)=='function'then local n=LEBRegional.restock_horizon();if finite(n)and n>=24 and n<=HORIZON then horizon=n end end
  if clock:getHoursPassed()>-horizon/2 then
   clock:stampTime();clock:addHours(horizon);r.lastPinned=clock:getTotalHours();G.pins=G.pins+1
  end
 elseif r.pinned then
  clock:setTime(r.original);r.pinned=false;r.lastPinned=nil;G.rollbacks=G.rollbacks+1
 end
end
function G.set_managed(npc,enabled)
 return checked(function()
  assert(type(enabled)=='boolean','managed restock boolean required')
  local active=npc:getPlatoon();if not active or not active.me then return end
  G.track_character(npc,true)
  local key=active.me:getHandle():toString();local record=assert(G.records[key]);record.managed=enabled;record.npcKey=npc:getHandle():toString()
  G.apply(key,record,active.me)
 end)
end
function G.managed_snapshot()
 local records={}
 for key,r in pairs(G.records)do if r.managed then
  records[key]={npcKey=r.npcKey,lastPinned=r.lastPinned,original=r.original,foreign=r.foreign==true}
 end end
 return Codec.encode({schema=1,records=records})
end
function G.restore_managed(blob)
 if not blob or blob==''then return end
 local state=Codec.decode(blob);assert(state.schema==1 and type(state.records)=='table','invalid managed restock snapshot')
 local total=0
 for key,value in pairs(state.records)do
  total=total+1;assert(total<=10000,'managed trader limit')
  assert(type(key)=='string'and #key<=256 and key:match('^[%w_%-]+$')and type(value)=='table'and type(value.npcKey)=='string'and #value.npcKey<=256 and value.npcKey:match('^[%w_%-]+$'),'invalid managed trader identity')
  assert(value.lastPinned==nil or finite(value.lastPinned),'invalid managed merchant clock')
  assert(value.original==nil or finite(value.original),'invalid managed original clock')
  assert(value.foreign==nil or type(value.foreign)=='boolean','invalid foreign timer flag')
 end
 -- Validate the entire payload before touching a live guard record.
 for key,value in pairs(state.records)do
  local record=G.records[key]
  if not record and value.foreign then record={pinned=false,original=value.original};G.records[key]=record end
  if record then record.managed=true;record.npcKey=value.npcKey;record.lastPinned=value.lastPinned;record.foreign=value.foreign==true end
 end
end
function G.track_character(npc,knownMerchant)
 local active=npc:getPlatoon();if not active or not active.me then return false end
 if not knownMerchant and active:getIsTrader()~=true then return true end
 local h=active.me:getHandle();local key=h:toString();local r=G.records[key]
 if not r then
  local total=0;for _ in pairs(G.records)do total=total+1 end
  if total>=10000 then return true end
  r={handle=h,pinned=false};G.records[key]=r;log('TRACK platoon='..key..' mode='..(G.enabled and 'guard'or 'audit'))end
 G.apply(key,r,active.me);return true
end
function G.queue_character(npc,knownMerchant)
 local h=npc:getHandle();local key=h:toString()
 local count=0;for _ in pairs(G.pending)do count=count+1 end
 if count>=1024 and not G.pending[key]then return end
 G.pending[key]={handle=h,merchant=knownMerchant==true,attempts=0}
end
function G.observe()
 if type(InventoryGUI)~='table'or not InventoryGUI.isTradingForMoney_static()then return nil end
 local npc=InventoryGUI.getNPCTrader()
 if npc then
  local key=npc:getHandle():toString()
  if G.lastObserved==key and G.lastObservedFrame and G.frames-G.lastObservedFrame<15 then return nil end
  G.lastObserved=key;G.lastObservedFrame=G.frames;G.track_character(npc,true)
 end
 return nil
end
function G.tick()
 G.frames=G.frames+1
 if G.frames%15==0 then checked(G.observe)end
 if G.frames%300~=0 then return end
 local processed=0
 for key,pending in pairs(G.pending)do
  if processed>=8 then break end;processed=processed+1;pending.attempts=pending.attempts+1
  local done=false
  checked(function()local npc=pending.handle:getCharacter();done=npc~=nil and G.track_character(npc,pending.merchant)end)
  if done or pending.attempts>=12 then G.pending[key]=nil end
 end
 for key,r in pairs(G.records)do
  if G.enabled or r.pinned or r.managed then checked(function()local p=resolve(key,r);if p then G.apply(key,r,p)end end)end
 end
end
function G.set_enabled(value)
 assert(type(value)=='boolean','boolean required');G.enabled=value
 for key,r in pairs(G.records)do checked(function()local p=resolve(key,r);if p then G.apply(key,r,p)end end)end
 log('MODE '..(value and 'guard observed merchant timers'or 'audit; restoring tracked timers'))
end
function G.snapshot()
 local rows={'LEB_RESTOCK_1\t'..(G.enabled and '1'or '0')};local keys={}
 for key,r in pairs(G.records)do if r.pinned then keys[#keys+1]=key end end;table.sort(keys)
 assert(#keys<=10000,'too many guarded platoons')
 for _,key in ipairs(keys)do
  local r=G.records[key];assert(key:match('^[%w_%-]+$')and finite(r.original),'invalid guard record')
  rows[#rows+1]=key..'\t'..string.format('%.17g',r.original)
 end
 return table.concat(rows,'\n')..'\n'
end
function G.restore(blob)
 assert(type(blob)=='string'and #blob<1024*1024,'invalid guard snapshot')
 if blob==''then G.enabled=false;G.records={};G.pending={};return end
 local enabled,body=blob:match('^LEB_RESTOCK_1\t([01])\n(.*)$');assert(enabled,'unsupported guard snapshot')
 local records={};local count=0
 for row in body:gmatch('[^\n]+')do
  local key,value=row:match('^([%w_%-]+)\t([^\t]+)$');value=tonumber(value)
  assert(key and finite(value)and not records[key],'invalid guard row')
  records[key]={original=value,pinned=true};count=count+1;assert(count<=10000,'too many guard rows')
 end
 G.records=records;G.pending={};G.enabled=enabled=='1';G.lastObserved=nil;G.lastObservedFrame=nil
end
function G.report()
 local n,pending=0,0;for _,r in pairs(G.records)do n=n+1;if r.pinned then pending=pending+1 end end
 log('STATUS version='..G.version..' enabled='..tostring(G.enabled)..' tracked='..n..' pinned='..pending..' pins='..G.pins..' rollbacks='..G.rollbacks..' errors='..G.errors)
end
if type(Events)=='table'and type(Events.on)=='function'then
 -- Observations must not sit behind a numeric price interceptor.
 Events.on('InventoryGUI::addTradePartner',function()checked(G.observe)end)
 Events.on('ShopTrader::_CONSTRUCTOR',function(_,npc)if npc then checked(function()G.queue_character(npc,true)end)end;return nil end)
 Events.on('Character::_NV_init',function(npc)checked(function()G.queue_character(npc,false)end)end)
 Events.on('Character::_NV_loadFromSerialisePostCreationStage',function(npc)checked(function()G.queue_character(npc,false)end)end)
 Events.on('GameWorld::charsUpdate',G.tick)
 Events.on('PlayerInterface::serialise',function(_,data)checked(function()Store.write(data,KEY,G.snapshot());Store.write(data,MANAGED_KEY,G.managed_snapshot())end)end)
 Events.on('PlayerInterface::loadFromSerialise',function(_,data)
  G.records={};G.pending={};G.enabled=false
  if not checked(function()G.restore(Store.read(data,KEY)or '');G.restore_managed(Store.read(data,MANAGED_KEY))end)then
   G.records={};G.pending={};G.enabled=false
  end
 end)
 Events.on('PlayerInterface::_CONSTRUCTOR',function()G.records={};G.pending={};G.enabled=false;G.lastObserved=nil;G.lastObservedFrame=nil end)
 log('READY audit plus scoped regional merchant guard; unrelated/new-item merchants unaffected; native spawning not globally blocked')
end
