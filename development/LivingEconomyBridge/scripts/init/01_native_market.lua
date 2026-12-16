local Store=require('save_store')
local Compatibility=require('compatibility')
-- LivingEconomyBridge native market adapter v0.7.0-dev (experimental).
-- Price pressure comes from the actual NPC inventory, not the demonstration model.
-- No direct edits to GameData, money, item quantities, or vanilla vendor multipliers.
local M = {version='0.7.1-dev', enabled=true, markets={}, requests=0, overrides=0, errors=0, changes=0, saved=0, restored=0}
_G.KenshiNativeMarket = M
local busy=false
local function log(s) print('[LivingEconomyNative] '..tostring(s)) end
local function finite(n) return type(n)=='number' and n==n and n~=math.huge and n~=-math.huge end

-- All physical item categories, including equipment, tools and medical supplies.
-- Quality/condition remain part of the base value supplied by the game.
-- Currency is excluded: pricing money would create recursive economic effects.
function M.eligible(item)
  return not(type(ItemFunction)=='table' and ItemFunction.ITEM_MONEY~=nil and item.itemFunction==ItemFunction.ITEM_MONEY)
end

local SAVE_KEY='LivingEconomyBridge.market_state.v1'
local function escape(s) return (s:gsub('[^%w_.%-]',function(c)return string.format('%%%02X',string.byte(c))end)) end
local function unescape(s)
  assert(not s:gsub('%%%x%x',''):find('%%'),'invalid escape')
  return (s:gsub('%%(%x%x)',function(h)return string.char(tonumber(h,16))end))
