# Стенды, не релиз

Список результатов с измеренными строками — [RUNS-RU.md](RUNS-RU.md), разбор методов — [REPORT-RU.md](REPORT-RU.md). Игровые данные и сейвы в GitHub не отправляются.

Собирать по одной версии исходника (.NET 11, Meitou 0.36.0):

```powershell
dotnet build LimitsProbe.csproj -c Release "-p:MeitouClientDirectory=<отдельная копия Meitou>" "-p:ProbeFile=LimitsProbe.Long.cs"
```

В изолированной папке модов создать временный мод с собственным валидным пустым .mod локально и манифестом apiVersion=10, gameVersion=0.36.0, entry=LimitsProbe, assemblies=[LivingEconomyBridge.Meitou.dll]. Отдельные mods.cfg, MEITOU_DATA_DIR, папка контроля и логов. Только собственная лабораторная папка Kenshi как KENSHI_PATH. Аргумент --load указывает на копию Bridge-QA-Limits; LEB_LIMIT_SAVE — тот же абсолютный путь. Зонд во всех вариантах отказывается от других сейвов. Не добавлять в активную сборку.

- LimitsProbe.Long.cs: LEB_LIMIT_MODE=active/far/build. На сохранённом стенде с известными сайтами Well III и поля замер от тика 600 до 4200. far: до старта измерения выбрать всех наблюдателей, убрать их в удалённую зону; проверить три явных False перед зачётом. Никаких перемещений после старта. build: записывает нативный незавершённый проект; это отдельный изменяющий копию тест.
- LimitsProbe.FarOff.cs: far_off выставляет альтернативную настройку только в памяти стенда до тика 600.
- LimitsProbe.HireRetry.cs: hire_control/hire_move; не задавать ID кандидата. Сверить сопоставимость мира и времени выбора, допуск двигателя не равен выполнению приказа.
- LimitsProbe.Mine.cs: build_full/build_short; подготовить 3 или 2 Building Material выбранному персонажу до тика 600, засчитать только если прямые показания инвентаря совпадают. На тике 600 тестовый проект и нативный приказ; после этого не выдавать материалы. build_reload читает известный ID площадки в точном клоне результата, не создавая новую.
- dotnet run --project ReadNativeRecipes.csproj "-p:MeitouClientDirectory=<...>" -- "<каталог Meitou>" "<лабораторная папка data>": чтение нативно объединённых четырёх BaseFiles и рецептов, без мутаций игры.
