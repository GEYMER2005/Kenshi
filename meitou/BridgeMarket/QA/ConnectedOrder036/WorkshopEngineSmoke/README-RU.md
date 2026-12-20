# Smoke через настоящий API Meitou 0.36.0

Малый синтетический FCS-мир внутри настоящего движка. Не грузит Kenshi, Workshop или сейвы пользователя, не выполняет cold-сохранение. Нативно создаёт одну единицу без оператора без подкладывания, отключает питание, изымает через команду слота -2, подтверждает отказ специального чужого склада, затем передаёт в разрешённый. Повтор с пустым выходом и обе кассы проверены.

Собрать .NET 11: `dotnet build WorkshopEngineSmoke.csproj -c Release -p:MeitouClientDirectory="<официальная распаковка Meitou 0.36.0>"`. На Linux добавить ту же распаковку в `LD_LIBRARY_PATH` и выполнить `dotnet bin/Release/net11.0/LivingEconomyBridge.WorkshopEngineSmoke.dll`. Локальная сборка прошла SDK 11.0.101, предупреждений и ошибок нет; ожидается `cases=7 syntheticWorld=True actualGameSave=False`.
