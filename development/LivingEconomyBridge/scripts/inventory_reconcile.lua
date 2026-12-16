-- Resumable, compare-before-write reconciliation. Data-only checkpoints.
-- Exactly one native unit may be in flight; a saved in-flight receipt is
-- resolved from the actual inventory before another mutation is attempted.
local Codec=require('state_codec');local Policy=require('production_policy')
local P={}
local function copy(v)return Codec.decode(Codec.encode(v))end
local function qty(n)assert(type(n)=='number'and n==math.floor(n)and n>=0 and n<=2147483647,'invalid reconcile quantity');return n end
local function same(a,b)for k,v in pairs(a)do if v~=(b[k]or 0)then return false end end;for k,v in pairs(b)do if v~=(a[k]or 0)then return false end end;return true end
local function stock(t)assert(type(t)=='table','stock required');for sid,n in pairs(t)do assert(Policy.allows(sid),'non-base item in materialization');qty(n)end end
function P.new(id,identity,before,after)
 assert(type(id)=='string'and #id>0 and #id<=256 and type(identity)=='string'and #identity>0 and #identity<=8192,'invalid reconcile identity')
 stock(before);stock(after);local goods={};for sid in pairs(before)do goods[sid]=true end;for sid in pairs(after)do goods[sid]=true end
 local removals,additions={},{};local total=0
 for sid in pairs(goods)do local delta=(after[sid]or 0)-(before[sid]or 0)
  if delta<0 then removals[#removals+1]={sid=sid,delta=-1,remaining=-delta} elseif delta>0 then additions[#additions+1]={sid=sid,delta=1,remaining=delta}end
  total=total+math.abs(delta)
 end
 assert(total<=8192,'reconcile batch exceeds bounded native changes')
 local function sort(a,b)return a.sid<b.sid end;table.sort(removals,sort);table.sort(additions,sort)
 for _,o in ipairs(additions)do removals[#removals+1]=o end
 return{id=id,identity=identity,schema=1,expected=copy(before),target=copy(after),operations=removals,index=1,status='pending',receipts=0}
end
function P.verify(tx)
 assert(tx.schema==1 and type(tx.id)=='string'and type(tx.identity)=='string','invalid reconciliation')
 stock(tx.expected);stock(tx.target);qty(tx.index);qty(tx.receipts)
 assert(type(tx.operations)=='table'and #tx.operations<=1116 and tx.index>=1 and tx.index<=#tx.operations+1,'invalid reconcile cursor')
 assert(tx.status=='pending'or tx.status=='complete'or tx.status=='conflict','invalid reconcile status')
 local calculated=copy(tx.expected);local total=0
 for i,o in ipairs(tx.operations)do assert(Policy.allows(o.sid)and(o.delta==1 or o.delta==-1),'invalid reconcile operation');qty(o.remaining)
  assert(i>=tx.index or o.remaining==0,'acknowledged operation retains units')
  if i>=tx.index then calculated[o.sid]=(calculated[o.sid]or 0)+o.delta*o.remaining;total=total+o.remaining end
 end
 stock(calculated);assert(total<=8192 and same(calculated,tx.target),'reconcile plan does not conserve declared delta')
 if tx.inflight then local f=tx.inflight;assert(f.index==tx.index and f.sid==tx.operations[tx.index].sid and f.delta==tx.operations[tx.index].delta and tx.operations[tx.index].remaining>0,'invalid in-flight receipt')end
 if tx.status=='complete'then assert(tx.index==#tx.operations+1 and not tx.inflight and same(tx.expected,tx.target),'invalid completed receipt')end
 return true
end
function P.restore(t)local tx=copy(t);P.verify(tx);return tx end
local function acknowledge(tx)
 local op=tx.operations[tx.index];tx.expected[op.sid]=(tx.expected[op.sid]or 0)+op.delta;op.remaining=op.remaining-1;tx.receipts=tx.receipts+1;tx.inflight=nil
 if op.remaining==0 then tx.index=tx.index+1 end
end
function P.step(tx,adapter,budget)
 P.verify(tx);qty(budget);assert(budget<=16,'native work budget exceeded')
 if tx.status~='pending'then return tx.status end
 local identity,current=adapter.snapshot();stock(current)
 if identity~=tx.identity then tx.status='conflict';tx.reason='inventory_identity_changed';return tx.status end
 if tx.inflight then
  local after=copy(tx.expected);local f=tx.inflight;after[f.sid]=(after[f.sid]or 0)+f.delta
  if same(current,after)then acknowledge(tx)
  elseif same(current,tx.expected)then tx.inflight=nil
  else tx.status='conflict';tx.reason='ambiguous_inflight_receipt';return tx.status end
 end
 if not same(current,tx.expected)then tx.status='conflict';tx.reason='external_inventory_change';return tx.status end
 for _=1,budget do
  if tx.index>#tx.operations then break end
  local op=tx.operations[tx.index]
  if adapter.allowed(op.sid)~=true then tx.status='conflict';tx.reason='item_policy_changed';break end
  tx.inflight={index=tx.index,sid=op.sid,delta=op.delta}
  local ok,accepted,why=pcall(adapter.applyOne,op.sid,op.delta)
  local id,observed=adapter.snapshot();stock(observed)
  if id~=tx.identity then tx.status='conflict';tx.reason='identity_changed_during_native_write';break end
  local expectedAfter=copy(tx.expected);expectedAfter[op.sid]=(expectedAfter[op.sid]or 0)+op.delta
  if same(observed,expectedAfter)then acknowledge(tx)
  elseif same(observed,tx.expected)then
   tx.inflight=nil;tx.reason=ok and(why or 'native_rejected')or tostring(accepted)
   if not ok then tx.nativeErrors=(tx.nativeErrors or 0)+1;if tx.nativeErrors>=3 then tx.status='conflict';tx.reason='repeated_native_api_error'end end
   break
  else tx.status='conflict';tx.reason='native_receipt_mismatch';break end
 end
 if tx.status=='pending'and tx.index>#tx.operations then tx.status='complete';tx.reason=nil end
 P.verify(tx);return tx.status
end
return P
