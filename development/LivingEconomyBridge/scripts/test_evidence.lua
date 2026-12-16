-- Data-only JSON: never evaluates text or follows native pointers.
local E={}
local function quote(s)return '"'..s:gsub('[%z\1-\31\\"]',function(c)return string.format('\\u%04x',string.byte(c))end)..'"'end
function E.json(v,depth)
 depth=depth or 0;assert(depth<24,'evidence nesting limit')
 local t=type(v)
 if t=='nil'then return 'null' elseif t=='boolean'then return tostring(v) elseif t=='number'then assert(v==v and math.abs(v)<math.huge,'nonfinite evidence');return tostring(v) elseif t=='string'then return quote(v) end
 assert(t=='table','non-data evidence');local keys={};for k in pairs(v)do assert(type(k)=='string'or type(k)=='number','invalid key');keys[#keys+1]=k end
 table.sort(keys,function(a,b)return tostring(a)<tostring(b)end);local out={}
 for _,k in ipairs(keys)do out[#out+1]=quote(tostring(k))..':'..E.json(v[k],depth+1)end
 return '{'..table.concat(out,',')..'}'
end
function E.bounded(source,limit)
 local out={};local keys={};for k in pairs(source or{})do keys[#keys+1]=k end
 table.sort(keys,function(a,b)return tostring(a)<tostring(b)end)
 for n=1,math.min(#keys,limit)do out[tostring(keys[n])]=source[keys[n]]end
 return out,#keys>limit
end
return E
