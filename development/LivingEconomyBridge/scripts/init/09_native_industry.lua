-- Autonomous existing-machine director, driven by the documented world update.
local Native=require('native_industry')
local Queue=require('native_craft_queue')
local Construction=require('native_construction')
local D={version='0.1-dev',frames=0,lastHour=nil,errors=0,orders=0,queues=0,constructionOrders=0,constructionPicked=0,constructionCompleted=0,constructionSeen={},cycles=0,stations={},enabled=true,reservations={}};_G.LEBNativeIndustry=D
local function safe(fn)local ok,err=pcall(fn);if not ok then D.errors=D.errors+1;if D.errors<=8 then print('[LEBIndustry] ERROR '..tostring(err))end;if D.errors==8 then D.enabled=false;print('[LEBIndustry] DISABLED after repeated native errors; no further work orders')end end;return ok end
local function reset()Native.clear_cache();D.errors=0;D.enabled=true;D.frames=0;D.lastHour=nil;D.orders=0;D.queues=0;D.constructionOrders=0;D.constructionPicked=0;D.constructionCompleted=0;D.constructionSeen={};D.cycles=0;D.stations={};D.reservations={}end
function D.cycle(world)
 local player=getPlayerInterface();if not player or not player:getAnyPlayerCharacter()then return end
 local workers,towns={},{}
 for character in pairs(world.charUpdateListMain)do
  workers[#workers+1]=character
  if LEBIntel and type(LEBIntel.observe_caravan)=='function'then safe(function()LEBIntel.observe_caravan(character)end)end
  local town=character:isResident()or character:getCurrentTownLocation()
  if town then towns[Native.key(town)]=town end
 end
 table.sort(workers,function(a,b)return Native.key(a)<Native.key(b)end)
 if LEBRegional and type(LEBRegional.cycle)=='function'then LEBRegional.cycle(world,workers,towns)end
 if LEBLogistics and type(LEBLogistics.cycle)=='function'then LEBLogistics.cycle(world,workers,towns)end
 local claimed={};local stations={}
 for _,town in pairs(towns)do
  local manager=town:getBuildingsManager()
  if manager then
   local buildings={};for building in pairs(manager.buildingEntities)do buildings[#buildings+1]=building end
   table.sort(buildings,function(a,b)return Native.key(a)<Native.key(b)end)
   for _,building in ipairs(buildings)do safe(function()
    local id=Native.key(building);local pending=D.reservations[id]
    local constructionOrders,construction=0,nil
    if pending and D.lastHour and D.lastHour-pending<1 then construction=Construction.inspect(building)
    else constructionOrders,construction=Construction.assign(building,town,workers,claimed)end
    if construction then
     D.constructionSeen[id]=true
     if constructionOrders>0 then
      D.reservations[id]=D.lastHour;pending=D.lastHour;D.constructionOrders=D.constructionOrders+constructionOrders;D.constructionPicked=D.constructionPicked+(construction.collected or 0)
      print('[LEBIndustry] CONSTRUCTION_ORDER station='..id..' status='..construction.status..' native_completion_unverified=true')
     end
    elseif D.constructionSeen[id]then
     local state=type(building.getBuildState)=='function'and building:getBuildState()
     if state and state.isComplete==true and state.isDismantled==false then
      D.constructionCompleted=D.constructionCompleted+1;D.constructionSeen[id]=nil
      print('[LEBIndustry] CONSTRUCTION_OBSERVED_COMPLETE station='..id..' cause=not_attributed')
     end
    end
    local queued,sid=Queue.fill(building,town,workers,claimed)
    if queued then D.queues=D.queues+1;print('[LEBIndustry] QUEUED station='..id..' sid='..sid..' native_completion_unverified=true')end
    local assigned,info
    if pending and D.lastHour and D.lastHour-pending<1 then assigned=0;info=Native.describe(building)
    else assigned,info=Native.assign(building,town,workers,claimed)end
    if info and info.handle then
     if assigned>0 then D.reservations[id]=D.lastHour end
     D.orders=D.orders+assigned
     if assigned>0 then print('[LEBIndustry] WORK_ORDERS station='..info.handle..' count='..assigned..' native_completion_unverified=true')end
     stations[info.handle]={outputs=info.outputs,inputs=info.inputs,status=info.status,allowed=info.allowed,needsQueue=info.needsQueue,operatorIds=info.operatorIds,inputsComplete=info.inputsComplete,queueAdded=queued,queueResult=sid,orders=assigned,construction=construction,town=town:getKnownName()}
    end
   end)end
  end
 end
 D.stations=stations;D.cycles=D.cycles+1
end
function D.tick()
 if not D.enabled then return end
 D.frames=D.frames+1;if D.frames%120~=0 then return end
 safe(function()
  local world=getGameWorld();if not world or world.paused or world.gameResetting then return end
  local hour=world:getTimeStamp_inGameHours():getTotalHours()
  if D.lastHour and hour>=D.lastHour and hour-D.lastHour<.1 then return end
  D.lastHour=hour;D.cycle(world)
 end)
end
Events.on('GameWorld::charsUpdate',D.tick)
Events.on('PlayerInterface::_CONSTRUCTOR',reset)
Events.on('PlayerInterface::loadFromSerialise',reset)
print('[LEBIndustry] READY existing native stations; canonical base outputs only; resident transient work orders; existing production blueprints use native builders; new placement not connected')
