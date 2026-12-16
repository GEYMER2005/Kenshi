-- Existing NPC production blueprints only. Native AI owns material consumption
-- and construction progress; this adapter never calls addMaterials or completes.
local Native=require('native_industry');local Policy=require('production_policy');local Freight=require('native_freight')
local C={}
local function method(o,k,...)if o and type(o[k])=='function'then return o[k](o,...)end end
local function quantity(v)return type(v)=='number'and v==v and v>=0 and v<=2147483647 and v==math.floor(v)end
function C.pickup(worker,building,town,data,needed)
 if type(BuildingFunction)~='table'or BuildingFunction.BF_RESOURCE_STORAGE==nil then return 0 end
 local manager=method(town,'getBuildingsManager');local bag=method(worker,'getInventory');local position=method(worker,'getPosition')
 local owner=method(building,'getFaction');local faction=owner and owner.data and owner.data.stringID
 if not manager or not bag or not position or not faction then return 0 end
 local stores={}
 for source in pairs(manager.buildingEntities)do
  local sf=method(source,'getFaction');local p=method(source,'getPosition');local state=method(source,'getBuildState')
  if source~=building and method(source,'getSpecialFunction')==BuildingFunction.BF_RESOURCE_STORAGE and sf and sf.data and sf.data.stringID==faction and p and(state==nil or state.isComplete==true and state.isDismantled==false)then
   local dx,dz=position.x-p.x,position.z-p.z
   if dx*dx+dz*dz<=40*40 and math.abs(position.y-p.y)<=8 then stores[#stores+1]=source end
  end
 end
 table.sort(stores,function(a,b)return Native.key(a)<Native.key(b)end)
 for _,source in ipairs(stores)do
  local usable=method(source,'getUseableStuff');local inventory=method(usable,'getInventory')or method(source,'getInventory')
  if inventory and inventory~=bag then
   local available=method(inventory,'countItems',data)
   if quantity(available)and available>0 then
    local moved,why,fatal=Freight.move(inventory,bag,data,math.min(4,needed,available))
    assert(not fatal,'construction pickup receipt failed: '..tostring(why))
    if moved>0 then return moved end
   end
  end
 end
 return 0
end
function C.inspect(building)
 local state=method(building,'getBuildState')
 if not state or state.isComplete~=false or state.isDismantled~=false then return nil end
 local info=Native.describe(building)
 if not info or not info.allowed then return nil end
 local report={status='needs_materials',missing={},present=method(state,'getTotalMatsPresent'),total=method(state,'getTotalMats')}
 if state.isPaused~=false then report.status='paused';return report end
 local mats=state.mats;local length=type(mats)=='table'and #mats or method(mats,'size')
 if not quantity(length)or length>128 or not quantity(report.present)or not quantity(report.total)or report.present>report.total then report.status='unsupported';return report end
 local remaining=0
 for i=1,length do
  local material=mats[i];local data=material and material.mat;local n=method(material,'getNumRemaining')
  if not data or not Policy.native_allows(data)or not quantity(n)then report.status='unsupported';return report end
  if n>0 then report.missing[data.stringID]=(report.missing[data.stringID]or 0)+n;remaining=remaining+n end
 end
 -- Independent totals catch incomplete or differently shaped binding lists.
 if remaining~=report.total-report.present then report.status='unsupported';return report end
 if remaining==0 then report.status='ready_to_build'end
 return report
end
function C.assign(building,town,workers,claimed)
 local report=C.inspect(building);if not report then return 0,nil end
 if report.status~='needs_materials'and report.status~='ready_to_build'then return 0,report end
 local player=type(getPlayerInterface)=='function'and getPlayerInterface();local pc=method(player,'getAnyPlayerCharacter')
 local pf=method(pc,'getFaction');local owner=method(building,'getFaction')
 if not pf or not pf.data or not owner or not owner.data or pf.data.stringID==owner.data.stringID then report.status='player_or_unknown_owner';return 0,report end
 if type(TaskType)~='table'then report.status='unsupported';return 0,report end
 for _,worker in ipairs(workers)do
  local key=Native.key(worker)
  if key and not claimed[key]and Native.eligible(worker,building,town)then
   local task
   if report.status=='ready_to_build'then task=TaskType.BUILD
   else
    local inventory=method(worker,'getInventory')
    if inventory then for sid in pairs(report.missing)do
     local world=getGameWorld();local data=world and world.gamedata and world.gamedata.gamedataSID[sid]
     local carried=data and method(inventory,'countItems',data)
     if data and quantity(carried)and carried==0 and type(TaskType.ADD_MATERIALS_TO_BUILDING)=='number'and TaskType.ADD_MATERIALS_TO_BUILDING>0 then
      report.collected=C.pickup(worker,building,town,data,report.missing[sid])
      carried=method(inventory,'countItems',data)
     end
     if quantity(carried)and carried>0 then task=TaskType.ADD_MATERIALS_TO_BUILDING;break end
    end end
   end
   if type(task)=='number'and task>0 then
    worker:addOrder(building,task,building,true,false,building:getPosition())
    claimed[key]=true;report.worker=key;report.task=task
    report.status=task==TaskType.BUILD and 'builder_ordered'or 'material_carrier_ordered'
    return 1,report
   end
  end
 end
 return 0,report
end
return C
