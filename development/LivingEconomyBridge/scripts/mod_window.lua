-- Native Kenshi MyGUI window; widgets are created only on explicit user input.
local Bulletin=require('market_bulletin')
local Readiness=require('test_readiness')
local U={window=nil,body=nil,visible=false,page='overview',buttons={}}
local function size(t)local n=0;for _ in pairs(t or{})do n=n+1 end;return n end
local function text(s)return tostring(s or''):gsub('#','##')end
local function runtime()return type(LEBSupplyRuntime)=='table'and LEBSupplyRuntime.state or nil end
local function intel()return type(LEBIntel)=='table'and LEBIntel or nil end
local separator='------------------------------------------------'
local function resource_content()
 local adapter=intel();if not adapter then return 'Сведения: недоступны'end
 local book=adapter.book;local sid=U.resource;local entry=sid and book.state.catalog[sid]
 if not entry then return 'Ресурс: выберите товар слева'end
 local lines={'Товар: '..text(entry.name)}
 local rows=book:rows(sid)
 if #rows==0 then return table.concat(lines,'\n')..'\nПроизводства: не изучены\nМестная торговля: не изучена'end
 local statuses={under_construction='строится',dismantled='разобран',full='склад заполнен',missing_inputs='нет сырья',invalid_inputs='неподходящее сырьё',no_power='нет питания',broken='сломан',disabled='отключён',no_block_observed='препятствий не обнаружено',unknown='не изучен'}
 for _,row in ipairs(rows)do
  lines[#lines+1]=separator;lines[#lines+1]='Город: '..text(row.cityName)
  lines[#lines+1]='Станки: '..size(row.producers)
  lines[#lines+1]='Производство: '..(size(row.producers)>0 and 'рецепт доступен; выпуск не проверен'or'не изучено')
  local totals={};for _,status in pairs(row.producerStates or{})do totals[status]=(totals[status]or 0)+1 end
  for _,status in ipairs({'under_construction','dismantled','full','missing_inputs','invalid_inputs','no_power','broken','disabled','no_block_observed','unknown'})do
   if totals[status]then lines[#lines+1]='Станки: '..totals[status]..' — '..statuses[status]end
  end
  local planned=0;local plans=false;for _,rate in pairs(row.producerPlans or{})do planned=planned+rate;plans=true end
  if plans then lines[#lines+1]='Фоновая мощность: '..string.format('%.2f',planned)..' шт/час'end
  lines[#lines+1]='Скорость: '..(row.rate and(tostring(row.rate)..' шт/час')or'не измерена')
  lines[#lines+1]=separator
  lines[#lines+1]='Местная торговля: '..((row.price or row.tradeStock~=nil)and text(entry.name)or'не изучена')
  if row.tradeStock~=nil then lines[#lines+1]='В продаже: '..row.tradeStock..' шт.'end
  lines[#lines+1]='Цена: '..(row.price and(tostring(row.price)..' катов')or'не изучена')
 end
 lines[#lines+1]=separator;lines[#lines+1]='Данные: последнее наблюдение'
 return table.concat(lines,'\n')
end
local function known_summary()
 local a=intel();local lines={};local production,trade,stations={},{},{}
 if a then
  for sid,cities in pairs(a.book.state.known)do
   local entry=a.book.state.catalog[sid]
   if entry then for _,row in pairs(cities)do
    local label=text(entry.name)..' — '..text(row.cityName)
    if size(row.producers)>0 then production[#production+1]='Производство: '..label..' (рецепт)'end
    for id in pairs(row.producers)do stations[id]=true end
    if row.price or row.tradeStock~=nil then trade[#trade+1]='Местная торговля: '..label..(row.price and(' — '..row.price..' катов')or'')..(row.tradeStock~=nil and(' — запас '..row.tradeStock)or'')end
   end end
  end
 end
 table.sort(production);table.sort(trade)
 lines[#lines+1]='Станки: '..(size(stations)>0 and ('изучено '..size(stations))or'не изучены')
 lines[#lines+1]=separator
 if #production==0 then lines[#lines+1]='Производства: не изучены'else for _,line in ipairs(production)do lines[#lines+1]=line end end
 lines[#lines+1]=separator
 if #trade==0 then lines[#lines+1]='Местная торговля: не изучена'else for _,line in ipairs(trade)do lines[#lines+1]=line end end
 return table.concat(lines,'\n')
end
function U.content(page)
 if page=='test'then return Readiness.render()end
 if page=='resources'or page=='knowledge'then return resource_content()end
 if page=='ask'then
  local a=intel();if not a then return 'Сведения торговцев пока недоступны.'end
  local c=a.context
  return table.concat({c and('Торговец: '..text(c.merchant))or'Торговец: начните разговор',
   separator,'Местные сведения: этот город','Карта: посещённые караваном города',separator,
   text(a.message)},'\n')
 end
 if page=='routes'then
  local l=LEBLogistics
  if not l then return 'Диспетчер снабжения ещё не загружен.'end
  local lines={'НАШЕ СНАБЖЕНИЕ','Станок → носильщик → станок, склад или прилавок.','Доставка учитывается только после переноса реальных предметов.',''}
  if l.blocked then lines[#lines+1]='Диспетчер остановлен после ошибки. Груз автоматически не выдаётся.'end
  local function learned(r)local a=intel();local cities=a and a.book.state.known[r.sid];local row=cities and cities[r.originCity or r.city];return a and a.book.state.cityAccess and(a.book.state.cityAccess[r.city]or a.book.state.cityAccess[r.originCity])or(row and row.producers[r.origin])end
  local ids={};local hidden=0;for id,r in pairs(l.routes.state.routes)do if learned(r)then ids[#ids+1]=id else hidden=hidden+1 end end;table.sort(ids)
  for _,id in ipairs(ids)do local r=l.routes.state.routes[id]
   lines[#lines+1]=(r.intercity and(text(r.originCityName)..' → '..text(r.cityName))or text(r.cityName))..': '..text(r.originName)..' → '..text(r.destinationName)
   local catalog=intel()and intel().book.state.catalog or{}
   lines[#lines+1]=text(catalog[r.sid]and catalog[r.sid].name or r.sid)..': '..r.quantity..' шт.; '..(r.phase=='pickup'and'носильщик идёт за грузом'or'груз у носильщика')
  end
  if #ids==0 and hidden==0 then lines[#lines+1]='Активных перевозок нет. Нужны запас у поставщика, потребность у получателя и свободный местный носильщик той же фракции.'end
  if hidden>0 then lines[#lines+1]='Есть перевозки, сведения о поставщиках которых персонаж ещё не изучил.'end
  lines[#lines+1]=''
  local history=l.routes.state.history
  for i=math.max(1,#history-4),#history do local r=history[i]
   if learned(r)then
    lines[#lines+1]=text(r.originName)..' → '..text(r.destinationName)..': доставлено '..r.delivered..', недостача '..r.missing..'.'
    if r.phase=='stranded'then lines[#lines+1]='Носильщик погиб. Оставшийся груз остаётся у него.'end
   end
  end
  local regional=LEBRegional;local coordinator=regional and regional.coordinator
  if coordinator then
   lines[#lines+1]=separator;lines[#lines+1]='ФОНОВЫЙ РАСЧЁТ'
   local a=intel();local access=a and a.book.state.cityAccess or{}
   local cities={};for city in pairs(coordinator.region.state.cities)do local metadata=regional.metadata[city]or{};if access[metadata.nativeCity or city]then cities[#cities+1]=city end end;table.sort(cities)
   for _,city in ipairs(cities)do
    local model=coordinator.region.state.cities[city];local b=coordinator.bindings[city];local metadata=regional.metadata[city]or{}
    local mode=model.online and 'движок игры'or(model.materializing and 'сверка склада'or'фоновый расчёт')
    if model.suspended then mode='состав города изменился; расчёт остановлен'end
    if b and b.status=='conflict'then mode='расхождение запасов; сверка остановлена'end
    lines[#lines+1]='Город: '..text(metadata.name or city)..' — '..mode
    lines[#lines+1]='Работники: '..model.population..' / '..model.basePopulation
   end
   local shipmentIds={};for id,r in pairs(coordinator.region.state.shipments)do if r.status=='travelling'and(access[(regional.metadata[r.origin]or{}).nativeCity or r.origin]or access[(regional.metadata[r.destination]or{}).nativeCity or r.destination])then shipmentIds[#shipmentIds+1]=id end end;table.sort(shipmentIds)
   for _,id in ipairs(shipmentIds)do local r=coordinator.region.state.shipments[id];local m=regional.metadata;local catalog=a and a.book.state.catalog or{}
    lines[#lines+1]='Расчётная поставка: '..text(m[r.origin]and m[r.origin].name or'город')..' → '..text(m[r.destination]and m[r.destination].name or'город')
    lines[#lines+1]='Груз: '..text(catalog[r.sid]and catalog[r.sid].name or r.sid)..' — '..r.quantity..' шт.'
   end
   if #cities==0 then lines[#lines+1]='Города: сведения не приобретены'end
  end
  lines[#lines+1]='Перевозки: внутри фракции; выгруженный пункт ожидает загрузки. Новые заводы не подключены.' 
  return table.concat(lines,'\n')
 end
 if page=='production'then
  local lines={known_summary()};local a=intel();local stations=LEBNativeIndustry and LEBNativeIndustry.stations or{}
  local learned={};if a then for _,cities in pairs(a.book.state.known)do for _,row in pairs(cities)do for key in pairs(row.producers)do learned[key]=true end end end end
  local statuses={paused='приостановлена',unsupported='данные материалов не подтверждены',needs_materials='нужны материалы',ready_to_build='материалы на месте',builder_ordered='строитель назначен',material_carrier_ordered='рабочий несёт материалы',player_or_unknown_owner='управление владельца'}
  local ids={};for id,station in pairs(stations)do if learned[id]and station.construction then ids[#ids+1]=id end end;table.sort(ids)
  for _,id in ipairs(ids)do local station=stations[id];local construction=station.construction
   lines[#lines+1]=separator;lines[#lines+1]='Достройка: '..text(station.town)..' — '..(statuses[construction.status]or'ожидает проверки')
   local missing={};for sid in pairs(construction.missing or{})do missing[#missing+1]=sid end;table.sort(missing)
   for _,sid in ipairs(missing)do local entry=a.book.state.catalog[sid];lines[#lines+1]='Не хватает: '..text(entry and entry.name or'материал')..' — '..construction.missing[sid]..' шт.'end
  end
  return table.concat(lines,'\n')
 end
 local state=runtime()
 if not state then return 'Наблюдения пока недоступны. Откройте торговлю с любым торговцем.'end
 if page=='rumors'then
  local baselines=type(KenshiNativeMarket)=='table'and KenshiNativeMarket.markets or{}
  local report=Bulletin.build(state.markets,baselines,5)
  local lines={'КАРАВАННЫЙ ВЕСТНИК','Последние замеченные запасы. Перед поездкой перепроверьте сведения.',''}
  local status={empty='ТОВАР ЗАКОНЧИЛСЯ',critical='КРИТИЧЕСКИЙ ДЕФИЦИТ',scarce='НЕХВАТКА'}
  for i,need in ipairs(report)do
   lines[#lines+1]=i..'. '..text(need.name)..' — '..status[need.status]
   lines[#lines+1]='Торговец: '..text(need.owner)
   lines[#lines+1]='Остаток: '..need.stock..' / исходный запас: '..need.reference
   if need.lead then lines[#lines+1]='Где ещё видели: '..text(need.lead.owner)..' — '..need.lead.observedStock..' шт.'
   else lines[#lines+1]='Другой поставщик пока не замечен.'end
   lines[#lines+1]=''
  end
  if #report==0 then lines[#lines+1]='Сильного дефицита среди замеченных запасов пока нет. Посетите торговцев, чтобы собрать сведения.'end
  lines[#lines+1]='Маршруты, наличие товара сейчас и прибыль не гарантируются.'
  return table.concat(lines,'\n')
 end
 local counters=state.counters or{}
 return table.concat({known_summary(),separator,
  'Изменения запасов: '..tostring(counters.stockChanges or 0),
  'События изготовления: '..tostring(counters.craftEvents or 0),
  separator,'−: окно | =: товар | Shift + −: запись'},'\n')
end
function U.refresh()
 if not U.body then return end
 if U.window then U.window:setCaption('Живая экономика'..((LEBTest and LEBTest.active)and' — ЗАПИСЬ ПРОВЕРКИ'or' — Караванный вестник'))end
 local resources=U.page=='resources'or U.page=='knowledge';local ask=U.page=='ask'
 if U.buttons.refresh then U.buttons.refresh:setCaption(U.page=='test'and((LEBTest and LEBTest.active)and'Закончить проверку'or'Начать проверку')or'Обновить')end
 if U.buttons.survey then U.buttons.survey:setVisible(U.page~='test')end
 if U.resourceList then U.resourceList:setVisible(resources)end
 for _,name in ipairs({'offerLocal','offerNetwork','buyInfo'})do if U.buttons[name]then U.buttons[name]:setVisible(ask)end end
 if ask and U.buttons.buyInfo then local a=intel();U.buttons.buyInfo:setCaption(a and a.offer and a.offer.price==0 and #a.offer.rows>0 and'Обновить сведения'or'Купить сведения')end
 local width=U.inner or 500;local height=U.bodyHeight or 300
 if resources then U.body:setPosition(250,48);U.body:setSize(math.max(100,width-242),height)
 else U.body:setPosition(8,48);U.body:setSize(width,ask and height-42 or height)end
 U.body:setCaption((U.notice and(U.notice..'\n\n')or'')..U.content(U.page))
end
function U.hide()
 if U.window then U.window:setVisible(false)end
 U.visible=false
end
function U.dispose()
 local window=U.window
 U.window=nil;U.body=nil;U.resourceList=nil;U.resourceIds={};U.buttons={};U.visible=false;U.page='overview';U.resource=nil;U.notice=nil
 if window then pcall(function()window:destroy()end)end
end
local function button(parent,name,caption,x,y,w,callback)
 local widget=assert(MyGUI.createButton('Kenshi_Button1',x,y,w,30,'LEB_UI_'..name,parent),'button creation failed')
 widget:setCaption(caption);widget:on('eventMouseButtonClick',callback);U.buttons[name]=widget
 return widget
end
function U.create()
 assert(type(MyGUI)=='table'and type(MyGUI.createWindow)=='function','MyGUI unavailable')
 local vw,vh=MyGUI.getViewSize()
 local width=math.max(240,math.min(800,vw-32));local height=math.max(240,math.min(560,vh-32))
 local window=assert(MyGUI.createWindow('Kenshi_WindowCX',math.max(0,math.floor((vw-width)/2)),math.max(0,math.floor((vh-height)/2)),width,height,'LEB_UI_Main','Window'),'window creation failed')
 U.window=window
 window:setVisible(false);window:setCaption('Живая экономика — Караванный вестник')
 window:on('eventWindowButtonPressed',function(_,name)if name=='close'then U.hide()end end)
 window:on('eventKeyButtonPressed',function(_,key)if key==1 then U.hide()end end)
 -- Child coordinates are relative to the window client. Leave room for its frame.
 local inner=width-36;local tab=math.floor((inner-42)/8)
 U.inner=inner;U.bodyHeight=height-150
 for i,spec in ipairs({{'overview','Сводка'},{'rumors','Слухи'},{'production','Производство'},{'resources','Ресурсы'},{'knowledge','Изучено'},{'routes','Снабжение'},{'ask','Спросить'},{'test','Проверка'}})do
  local page=spec[1]
  button(window,page,spec[2],8+(i-1)*(tab+6),8,tab,function()U.page=page;U.notice=nil;if page=='resources'or page=='knowledge'then U.fill_resources()end;U.refresh()end)
 end
 -- Kenshi_EditBox has a fixed 20px Client aligned VCenter: increasing its
 -- outer size does not create a readable multiline panel. WordWrap stretches
 -- its Client and includes the native vertical scrollbar.
 local body=assert(MyGUI.createEditBox('Kenshi_WordWrap',8,48,inner,height-150,'LEB_UI_Body',window),'body creation failed')
 U.body=body;body:setEditMultiLine(true);body:setEditReadOnly(true);body:setEditWordWrap(true);body:setEditStatic(true);body:setVisible(true)
 local list=assert(MyGUI.createListBox('Kenshi_ListBox',8,48,232,height-150,'LEB_UI_Resources',window),'resource list failed')
 U.resourceList=list;list:setVisible(false)
 list:on('eventListChangePosition',function(_,index)
  -- MyGUI lists use zero-based indices, unlike native lektor containers.
  U.resource=U.resourceIds[index+1];U.refresh()
 end)
 local offerWidth=math.floor((inner-12)/3)
 for i,spec in ipairs({{'offerLocal','Этот город','local'},{'offerNetwork','Карта каравана','network'},{'buyInfo','Купить сведения','buy'}})do
  local action=spec[3]
  local b=button(window,spec[1],spec[2],8+(i-1)*(offerWidth+6),height-136,offerWidth,function()
   local a=intel();if a then if action=='buy'then a.buy()else a.prepare(action)end end;U.refresh()
  end)
  b:setVisible(false)
 end
 local footerWidth=math.floor((inner-12)/3)
 button(window,'survey','Изучить рядом',8,height-88,footerWidth,function()
  local a=intel();if a then a.survey_nearby();U.notice=a.message end
  if U.page=='knowledge'or U.page=='resources'then local notice=U.notice;U.fill_resources();U.notice=notice end
  U.refresh()
 end)
 button(window,'refresh','Обновить',14+footerWidth,height-88,footerWidth,function()
  if U.page=='test'then
   if LEBTest and type(LEBTest.toggle)=='function'then LEBTest.toggle();U.notice=nil else U.notice='Запись проверки не загружена.'end
   U.refresh();return
  end
  if LEBSupplyRuntime and type(LEBSupplyRuntime.observe_trade)=='function'then pcall(LEBSupplyRuntime.observe_trade)end
  if intel()then intel().ensure_catalog();intel().message='Сведения обновлены.'end
  local state=runtime();U.notice='Сведения обновлены.'
  if U.page=='resources'or U.page=='knowledge'then U.fill_resources()end
  U.refresh()
 end)
 button(window,'close','Закрыть',20+2*footerWidth,height-88,footerWidth,U.hide)
 U.refresh()
end
function U.fill_resources()
 if not U.resourceList then return end
 local a=intel();if a then a.ensure_catalog()end
 local catalog=a and a.book.state.catalog or{}
 local onlyKnown=U.page=='knowledge'
 local world=type(getGameWorld)=='function'and getGameWorld()or nil
 local current=world and world.gamedata and world.gamedata.gamedataSID
 U.resourceIds={};for sid in pairs(catalog)do
  -- Retain old knowledge in the save, but do not present dangling/uninstalled
  -- record IDs as current goods. Native pointer-map iteration is no longer used.
  if not sid:find('[%z\1-\31\127]')and(not current or current[sid])and(not onlyKnown or next(a.book.state.known[sid]or{}))then U.resourceIds[#U.resourceIds+1]=sid end
 end
 table.sort(U.resourceIds,function(x,y)if catalog[x].name~=catalog[y].name then return catalog[x].name<catalog[y].name end;return x<y end)
 U.resourceList:removeAllItems()
 for _,sid in ipairs(U.resourceIds)do U.resourceList:addItem(text(catalog[sid].name))end
 if onlyKnown then
  local selected=false;for _,sid in ipairs(U.resourceIds)do if sid==U.resource then selected=true end end
  if not selected then U.resource=U.resourceIds[1]end
  U.notice=#U.resourceIds==0 and 'Изучено: нет сведений'or('Изучено товаров: '..#U.resourceIds)
 end
end
function U.show_page(page)
 local ok,err=pcall(function()
  if not U.window then U.create()end
  U.page=page;U.notice=nil;if page=='resources'or page=='knowledge'then U.fill_resources()end
  U.refresh();U.window:setVisible(true);U.visible=true;MyGUI.bringToFront(U.window)
 end)
 if not ok then U.dispose();print('[LEBWindow] ERROR '..tostring(err));return false end
 return true
end
function U.show_resource(sid)U.resource=sid;return U.show_page('resources')end
function U.toggle()
 local ok,err=pcall(function()
  if not U.window then U.create()end
  if U.visible then U.hide()else U.refresh();U.window:setVisible(true);U.visible=true;MyGUI.bringToFront(U.window)end
 end)
 if not ok then U.dispose();print('[LEBWindow] ERROR '..tostring(err));return false end
 return true
end
return U
