-- Bounded data-only serialization. Does not evaluate Lua or load executable text.
local C={}
local LIMIT=8*1024*1024
local function finite(n)return n==n and n~=math.huge and n~=-math.huge end
local function encode_raw(value)
 local chunks,seen,nodes={}, {},0;local bytes=0
 local function out(s)bytes=bytes+#s;assert(bytes<=LIMIT,'state too large');chunks[#chunks+1]=s end
 local write
 write=function(v,depth)
  nodes=nodes+1;assert(nodes<=250000 and depth<=32,'state complexity limit')
  local kind=type(v)
  if v==nil then out('z')
  elseif kind=='boolean'then out(v and 't'or 'f')
  elseif kind=='string'then out('s'..#v..':'..v)
  elseif kind=='number'then assert(finite(v),'nonfinite number');local s=string.format('%.17g',v);out('d'..#s..':'..s)
  elseif kind=='table'then
   assert(not seen[v],'cyclic state');seen[v]=true
   local keys={};for k in pairs(v)do
    assert(type(k)=='string'or(type(k)=='number'and finite(k)),'invalid state key');keys[#keys+1]=k
   end
   table.sort(keys,function(a,b)if type(a)~=type(b)then return type(a)<type(b)end;return a<b end)
   out('m'..#keys..':');for _,k in ipairs(keys)do write(k,depth+1);write(v[k],depth+1)end
   seen[v]=nil
  else error('unsupported state type '..kind)end
 end
 out('LEB_DATA_1\n');write(value,0);return table.concat(chunks)
end
local function decode_raw(blob)
 assert(type(blob)=='string'and #blob<=LIMIT and blob:sub(1,11)=='LEB_DATA_1\n','invalid state header')
 local pos,nodes=12,0
 local function size()
  local a,b,raw=blob:find('(%d+):',pos);assert(a==pos and #raw<=8,'invalid state length')
  local n=tonumber(raw);assert(n<=LIMIT,'oversized state field');pos=b+1;return n
 end
 local read
 read=function(depth)
  nodes=nodes+1;assert(nodes<=250000 and depth<=32,'state complexity limit')
  local tag=blob:sub(pos,pos);pos=pos+1
  if tag=='z'then return nil elseif tag=='t'then return true elseif tag=='f'then return false
  elseif tag=='s'or tag=='d'then
   local n=size();assert(pos+n-1<=#blob,'truncated state');local s=blob:sub(pos,pos+n-1);pos=pos+n
   if tag=='s'then return s end
   local number=tonumber(s);assert(number and finite(number),'invalid state number');return number
  elseif tag=='m'then
   local n=size();assert(n<=100000,'too many state entries');local t,keys={},{}
   for _=1,n do
    local k=read(depth+1);assert(type(k)=='string'or type(k)=='number','invalid state key')
    assert(not keys[k],'duplicate state key');keys[k]=true
    local v=read(depth+1);assert(v~=nil,'nil map value');t[k]=v
   end
   return t
  end
  error('invalid state tag')
 end
 local value=read(0);assert(pos==#blob+1,'trailing state data');return value
end
local function checksum(s)
 local a,b=1,0
 for i=1,#s do a=(a+s:byte(i))%65521;b=(b+a)%65521 end
 return b*65536+a
end
-- GameData strings pass through native text serialization. Keep their entire
-- transport ASCII, including UTF-8 names and embedded zero bytes.
function C.encode(value)
 local raw=encode_raw(value)
 assert(#raw<=(LIMIT-64)/2,'state transport too large')
 local hex=raw:gsub('.',function(c)return string.format('%02x',c:byte())end)
 return 'LEB_HEX_2\n'..#raw..':'..string.format('%.0f',checksum(raw))..':'..hex
end
function C.decode(blob)
 assert(type(blob)=='string'and #blob<=LIMIT,'invalid state transport')
 if blob:sub(1,10)=='LEB_HEX_2\n'then
  local size,sum,hex=blob:match('^LEB_HEX_2\n(%d+):(%d+):([0-9a-f]+)$')
  assert(size and #size<=8 and #sum<=10,'invalid state envelope')
  local count=tonumber(size)
  assert(count<=(LIMIT-64)/2 and #hex==2*count,'truncated state envelope')
  local raw=hex:gsub('..',function(pair)return string.char(tonumber(pair,16))end)
  assert(checksum(raw)==tonumber(sum),'state checksum mismatch')
  return decode_raw(raw)
 end
 return decode_raw(blob) -- Preserve readable legacy saves.
end
return C
