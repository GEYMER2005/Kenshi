-- Manual test recording, not an automatic claim of gameplay correctness.
local Readiness=require('test_readiness')
local T={active=false,sequence=0,lastToggle=-100};_G.LEBTest=T
local function metrics()
 local m=KenshiNativeMarket or{};local r=LEBSupplyRuntime or{};local i=LEBIntel or{};local g=LEBRestockGuard or{}
 local counters=r.state and r.state.counters or{}
 local industry=LEBNativeIndustry or{}
 local logistics=LEBLogistics or{};local regional=LEBRegional or{}
 return{evidenceErrors=LEBEvidence and LEBEvidence.errors or 0,regionalErrors=regional.errors or 0,regionalCycles=regional.cycles or 0,regionalNativeFlushes=regional.nativeFlushes or 0,regionalMaterialized=regional.coordinator and regional.coordinator.materialized or 0,marketErrors=m.errors or 0,supplyErrors=r.errors or 0,intelErrors=i.errors or 0,guardErrors=g.errors or 0,guardConflicts=g.conflicts or 0,guardPins=g.pins or 0,industryErrors=industry.errors or 0,industryOrders=industry.orders or 0,industryQueues=industry.queues or 0,constructionOrders=industry.constructionOrders or 0,constructionPicked=industry.constructionPicked or 0,constructionCompleted=industry.constructionCompleted or 0,industryCycles=industry.cycles or 0,routeErrors=logistics.errors or 0,routeTransfers=logistics.moved or 0,
  priceChanges=m.changes or 0,priceOverrides=m.overrides or 0,stockChanges=counters.stockChanges or 0,
  purchases=i.book and #i.book.state.receipts or 0,windowOpens=LEBControls and LEBControls.opens or 0}
end
T.metrics=metrics
local function log(s)print('[LEBTest] '..s)end
function T.toggle()
 local now=os.clock();if now-T.lastToggle<.35 then return end;T.lastToggle=now
 if not T.active then
  T.sequence=T.sequence+1;T.before=metrics();T.active=true
  if LEBEvidence then LEBEvidence.capture('start')end
  log('START session='..T.sequence..' build='..Readiness.build..' manual game check; Shift+main-row minus stops recording')
 else
  if LEBEvidence then LEBEvidence.capture('stop')end
  local current=metrics();local errors=0
  log('STOP session='..T.sequence)
  local keys={};for key in pairs(current)do keys[#keys+1]=key end;table.sort(keys)
  for _,key in ipairs(keys)do
   local delta=current[key]-(T.before[key]or 0);log('METRIC '..key..' delta='..delta..' total='..current[key])
   if key:find('Errors',1,true)then errors=errors+math.max(0,delta)end
  end
  log('RESULT '..(errors==0 and 'NO_NEW_SCRIPT_ERRORS'or 'SCRIPT_ERRORS_OBSERVED')..'; gameplay and UI outcomes require review, not automatic PASS')
  T.active=false;T.before=nil
 end
 if LEBWindow and LEBWindow.window then pcall(LEBWindow.refresh)end
end
function T.abort()
 if T.active and LEBEvidence then LEBEvidence.capture('abort')end
 if T.active then log('ABORT session='..T.sequence..' world changed; no completion result')end
 T.active=false;T.before=nil;T.lastToggle=-100
end
if type(Events)=='table'and type(Events.on)=='function'then
 Events.on('PlayerInterface::_CONSTRUCTOR',T.abort)
 Events.on('PlayerInterface::loadFromSerialise',T.abort)
 log('READY Shift+main-row minus starts/stops manual recording')
end
