-- Aggregate buffers across ALL machines, rather than reserving one machine's
-- inputs for an entire city. Pure calculations; never creates stock or workers.
local R={}
function R.calculate(recipes,population,basePopulation,construction,hours)
 hours=hours or 8;assert(type(hours)=='number'and hours>0 and hours<=168,'invalid buffer period')
 assert(type(population)=='number'and population>=0 and type(basePopulation)=='number'and basePopulation>0,'invalid workforce')
 local workforce=0
 for _,r in pairs(recipes)do if r.available~=false then workforce=workforce+r.workers end end
 local factor=math.min(1,population/basePopulation,population/math.max(1,workforce))
 local demand,rates={},{}
 for _,r in pairs(recipes)do
  for sid in pairs(r.output)do demand[sid]=math.max(demand[sid]or 0,2)end
  if r.available~=false then for sid,n in pairs(r.input)do rates[sid]=(rates[sid]or 0)+n*r.rate*factor end end
 end
 for sid,rate in pairs(rates)do demand[sid]=math.max(demand[sid]or 0,math.ceil(rate*hours-1e-9))end
 for sid,n in pairs(construction or{})do
  assert(type(n)=='number'and n>=0 and n==math.floor(n),'invalid construction request')
  demand[sid]=(demand[sid]or 0)+n
 end
 return demand,rates
end
return R
