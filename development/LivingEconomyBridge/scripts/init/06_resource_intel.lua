local Store=require('save_store')
local Intel=require('resource_intel');local Codec=require('state_codec')
local NativeIndustry=require('native_industry')
local A={book=Intel.new(),context=nil,offer=nil,launcher=nil,message='',catalogLoaded=false,errors=0}
_G.LEBIntel=A
local KEY='LivingEconomyBridge.resource_intel.v1'
local function safe(fn)local ok,value=xpcall(fn,function(err)return debug.traceback(tostring(err),2)end);if not ok then A.errors=A.errors+1;if A.errors<=8 then print('[LEBIntel] ERROR '..tostring(value))end end;return ok,value end
local function handle(o)return o:getHandle():toString()end
local function valid_id(v)return type(v)=='string'and #v>0 and #v<=512 end
local function city_of(o)
 local town=o and type(o.getCurrentTownLocation)=='function'and o:getCurrentTownLocation()or nil
 if not town and o and type(o.isResident)=='function'then town=o:isResident()end
 if not town and o and type(o.getTown)=='function'then town=o:getTown()end
 if not town and o and type(o.getPlatoon)=='function'then local active=o:getPlatoon();town=active and active.me and active.me._homeTown end
 if not town and type(InventoryGUI)=='table'and type(InventoryGUI.getTradingTown)=='function'then town=InventoryGUI.getTradingTown()end
 if not town then return nil end
 local key=handle(town)
 if not valid_id(key)or key=='0-0-0-0-0'then
  local data=type(town.getGameData)=='function'and town:getGameData()or nil
  key=data and data.stringID
 end
 if not valid_id(key)then return nil end
 return town,key,town:getKnownName()
end
function A.ensure_catalog()
 if A.catalogLoaded then return end
 safe(function()
  local world=getGameWorld();local data=world and world.gamedata
  if not data or not data.gamedataSID or type(itemType)~='table'then return end
  local allowed={};for _,name in ipairs({'ITEM','WEAPON','ARMOUR','CROSSBOW','CONTAINER','LIMB_REPLACEMENT','BLUEPRINT','MAP_ITEM'})do if itemType[name]~=nil then allowed[itemType[name]]=true end end
  local found=0
  -- Avoid iterating native GameData pointers for unrelated record types.
  -- Canonical SID lookup also respects another mod's override of a base item.
  for sid in pairs(require('vanilla_products'))do
   local entry=data.gamedataSID[sid]
   if entry and entry.stringID==sid and allowed[entry.type]then A.book:resource(sid,entry.name);found=found+1 end
  end
  A.catalogLoaded=found>0
 end)
end
function A.scan_station(building,learn)
 local town,city,name=city_of(building);if not town then return end
 local info=NativeIndustry.describe(building);if not info then return end
 for _,data in ipairs(info.outputs)do
 local sid=data.sid;if valid_id(sid)then
 A.book:resource(sid,data.name)
 local planned
 local regional=LEBRegional;local owner=type(building.getFaction)=='function'and building:getFaction();local factionId=owner and owner.data and owner.data.stringID
 local model=regional and regional.coordinator and factionId and regional.coordinator.region.state.cities[city..'|'..factionId]
 if model then
  local recipe=model.recipes[handle(building)..'|'..sid]
  if recipe then local workers=0;for _,r in pairs(model.recipes)do workers=workers+r.workers end
   planned=recipe.available==false and 0 or recipe.rate*(recipe.output[sid]or 0)*math.min(1,model.population/model.basePopulation,workers>0 and model.population/workers or 0)
  end
 end
 A.book:record(sid,city,name,{producer=handle(building),status=info.status,plannedRate=planned,evidence='production building output definition; measured native throughput unverified'})
 if learn then
  local player=getPlayerInterface();local characters=player and player.playerCharacters
  if characters then
   local length=type(characters)=='table'and #characters or characters:size()
   for i=1,math.min(256,length)do
    local _,place=city_of(characters[i]);if place==city then A.book:learn(sid,city,'exploration');break end
   end
  end
 end
 end end
