-- Data-only test preflight. Loading a module is not a gameplay success.
local R={build='LEB-20261123-compatibility-1'}
local modules={
 {'market','Цены','KenshiNativeMarket','enabled'},
 {'industry','Станки и достройка','LEBNativeIndustry','enabled'},
 {'freight','Переноска товаров','LEBLogistics','blocked'},
 {'regional','Фоновая экономика','LEBRegional','disabled'},
 {'intel','Сведения торговцев','LEBIntel','disabled'},
 {'evidence','Журнал проверки','LEBEvidence','disabled'}
}
function R.snapshot(env)
 env=env or _G;local result={build=R.build,recording=env.LEBTest and env.LEBTest.active==true or false,modules={},ready=true,
  unavailable={'new_building_placement','new_factory_camps','new_caravan_squads','player_merchant_profession','unvisited_city_bootstrap'}}
 for _,definition in ipairs(modules)do
  local module=env[definition[3]];local status='missing'
  if type(module)=='table'then
   local blocked=definition[4]=='enabled'and module.enabled==false or definition[4]~='enabled'and module[definition[4]]==true
   status=blocked and 'disabled'or((module.errors or 0)>0 and 'errors'or 'loaded')
  end
  if status~='loaded'then result.ready=false end
  result.modules[definition[1]]={label=definition[2],status=status,errors=type(module)=='table'and(module.errors or 0)or 0}
 end
 local industry=env.LEBNativeIndustry or{};local freight=env.LEBLogistics or{};local regional=env.LEBRegional or{}
 result.counts={industryCycles=industry.cycles or 0,constructionOrders=industry.constructionOrders or 0,
  constructionPicked=industry.constructionPicked or 0,constructionCompleted=industry.constructionCompleted or 0,
  freightUnits=freight.moved or 0,regionalCycles=regional.cycles or 0}
 result.blueprints=0
 for _,station in pairs(industry.stations or{})do if station.construction then result.blueprints=result.blueprints+1 end end
 return result
end
function R.render(env)
 local s=R.snapshot(env);local lines={'ПРОВЕРКА МОДА','Сборка: '..s.build,
  'Запись: '..(s.recording and 'идёт'or 'остановлена'),
  'Shift + минус: начать / закончить запись','------------------------------------------------'}
 local status={missing='не загружен',disabled='остановлен',errors='есть ошибки',loaded='загружен; работу проверяем в игре'}
 for _,definition in ipairs(modules)do local module=s.modules[definition[1]];lines[#lines+1]=module.label..': '..status[module.status]end
 lines[#lines+1]='------------------------------------------------'
 lines[#lines+1]='Циклы станков: '..s.counts.industryCycles
 lines[#lines+1]='Задания строителям: '..s.counts.constructionOrders
 lines[#lines+1]='Взято материалов со складов: '..s.counts.constructionPicked
 lines[#lines+1]='Наблюдалось завершений достройки: '..s.counts.constructionCompleted
 lines[#lines+1]='Физически перенесено товаров: '..s.counts.freightUnits
 lines[#lines+1]='Циклы фоновой экономики: '..s.counts.regionalCycles
 if s.blueprints==0 then lines[#lines+1]='Достройка: подходящих незавершённых станков пока не обнаружено'end
 lines[#lines+1]='------------------------------------------------'
 lines[#lines+1]='Для достройки нужен незавершённый станок NPC, свободный рабочий и настоящие материалы.'
 lines[#lines+1]='Ноль заданий без этих условий не подтверждает поломку.'
 lines[#lines+1]='Ещё не подключены: новые здания и лагеря, новые караванные отряды, профессия торговца игрока, непосещённые города.'
 return table.concat(lines,'\n')
end
return R
