# LivingEconomyBridge 0.1.3-alpha.30.q036.1: один отдельный QA-кандидат

- Meitou 0.36.0, mod API 10, .NET 11. Стабильный профиль и main не изменены.
- Чистый запуск из архива без параметров: один мод, ноль ошибок загрузки, кошелёк 50→50 за 657 тиков, новый QA-сейв принят.
- Один отдельно указанный склад Адмага: два холодных запуска из архива, в обоих из нативной записи восстановлены ровно две единицы, не четыре. Сейв реально пересохранён после каждого.
- Отдельные .36 прогоны подтверждают поставку, торговлю, HUD, пополнение и ферму; это не доказывает работу нескольких городов или всех режимов вместе.

## Воспроизведение исходников

Используйте временный checkout, закреплённый на `75d82a1f6eff300828fb4823f8ca950d1d76e895`. Примените оба патча из `../Legacy036`, затем наложите файлы из `../Legacy036-Revisions/overlay`. Создайте **новую пустую** папку сборки и перенесите в неё только:

```text
FreightFormation036.cs
InventoryTransfer.cs
LocalProcurement.cs
LocalProcurementDelivery.cs
LocalSupplierSelection.cs
NativeFreightRoute.cs
PhysicalBasket036.cs
PhysicalLots036.cs
ProcurementRestockPolicy.cs
ProcurementSettlement.cs
ScopedProcurement.cs
ScopedShopPorter.Orders.cs
ScopedShopPorterUi.cs
SharedWarehouseReservations.cs
ShopPorterLedger.cs
VanillaItemIds.txt
```

Скопируйте `../Farm036/ScopedAutoHaul.cs`, затем всё из `overlay` в ту же папку. Не собирайте весь старый каталог, иначе старые хуки и недопортированные классы будут включены автоматически. Сборка: `dotnet build LivingEconomyBridge.Meitou.csproj -c Release -warnaserror -p:MeitouClientDirectory=<официальный клиент 0.36.0>`.

Упаковка: собственная DLL, манифест и новая **пустая** FCS-запись мода, созданная штатным FcsWriter. Без файла конфигурации не запускается ни одна проверяемая функция. Никогда не копируйте персональные сейвы, бинарники игры или тестовые журналы в репозиторий. У этого кандидата настройка прилавка привязана к отдельной QA-копии, а нативная защита назначается отдельным точным правилом.

ZIP SHA-256: `D738C9C6C7F83494495DC9784E4A095BE9195D6609F4B80589C9647BDE1BD3B4`. DLL SHA-256: `804255F0CB10F9226613D42BB48728AC59D684DACEAEAFA39729453E1B55C1EA`.