end
-- A city dossier is shared by all local merchants, not tied to one shop.
function A.scan_town(town)
 if town and type(town.isActive)=='function'and town:isActive()==false then return end
 local manager=town and town:getBuildingsManager();if not manager then return end
 local city,name=handle(town),town:getKnownName();local stock,names,seen={}, {},{}
 local function inventory(inv)
  if not inv or not LEBSupplyRuntime or not LEBSupplyRuntime.snapshot_inventory then return end
  local snap=LEBSupplyRuntime.snapshot_inventory(inv);if not snap.complete then return end
  for sid,n in pairs(snap.stock)do stock[sid]=(stock[sid]or 0)+n;names[sid]=snap.names[sid]end
 end
 local function stock_key(root,inv)
  if type(root.getHandle)=='function'then return 'owner:'..handle(root)end
  return inv
 end
 local n=0
 for building in pairs(manager.buildingEntities)do
  n=n+1;if n>4096 then break end
  safe(function()
   A.scan_station(building,false)
   if type(BuildingFunction)=='table'and type(building.getSpecialFunction)=='function'and building:getSpecialFunction()==BuildingFunction.BF_SHOP then
    -- false prevents creating a shop/inventory merely to inspect it.
    local root=type(building.getInventoryInterface)=='function'and building:getInventoryInterface(false)
    if root and type(root.getInventory)=='function'then local inv=root:getInventory();local key=inv and stock_key(root,inv);if key and not seen[key]then seen[key]=true;inventory(inv)end end
   end
  end)
 end
 -- Include the currently opened shop, even if another mod moves its trader.
 local npc=type(InventoryGUI)=='table'and InventoryGUI.getNPCTrader and InventoryGUI.getNPCTrader()
 local place
 if npc then local _,where=city_of(npc);place=where end
 if place==city and InventoryGUI.isTradingForMoney_static then
  local root=InventoryGUI.isTradingForMoney_static();local inv=root and type(root.getInventory)=='function'and root:getInventory()
  local key=inv and stock_key(root,inv);if key and not seen[key]then seen[key]=true;inventory(inv)end
 end
 for sid,quantity in pairs(stock)do
  A.book:resource(sid,names[sid]);A.book:record(sid,city,name,{tradeStock=quantity,evidence='city shop inventories; last observed stock'})
 end
end
function A.survey_nearby()
 local stations=0
 local ok,err=pcall(function()
  local player=getPlayerInterface();local pc=player and player:getAnyPlayerCharacter();assert(pc,'Мир ещё не загружен.')
  local town=pc:getCurrentTownLocation();assert(town,'Персонаж сейчас вне города. Подойдите к станку в городе.')
  local manager=town:getBuildingsManager();assert(manager,'Здания этого города ещё не загружены.')
  local p=pc:getPosition();local seen=0
  for building in pairs(manager.buildingEntities)do
   seen=seen+1;if seen>4096 then break end
   local q=building:getPosition();local x,z=p.x-q.x,p.z-q.z
   if x*x+z*z<=80*80 and math.abs(p.y-q.y)<8 then
    local info=NativeIndustry.describe(building)
    if info then A.scan_station(building,true);stations=stations+1 end
   end
  end
  A.message=stations>0 and('Станки рядом: '..stations..'. Сведения добавлены.')or'Станки: вблизи не обнаружены'
 end)
 if not ok then A.message=tostring(err)end
 return ok,stations
end
function A.observe_price(item,_,default)
 if not item or type(default)~='number'or default<=0 then return nil end
 safe(function()
  local npc=InventoryGUI.getNPCTrader();if not npc or not InventoryGUI.isTradingForMoney_static()then return end
  local _,city,name=city_of(npc);if not city then return end
  local data=item:getGameData();if not data or not valid_id(data.stringID)then return end
  if type(KenshiNativeMarket)=='table'and not KenshiNativeMarket.eligible(item)then return end
  A.book:resource(data.stringID,data.name)
  local price=default
  local key=handle(npc)..'|'..data.stringID;local entry=KenshiNativeMarket and KenshiNativeMarket.markets[key]
  if entry then price=math.max(1,math.min(2147483647,math.floor(default*(KenshiNativeMarket.multiplier and KenshiNativeMarket.multiplier(entry,npc,data.stringID)or KenshiNativeMarket.factor(entry.initial,entry.stock))+.5+1e-9)))end
  A.book:record(data.stringID,city,name,{price=price,evidence='observed item quote; quality and trader modifiers may differ'})
  -- Seeing a price does not reveal the hidden production dossier for that town.
  local known=A.book.state.known;known[data.stringID]=known[data.stringID]or{}
  local row=known[data.stringID][city]or{city=city,cityName=name,producers={}}
  row.price=price;row.learnedFrom='market visit';known[data.stringID][city]=row
 end)
 return nil
