-- Authority transitions and save/load-safe native reconciliation.
local R=require('regional_economy');local P=require('inventory_reconcile');local Codec=require('state_codec')
local C={};C.__index=C
local function copy(v)return Codec.decode(Codec.encode(v))end
function C.new(now)
 local region=R.new();region.state.clock=now or 0
 return setmetatable({region=region,bindings={},errors=0,materialized=0,nextReceipt=1},C)
end
function C:observe(city,spec,adapter,population)
 local identity,actual=adapter.snapshot();local model=self.region.state.cities[city];local binding=self.bindings[city]
 if not model then
  local definition=copy(spec);definition.stock=actual;definition.population=population;definition.basePopulation=math.max(1,population)
  self.region:register(city,definition);self.region:handoff(city)
  binding={identity=identity,baseline=copy(actual),lastPopulation=population,status='native'};self.bindings[city]=binding;return 'registered'
 end
 if model.online then
  -- While native owns the city, its loaded inventory and population are authoritative.
  self.region:atomic(function()
   model=self.region.state.cities[city];model.capacity=math.max(model.capacity,spec.capacity or 0)
   local updated=copy(spec.recipes or{})
   for key,recipe in pairs(updated)do
    local previous=model.recipes[key]
    recipe.credit=previous and Codec.encode(previous.input)==Codec.encode(recipe.input)and Codec.encode(previous.output)==Codec.encode(recipe.output)and previous.credit or 0
   end
   model.recipes=updated;model.limits=copy(spec.limits or{});model.demand=copy(spec.demand or{});model.prices=copy(spec.prices or{});model.position=copy(spec.position);model.consumption=copy(spec.consumption or{})
  end)
  self.region:observe_native(city,{nativeVerified=true,stock=actual,population=population})
  binding.identity=identity;binding.baseline=copy(actual);binding.lastPopulation=population;binding.status='native';binding.nativeDirty=false
  if self.region:prepare_native_arrivals(city)==0 then return 'native'end
  model=self.region.state.cities[city]
 end
 if not binding.pending then
  model.materializing=true
  binding.pending=P.new('region-receipt-'..self.nextReceipt,binding.identity,binding.baseline,model.stock);self.nextReceipt=self.nextReceipt+1
  binding.revision=model.revision
 end
 local result=P.step(binding.pending,adapter,16);binding.status=result
 if result=='complete'then
  local _,stock=adapter.snapshot()
  self.region:apply_materialization(city,{nativeVerified=true,revision=binding.revision,stock=stock})
  self.materialized=self.materialized+binding.pending.receipts;binding.lastReceipt=binding.pending.id;binding.pending=nil
  binding.identity=identity;binding.baseline=copy(stock);binding.lastPopulation=population;binding.status='native'
  self.region:observe_native(city,{nativeVerified=true,stock=stock,population=population})
 end
 return result
end
function C:mark_native_dirty(city)
 local binding=self.bindings[city];local model=self.region.state.cities[city];if not binding or not model then return end
 binding.nativeDirty=true
 if not model.online and not model.materializing then self:suspend(city,'native inventory changed during offline authority')end
end
function C:refresh_native(city,identity,stock)
 local binding=assert(self.bindings[city]);local model=assert(self.region.state.cities[city])
 assert(model.online and identity==binding.identity,'full native snapshot identity required')
 local total=0;for _,n in pairs(stock)do total=total+n end
 if total>model.capacity then self.region:atomic(function()self.region.state.cities[city].capacity=total end)end
 self.region:observe_native(city,{nativeVerified=true,stock=stock,population=model.population})
 binding.baseline=copy(stock);binding.nativeDirty=false
end
function C:rename_owner(oldCity,newCity)
 assert(self.bindings[oldCity]and not self.bindings[newCity],'invalid ownership handoff')
 self.region:atomic(function()
  local cities=self.region.state.cities;assert(cities[oldCity]and not cities[newCity],'ownership city conflict')
  cities[newCity]=cities[oldCity];cities[oldCity]=nil;cities[newCity].suspended=false
  for _,route in pairs(self.region.state.shipments)do
   if route.origin==oldCity then route.origin=newCity end
   if route.destination==oldCity then route.destination=newCity end
  end
 end)
 self.bindings[newCity]=self.bindings[oldCity];self.bindings[oldCity]=nil
end
function C:suspend(city,reason)
 self.region:atomic(function()self.region.state.cities[city].suspended=true end)
 self.bindings[city].status='ownership_conflict';self.bindings[city].reason=reason
end
function C:offline(city)
 local model=self.region.state.cities[city];local binding=self.bindings[city]
 if not model or not model.online then return false end
 if binding.nativeDirty then self:suspend(city,'native inventory snapshot not confirmed before unload');return false end
 self.region:resume(city,{city=city,revision=model.revision,nativeVerified=true,stock=binding.baseline,population=binding.lastPopulation})
 binding.status='offline';return true
end
function C:locked(city)local b=self.bindings[city];local c=self.region.state.cities[city];return(b and b.pending~=nil)or(c and c.suspended==true)or false end
function C:checkpoint()return{schema=1,region=copy(self.region.state),bindings=copy(self.bindings),errors=self.errors,materialized=self.materialized,nextReceipt=self.nextReceipt}end
function C.restore(state)
 assert(state.schema==1 and type(state.bindings)=='table','invalid coordinator state')
 local r=C.new();r.region=R.restore(state.region);r.bindings=copy(state.bindings);r.errors=state.errors or 0;r.materialized=state.materialized or 0;r.nextReceipt=state.nextReceipt
 assert(type(r.nextReceipt)=='number'and r.nextReceipt>=1 and r.nextReceipt==math.floor(r.nextReceipt),'invalid receipt sequence')
 for city,b in pairs(r.bindings)do
  local model=assert(r.region.state.cities[city],'binding without city');assert(type(b.identity)=='string'and #b.identity>0 and #b.identity<=8192 and type(b.baseline)=='table'and type(b.lastPopulation)=='number'and b.lastPopulation>=0 and b.lastPopulation==math.floor(b.lastPopulation),'invalid city binding')
  P.new('binding-validation',b.identity,b.baseline,b.baseline)
  if b.pending then b.pending=P.restore(b.pending);assert(model.materializing==true and not model.online,'invalid native handoff')else assert(not model.materializing,'handoff missing native transaction')end
 end
 return r
end
return C
