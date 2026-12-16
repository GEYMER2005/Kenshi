-- Resource-backed development ledger. Native placement/AI jobs are a separate adapter.
local Codec=require('state_codec');local Policy=require('production_policy')
local D={};D.__index=D
local function copy(v)return Codec.decode(Codec.encode(v))end
local function id(v)assert(type(v)=='string'and #v>0 and #v<=200,'invalid development ID');return v end
local function amount(v)assert(type(v)=='number'and v>=0 and v<=2147483647 and v==math.floor(v),'invalid development quantity');return v end
function D.new(engine)
 local self=setmetatable({engine=engine},D)
 if not engine.state.development then engine.state.development={schema=1,cities={},projects={},claims={}}end
 self:verify();return self
end
function D:state()return self.engine.state.development end
function D:city(name,warehouse,account,workers)
 id(name);local s=self:state();assert(not s.cities[name],'city already registered')
 assert(self.engine.state.warehouses[warehouse]and self.engine.state.accounts[account]~=nil,'city stock and money required')
 local seen={};for _,worker in ipairs(workers)do id(worker);assert(not seen[worker],'duplicate city worker');seen[worker]=true;assert(self.engine.state.entities[worker],'worker must be an existing person')end
 s.cities[name]={warehouse=warehouse,account=account,workers=copy(workers),owner=name}
 self:verify()
end
function D:existing_machine(city,recipe)
 local c=assert(self:state().cities[city],'unknown city')
 for name,station in pairs(self.engine.state.stations)do
  if station.warehouse==c.warehouse and station.recipe==recipe then return name end
 end
end
function D:assess(city,spec)
 local c=assert(self:state().cities[city],'unknown city')
 local recipe=assert(self.engine.state.recipes[spec.recipe],'recipe must be registered')
 Policy.check_outputs(recipe.output)
 local machine=self:existing_machine(city,spec.recipe)
 if machine and not spec.expansionDemandVerified then return{status='use_existing',machine=machine}end
 local missing={};for sid,n in pairs(spec.materials)do amount(n);local shortage=n-self.engine:balance(c.warehouse,sid);if shortage>0 then missing[sid]=shortage end end
 local free={};for _,worker in ipairs(c.workers)do
  local person=self.engine.state.entities[worker]
  if person and person.alive and not self:state().claims[worker]then free[#free+1]=worker end
 end
 table.sort(free)
 local status='ready'
 if next(missing)then status='order_materials'
 elseif self.engine.state.accounts[c.account]<spec.wages then status='need_money'
 elseif #free<spec.workers then status='need_workers'
 elseif not spec.site or spec.site.validated~=true or spec.site.collisionFree~=true then status='need_validated_site'
 elseif spec.site.kind=='factory_camp'and spec.site.sustainedDeficit~=true then status='camp_not_justified'
 elseif spec.indoors and spec.site.indoors~=true then status='need_indoor_site'
 elseif not spec.indoors and spec.site.indoors==true then status='need_outdoor_site'
 elseif spec.power>0 and(spec.site.availablePower or 0)<spec.power then status='need_power_supply'end
 return{status=status,missing=missing,workers=free,materialOrderRequired=next(missing)~=nil}
end
function D:start(stream,seq,project,city,spec,builderAccount)
 id(project);id(city);id(builderAccount)
 for _,field in ipairs({'wages','workers','power','duration'})do amount(spec[field])end
 assert(spec.duration>0 and spec.workers>0,'construction needs workers and time')
 return self.engine:atomic(stream,seq,function()
  assert(not self:state().projects[project],'duplicate construction project')
  assert(self.engine.state.accounts[builderAccount]~=nil,'existing builder account required')
  local plan=self:assess(city,spec);assert(plan.status=='ready','construction pending: '..plan.status)
  local c=self:state().cities[city];assert(builderAccount~=c.account,'builder and city accounts must differ')
  local warehouse='build:'..project;local escrow='escrow:'..project
  assert(not self.engine.state.warehouses[warehouse]and not self.engine.state.accounts[escrow],'project reserve collision')
  self.engine:warehouse(warehouse,'reserve');self.engine.state.accounts[escrow]=0
  self.engine:_move(c.warehouse,warehouse,spec.materials)
  self.engine.state.accounts[c.account]=self.engine.state.accounts[c.account]-spec.wages
  self.engine.state.accounts[escrow]=spec.wages
  local workers={};for i=1,spec.workers do local worker=plan.workers[i];workers[i]=worker;self:state().claims[worker]=project end
  self:state().projects[project]={city=city,spec=copy(spec),warehouse=warehouse,escrow=escrow,builder=builderAccount,workers=workers,
   readyAt=self.engine.state.clock+spec.duration,status='building',nativePlacementVerified=false}
  self:verify();return copy(self:state().projects[project])
 end)
end
function D:complete(stream,seq,project,nativeReceipt)
 return self.engine:atomic(stream,seq,function()
  local p=assert(self:state().projects[project],'unknown project');assert(p.status=='building','project not building')
  assert(self.engine.state.clock>=p.readyAt,'construction takes time')
  -- A timer cannot turn a planned structure into a real Kenshi building.
  assert(type(nativeReceipt)=='table'and nativeReceipt.project==project and nativeReceipt.constructionComplete==true,'native construction receipt required')
  id(nativeReceipt.buildingHandle)
  for other,finished in pairs(self:state().projects)do
   assert(other==project or finished.buildingHandle~=nativeReceipt.buildingHandle,'native building receipt already used')
  end
  for _,worker in ipairs(p.workers)do assert(self.engine.state.entities[worker].alive,'worker no longer available')end
  local stock=self.engine.state.warehouses[p.warehouse].stock
  for sid,n in pairs(p.spec.materials)do assert((stock[sid]or 0)>=n,'construction materials missing')end
  for sid,n in pairs(p.spec.materials)do stock[sid]=stock[sid]-n;self.engine.state.used[sid]=(self.engine.state.used[sid]or 0)+n end
  local money=self.engine.state.accounts[p.escrow];self.engine.state.accounts[p.builder]=self.engine.state.accounts[p.builder]+money;self.engine.state.accounts[p.escrow]=0
  for _,worker in ipairs(p.workers)do self:state().claims[worker]=nil end
  p.status='complete';p.nativePlacementVerified=true;p.buildingHandle=nativeReceipt.buildingHandle
  self:verify()
 end)
end
function D:cancel(stream,seq,project)
 return self.engine:atomic(stream,seq,function()
  local p=assert(self:state().projects[project],'unknown project');assert(p.status=='building','project not building')
  local c=self:state().cities[p.city]
  self.engine:_move(p.warehouse,c.warehouse,p.spec.materials)
  self.engine.state.accounts[c.account]=self.engine.state.accounts[c.account]+self.engine.state.accounts[p.escrow];self.engine.state.accounts[p.escrow]=0
  for _,worker in ipairs(p.workers)do self:state().claims[worker]=nil end
  p.status='cancelled';self:verify()
 end)
end
function D:verify()
 local s=self:state();assert(type(s)=='table'and s.schema==1 and type(s.cities)=='table'and type(s.projects)=='table'and type(s.claims)=='table','invalid development state')
 local claims={}
 for name,c in pairs(s.cities)do
  id(name);assert(self.engine.state.warehouses[c.warehouse]and self.engine.state.accounts[c.account]~=nil,'invalid city accounts')
  assert(type(c.workers)=='table','invalid city workers');for _,worker in ipairs(c.workers)do assert(self.engine.state.entities[worker],'missing city person')end
 end
 for name,p in pairs(s.projects)do
  id(name);assert(s.cities[p.city]and self.engine.state.warehouses[p.warehouse]and self.engine.state.accounts[p.escrow]~=nil,'invalid project reserve')
  assert(p.status=='building'or p.status=='complete'or p.status=='cancelled','invalid project status')
  assert(self.engine.state.accounts[p.builder]~=nil,'missing builder account');amount(p.readyAt)
  if p.status=='building'then
   assert(self.engine.state.accounts[p.escrow]==p.spec.wages,'construction money reservation mismatch')
   for sid,n in pairs(p.spec.materials)do amount(n);assert(self.engine:balance(p.warehouse,sid)>=n,'construction stock reservation mismatch')end
   for _,worker in ipairs(p.workers)do assert(not claims[worker]and s.claims[worker]==name,'worker assigned twice');claims[worker]=name end
  else assert(self.engine.state.accounts[p.escrow]==0,'finished project retains wages')end
 end
 for worker,project in pairs(s.claims)do assert(claims[worker]==project,'orphan worker reservation')end
 return true
end
return D