end
function A.hovered()
 local ok,item=safe(function()
  local gui=getForgottenGUI();local inventory=gui and gui:getInventoryWindowWithMouse()
  if not inventory then return nil end
  local section=inventory:getSection(inventory:getSectionWithMouseLocal());if not section then return nil end
  local slot=inventory:getSlotWithMouse();return section:getItemAt(slot.x,slot.y)
 end)
 if not ok or not item then return nil end
 -- Resolve within this input callback; no Item pointer is retained afterwards.
 local data=item:getGameData();if not data or not valid_id(data.stringID)then return nil end
 A.book:resource(data.stringID,data.name);return data.stringID
end
function A.open_resource()
 local sid=A.hovered()
 if not sid then A.message='Наведите курсор на предмет в инвентаре.';return false end
 if LEBWindow then return LEBWindow.show_resource(sid)end
 return false
end
function A.observe_caravan(npc)
 if not npc or type(npc.getCurrentTownLocation)~='function'then return false end
 if type(npc.isResident)=='function'and npc:isResident()then return false end
 local active=type(npc.getPlatoon)=='function'and npc:getPlatoon()
 local trader=(type(npc.isATrader)=='function'and npc:isATrader()==true)or(active and type(active.getIsTrader)=='function'and active:getIsTrader()==true)
 if not trader then return false end
 local town=npc:getCurrentTownLocation();if not town then return false end
 local city=handle(town);if not valid_id(city)then return false end
 local world=getGameWorld();local time=world and type(world.getTimeStamp_inGameHours)=='function'and world:getTimeStamp_inGameHours();local hour=time and time:getTotalHours()or nil
 return A.book:visit(handle(npc),city,hour)
end
function A.quote(scope,context,sid)
 local allowed=scope=='network'and(A.book.state.caravanVisits[context.merchant]or{})or nil
 return A.book:quote(scope,context.city,sid,allowed)
end
function A.set_context(npc,payer,kind)
 if not npc or not payer then return false end
 local town,city=city_of(npc)
 local active=npc:getPlatoon();local trader=(type(npc.isATrader)=='function'and npc:isATrader()==true)or(active and active:getIsTrader()==true)
 local current=InventoryGUI.getNPCTrader()
 if not trader and(not current or handle(current)~=handle(npc))then return false end
 local resident=npc:isResident()
 A.context={merchant=handle(npc),payer=handle(payer),city=city,kind=resident and 'local'or(trader and 'caravan'or 'local')}
 if town then A.scan_town(town)end
 A.observe_caravan(npc)
 A.offer=nil;A.message='Выберите сведения. Оплата только после показа цены.'
 return true
end
local function resolve(key)
 local player=getPlayerInterface();local seed=player and player:getAnyPlayerCharacter();if not seed then return nil end
 local h=seed:getHandle();h:fromString(key);return h:getCharacter()
end
function A.validate_context()
 local context=assert(A.context,'Сначала поговорите с торговцем или откройте торговлю.')
 local npc,payer=resolve(context.merchant),resolve(context.payer);assert(npc and payer,'Собеседник больше недоступен.')
 local player=getPlayerInterface();assert(player:_isPlayerCharacter(payer)and not player:_isPlayerCharacter(npc),'Нужен торговец другой фракции.')
 assert(npc.dialogue and npc.dialogue:targetInTalkingRange(payer,1),'Торговец слишком далеко.')
 return npc,payer,context
