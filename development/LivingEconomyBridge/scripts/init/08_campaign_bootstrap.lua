local Store=require('save_store')
-- Automatic per-campaign lifecycle, independent of player names and save slots.
-- Does NOT replace native inventories or claim world production is integrated.
local F=require('finite_supply');local C=require('state_codec');local Development=require('industrial_development')
local B={engine=nil,campaign=nil,disabled=false,sequence=0,frames=0};_G.LEBCampaign=B
local KEY='LivingEconomyBridge.campaign.v1'
function B.ensure()
 if B.disabled or B.engine then return B.engine end
 local player=type(getPlayerInterface)=='function'and getPlayerInterface()or nil
 if not player or not player:getAnyPlayerCharacter()then return nil end
 B.sequence=B.sequence+1
 -- No global random seed or player-specific directory participates in identity.
 B.campaign='campaign-'..os.time()..'-'..B.sequence..'-'..tostring({}):gsub('[^%w]','')
 B.engine=F.new(B.campaign);B.engine.state.productionPolicy='vanilla-only-v1';B.engine:finish_bootstrap();B.development=Development.new(B.engine)
 print('[LEBCampaign] INITIALIZED '..B.campaign..' rules=1; native_stock_binding=false')
 return B.engine
end
function B.reset()B.engine=nil;B.development=nil;B.campaign=nil;B.disabled=false;B.frames=0 end
function B.save(_,data)
 local engine=B.ensure();if not engine then return end
 Store.write(data,KEY,C.encode({schema=1,rules=1,campaign=B.campaign,engine=engine:checkpoint()}))
end
function B.load(_,data)
 B.reset()
 local ok,err=pcall(function()
  local blob=Store.read(data,KEY)
  if not blob or blob==''then B.ensure();return end
  local payload=C.decode(blob)
  assert(payload.schema==1 and payload.rules==1 and type(payload.campaign)=='string','unsupported campaign rules')
  local engine=F.restore(payload.engine);assert(engine.state.world==payload.campaign,'campaign identity mismatch')
  engine.state.productionPolicy='vanilla-only-v1';local development=Development.new(engine)
  B.campaign=payload.campaign;B.engine=engine;B.development=development
 end)
 if not ok then B.disabled=true;print('[LEBCampaign] LOAD_ERROR automatic initialization disabled: '..tostring(err))end
end
if type(Events)=='table'and type(Events.on)=='function'then
 Events.on('PlayerInterface::_CONSTRUCTOR',B.reset)
 Events.on('PlayerInterface::loadFromSerialise',B.load)
 Events.on('PlayerInterface::serialise',function(self,data)
  local ok,err=pcall(B.save,self,data);if not ok then print('[LEBCampaign] SAVE_ERROR '..tostring(err))end
 end)
 Events.on('GameWorld::charsUpdate',function()B.frames=B.frames+1;if not B.engine and not B.disabled and B.frames%120==0 then B.ensure()end end)
end