end
function M.snapshot()
  local keys={};for key in pairs(M.markets)do keys[#keys+1]=key end;table.sort(keys)
  assert(#keys<=100000,'market limit exceeded')
  local out={'LEB_MARKETS_1'}
  for _,key in ipairs(keys)do
    local e=M.markets[key]
    out[#out+1]=table.concat({escape(e.trader),escape(e.sid),tostring(e.initial),tostring(e.stock)},'\t')
  end
  local blob=table.concat(out,'\n')..'\n';assert(#blob<=8*1024*1024,'market snapshot too large');return blob
end
function M.restore(blob)
  assert(type(blob)=='string' and #blob<=8*1024*1024,'invalid snapshot')
  if blob=='' then M.markets={};return end
  assert(blob:sub(1,14)=='LEB_MARKETS_1\n','unsupported market snapshot')
  local restored={};local count=0
  for row in blob:sub(15):gmatch('[^\n]+')do
    local owner,sid,initial,stock=row:match('^([^\t]+)\t([^\t]+)\t(%d+)\t(%d+)$')
    assert(owner and sid,'malformed market row')
    owner,sid=unescape(owner),unescape(sid);initial,stock=tonumber(initial),tonumber(stock)
    assert(#owner>0 and #sid>0 and initial<=2147483647 and stock<=2147483647,'invalid market row')
    local key=owner..'|'..sid;assert(not restored[key],'duplicate market row')
    restored[key]={trader=owner,sid=sid,initial=initial,stock=stock};count=count+1;assert(count<=100000,'market limit exceeded')
  end
  M.markets=restored;M.restored=M.restored+1
end
function M.save_world(_,data)
  local ok,err=pcall(function()Store.write(data,SAVE_KEY,M.snapshot());M.saved=M.saved+1 end)
  if not ok then M.errors=M.errors+1;log('SAVE_ERROR '..tostring(err))else log('SAVED market state in world GameData')end
end
function M.load_world(_,data)
  local ok,err=pcall(function()M.restore(Store.read(data,SAVE_KEY) or '')end)
  if not ok then M.enabled=false;M.markets={};M.errors=M.errors+1;log('LOAD_ERROR pricing disabled: '..tostring(err))
  else M.enabled=true;log('RESTORED world market state; existing baselines retained')end
end

function M.factor(initial, stock)
  local target=math.max(10, initial)
  return math.max(0.70, math.min(1.50, 1 + 0.50*(initial-stock)/target))
end

-- Preserve the verified stock curve; add upstream input pressure only when
-- an observed regional producer supplies a validated factor for this city.
function M.multiplier(entry,npc,sid)
 local multiplier=M.factor(entry.initial,entry.stock)
 if LEBRegional and type(LEBRegional.price_factor)=='function'and require('production_policy').allows(sid)then
  local pressure=LEBRegional.price_factor(npc,sid)
  if finite(pressure)and pressure>=1 then multiplier=math.min(5,multiplier*math.min(5,pressure))end
 end
 return multiplier
end

function M.price(item, isPlayer, defaultVal)
  M.requests=M.requests+1
  if busy or not M.enabled or item==nil or not finite(defaultVal) or defaultVal<=0 then return nil end
  busy=true
  local ok,value=pcall(function()
    if type(InventoryGUI)~='table' then return nil end
    local tradeOwner=InventoryGUI.isTradingForMoney_static()
    if tradeOwner==nil then return nil end
    -- ShopTrader and travelling traders use the same actual trade-owner path.
    if not M.eligible(item) then return nil end
    local data=item:getGameData()
    if data==nil or type(data.stringID)~='string' or data.stringID=='' then return nil end
    -- ShopTrader owns the shop's aggregate stock. NPC Character owns clothing/
    -- personal supplies and is not a reliable source of shop stock.
    -- ShopTrader is a transient aggregate object. Price history belongs to the
    -- saved NPC identity; never key persistence by an ephemeral trade window.
    local npc=InventoryGUI.getNPCTrader()
    if npc==nil then return nil end
    local owner=npc:getHandle():toString()
    local inv=tradeOwner:getInventory()
    if inv==nil then return nil end
    local stock=inv:countItems(data)
    if not finite(stock) or stock<0 or stock>2147483647 or stock~=math.floor(stock) then return nil end
    local key=owner..'|'..data.stringID
    local entry=M.markets[key]
    if not entry then
      entry={initial=stock, stock=stock, sid=data.stringID, trader=owner}
      M.markets[key]=entry
      log('TRACK owner='..owner..' sid='..data.stringID..' stock='..stock..' base='..defaultVal..' source=trade-owner function='..tostring(item.itemFunction))
    elseif entry.stock~=stock then
      entry.stock=stock; M.changes=M.changes+1
      log('STOCK owner='..owner..' sid='..data.stringID..' initial='..entry.initial..' current='..stock..' factor='..M.factor(entry.initial,stock)..' base='..defaultVal)
    end
    local multiplier=M.multiplier(entry,npc,data.stringID)
    -- Claim valid trade quotes even at neutral pressure, so a later Lua
    -- override cannot take over only some points of our stock curve.
    if multiplier==1 then return Compatibility.pricePriority and defaultVal or nil end
    local adjusted=math.max(1, math.min(2147483647, math.floor(defaultVal*multiplier+0.5+1e-9)))
    if adjusted~=defaultVal then M.overrides=M.overrides+1 end
    return adjusted
  end)
  busy=false
  if not ok then
    M.errors=M.errors+1
    if M.errors<=8 then log('ERROR '..tostring(value)) end
    return nil
  end
  return value
end

function M.report()
  log('STATUS version='..M.version..' enabled='..tostring(M.enabled)..' requests='..M.requests..' overrides='..M.overrides..' stock_changes='..M.changes..' errors='..M.errors..' saved='..M.saved..' restored='..M.restored..' finite_world=NOT_CONNECTED')
end

function M.reset()
  M.markets={};M.enabled=true;busy=false
  log('Market observations reset for a different world/session')
end

if type(Events)=='table' and type(Events.on)=='function' then
  require('price_hook').install()
  Events.on('PlayerInterface::serialise', M.save_world)
  Events.on('PlayerInterface::loadFromSerialise', M.load_world)
  Events.on('PlayerInterface::_CONSTRUCTOR', function() M.reset() end)
  Events.on('Character::changeSlaveOwner', function(character,newOwner)
    local ok,err=pcall(function()log('PERSON_OWNER character='..character:getHandle():toString()..' owner='..newOwner:toString()..' pricing=NOT_CONNECTED')end)
    if not ok then M.errors=M.errors+1;log('PERSON_OWNER_ERROR '..tostring(err))end
  end)
  log('READY v0.7.1-dev physical stock prices plus observed regional input pressure; persisted baselines; vanilla restock and person prices not replaced.')
else
  log('ERROR Events.on unavailable; no price hook registered')
end