end
function A.prepare(scope)
 local ok,err=pcall(function()
  local npc,_,context=A.validate_context()
  local town=city_of(npc);if town then A.scan_town(town)end
  if scope=='network'then assert(context.kind=='caravan','Дальние сведения продаёт только торговец каравана.')end
  A.offer=A.quote(scope,context,nil);A.offer.merchant=context.merchant
  if #A.offer.rows==0 then A.message=scope=='network'and'Карта: новых известных каравану городов нет.'or'Город: сведения актуальны.'
  elseif A.offer.price==0 then A.message='Обновление: '..#A.offer.rows..' записей. Бесплатно.'
  else A.message='Сведения: '..#A.offer.rows..' записей. Цена: '..A.offer.price..' катов.'end
 end)
 if not ok then A.offer=nil;A.message=tostring(err)end
 return ok
end
function A.buy()
 local ok,err=pcall(function()
  assert(not A.paymentBlocked,'Покупки заблокированы после ошибки восстановления счёта.');local npc,payer,context=A.validate_context();local offer=assert(A.offer,'Сначала запросите предложение.')
  assert(offer.merchant==context.merchant,'Торговец изменился.')
  assert(#offer.rows>0 and offer.price>=0 and offer.price<=1000,'Новых сведений нет.')
  local fresh=A.quote(offer.scope,context,offer.sid)
  assert(fresh.price==offer.price and Codec.encode(fresh.rows)==Codec.encode(offer.rows),'Сведения изменились: запросите цену заново.')
  if offer.price==0 then
   local updated=Intel.restore(A.book.state);updated:commit(offer,context.merchant);A.book=updated;A.offer=nil;A.message='Сведения обновлены бесплатно.';return
  end
  local buyer,seller=payer:getOwnerships(),npc:getOwnerships();assert(buyer and seller and buyer~=seller,'Денежные счета недоступны.')
  local a,b=buyer:getMoney(),seller:getMoney();local cost=offer.price
  assert(a==payer:getMoney()and b==npc:getMoney(),'Этот способ хранения денег ещё не поддерживается.')
  assert(a>=cost and b+cost<=2147483647,'Недостаточно денег либо превышен предел счёта.')
  -- Prepare the knowledge commit before changing native money.
  local nextBook=Intel.restore(A.book.state);nextBook:commit(offer,context.merchant)
  local paid,why=pcall(function()
   assert(buyer:takeMoney(cost),'Оплата отклонена.');seller:addMoney(cost)
   assert(buyer:getMoney()==a-cost and seller:getMoney()==b+cost and payer:getMoney()==a-cost and npc:getMoney()==b+cost,'Проверка денежного перевода не прошла.')
  end)
  if not paid then
   local rollback=pcall(function()buyer:setMoney(a);seller:setMoney(b);assert(buyer:getMoney()==a and seller:getMoney()==b)end)
   if not rollback then A.paymentBlocked=true end
   assert(rollback,'Не удалось восстановить счета после ошибки оплаты. Не повторяйте покупку.');error(why)
  end
  A.book=nextBook;A.offer=nil;A.message='Сведения добавлены в справочник. Оплачено '..cost..' катов.'
 end)
 if not ok then A.message=tostring(err)end
 return ok
end
function A.ask()
 if LEBWindow then LEBWindow.show_page('ask')end
end
function A.attach_reply(window)
 if not A.context then return false end
 local panel=window and window.conversationPCSpeechPanel
 if not panel then return false end
 -- Add a transparent text option INSIDE the native response panel. Do not
 -- append a native response index: the engine has no DialogLineData for it.
 if A.launcher then pcall(function()A.launcher:destroy()end);A.launcher=nil end
 local width=select(1,panel:getSize());local y=4
 local parent=panel:getClientWidget()or panel
 -- replyTexts contains untyped native pointers in KenshiLua 0.3.9.
 -- Widget enumeration supplies bound MyGUI objects instead.
 local replies=parent:getEnumerator()
 for i=1,128 do
  if not replies:next()then break end
  local reply=replies:current()
  if reply and reply:getVisible()and reply:getName()~='LEB_AskMerchant'and(reply:getType()=='EditBox'or reply:getType()=='TextBox')then
   local _,top=reply:getPosition();local _,height=reply:getSize();y=math.max(y,top+height+6)
  end
 end
 -- A static EditBox consumes pointer events in its internal Client. Use an
 -- actual Button with the game's borderless text skin: visually a reply,
 -- with native click dispatch and no editable child intercepting the mouse.
 local row=assert(MyGUI.createButton('Kenshi_TextBoxEmptySkin',4,y,math.max(100,width-16),32,'LEB_AskMerchant',parent),'dialogue text creation failed')
 A.launcher=row;row:setCaption('Спросить у торговца о производстве')
 row:setFontName('Kenshi_StandardFont_Medium')
 row:setTextAlign(MyGUI.Align.Left)
 row:setTextColour(MyGUI.Colour.new(0.08,0.03,0.02,1))
 row:setEnabled(true);row:setInheritsPick(false)
 row:setNeedKeyFocus(false);row:setNeedMouseFocus(true)
 row:on('eventMouseButtonClick',A.ask)
 local canvasW,canvasH=panel:getCanvasSize();panel:setCanvasSize(math.max(canvasW,width),math.max(canvasH,y+40))
 row:setVisible(true);return true
end
function A.dialogue_show(window,dialogue)
 safe(function()
  local npc=dialogue and dialogue:getCharacter();local payer=window.conversationPC
  if not A.set_context(npc,payer)then return end
  A.attach_reply(window)
 end)
end
function A.clear_context()
 A.context=nil;A.offer=nil
 if A.launcher then pcall(function()A.launcher:setVisible(false)end)end
end
local function reset()
 A.clear_context();A.book=Intel.new();A.catalogLoaded=false;A.paymentBlocked=false;A.message=''
 if A.launcher then pcall(function()A.launcher:destroy()end);A.launcher=nil end
end
if type(Events)=='table'and type(Events.on)=='function'then
 Events.on('InventoryItemBase::getValueSingle',A.observe_price)
 Events.on('DialogueWindow::show',A.dialogue_show)
 Events.on('DialogueWindow::setResponses',function(window)safe(function()A.attach_reply(window)end)end)
 Events.on('DialogueWindow::clearResponses',function()if A.launcher then pcall(function()A.launcher:setVisible(false)end)end end)
 Events.on('DialogueWindow::hide',A.clear_context)
 Events.on('InventoryGUI::clearTradePartners',A.clear_context)
 Events.on('InventoryGUI::removeTradePartner',A.clear_context)
 Events.on('DialogueWindow::setVisible',function(_,visible)if not visible then A.clear_context()end end)
 Events.on('InventoryGUI::addTradePartner',function(gui)
  safe(function()local npc=InventoryGUI.getNPCTrader();local payer=gui:getPlayerTradeCharacter();if npc and payer then A.set_context(npc,payer)end end)
 end)
 local function station_work(building,worker)
  safe(function()
   local player=getPlayerInterface();local personal=player and worker and player:_isPlayerCharacter(worker)
   A.scan_station(building,personal==true)
  end)
 end
 Events.on('ProductionBuilding::_NV_operate',station_work)
 Events.on('CraftingBuilding::_NV_operate',station_work)
 Events.on('InventoryGUI::_NV_show',function(gui,on)
  if on then safe(function()
   local object=gui:getCallbackObject()
   if object and type(object.getProductionBuilding)=='function'then A.scan_station(object,true)end
  end)end
 end)
 Events.on('PlayerInterface::serialise',function(_,data)safe(function()Store.write(data,KEY,Codec.encode(A.book.state))end)end)
 Events.on('PlayerInterface::loadFromSerialise',function(_,data)
  reset();safe(function()local blob=Store.read(data,KEY);if blob and blob~=''then A.book=Intel.restore(Codec.decode(blob))end end)
 end)
 Events.on('PlayerInterface::_CONSTRUCTOR',reset)
 print('[LEBIntel] READY gated resource knowledge; purchases require explicit priced offer')
end
