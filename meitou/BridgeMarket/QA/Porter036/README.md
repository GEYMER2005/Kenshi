# Грузчик .36: отдельно от действующей логистики

В QA-сборку `QA/Legacy036` добавлены `ScopedShopPorter.cs`, `ScopedShopPorter.Orders.cs`, `ScopedShopPorterUi.cs`, `ShopPorterLedger.cs`, `SharedWarehouseReservations.cs` из `75d82a1f6eff300828fb4823f8ca950d1d76e895`. В Initialize вместо `ScopedProcurementOrder.Register(context)` включить `ScopedShopPorter.Register(context)`. Старую конструкцию `var native` + `ScopedNativeRestock.Register(context,native)` заменить явным отказом при `rules.Any(set => set.NativeShopBuilding is not null)`; эксперимент только с двумя машинами хранения. Включать только для точного QA-сейва.

`Program.cs` компилируется вместе с исходниками кандидата в отдельном `net11.0` Console-проекте, с официальными ссылками Meitou 0.36 (MeitouClient, Meitou.Core, Meitou.Data, Meitou.Simulation, 0Harmony) и `VanillaItemIds.txt` как `Bridge.VanillaItemIds`. Проверяет движок инвентаря, не создаёт мир и не объявляет готовой витрину.
