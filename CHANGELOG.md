# История изменений

## Рабочая ветка ConnectedOrder036 · не релиз

- Собраны единые [задачи](TASKS.md), [дефекты](BUGS.md), [результаты испытаний](TEST_RESULTS.md) и [точка возобновления](HANDOFF.md), отдельно от исторических релизов.
- Действующие игровые доказательства и автономные проверки разделены. Основная установка, стабильная ветка и пользовательские данные не затронуты этим изменением.

## Meitou Bridge 0.1.3-alpha.29: открывается окно заказа

- Панель заказа регистрируется под тем же именем, которое Meitou 0.33.0 ищет при нажатии на кнопку.
- Кнопки и строки окна масштабируются вместе с панелью; оставлено место для статуса и выдачи из ящика.
- На карте The Hub в отдельном тестовом сохранении нажатия «Заказ у торговца», «Все» и «Подтвердить» провели заказ из 30 бинтов с прилавка и 20 со склада. Игрок заплатил 150 катов при первой выдаче и 100 при передаче груза, всего 250. Это тест отдельной панели Meitou, не стандартного окна торговли. Скриптовые проверки сборки, магазина и закупки прошли с итоговым размером панели.

## Meitou Bridge 0.1.3-alpha.28: доставка не сбрасывается обычным ИИ

- Выделенный NPC оформляет движение через очередь Meitou, а не через одиночный низкоуровневый старт ходьбы, который перебивался его обычной программой.
- Грузчик может прервать обычный отдых на стуле, но не сон в кровати, бой, бегство или уже выданный приказ.
- Подход к складу проверяется каждые 15 тиков, пока есть груз в пути. Выбор поставщика и новые маршруты по-прежнему проверяются каждые 300 тиков. Груз учитывается только после его переноса из инвентаря.

## Meitou Bridge 0.1.3-alpha.27: общий склад нескольких магазинов

- До 16 тестовых прилавков могут использовать один склад без копий запасов и двойной брони.
- Покупка привязана к выбранному прилавку; устаревшие котировки отклоняются.
- Неприкосновенный запас и брони соседних точек сохраняются при потере товара, перезагрузке и ошибке чтения.


## Meitou Bridge 0.1.3-alpha.26: караван вне зоны

- Тестовый маршрут использует штатный странствующий отряд для перевозки уже существующего груза.
- Прибытие вне зоны не пополняет склад; доставка происходит один раз после загрузки и фактической выгрузки.
- Подтверждённая потеря грузчика или груза останавливает маршрут без повторной покупки.
- Настраиваемый поиск в загруженном радиусе выбирает доступного поставщика по цене и расстоянию.


## Meitou Bridge 0.1.3-alpha.25: выдача заказа и городской резерв

- Не выданный лично товар физически ждёт покупателя в отдельном ящике; оплату получает продавец только при выдаче.
- Через игровой день грузчик возвращает невостребованный товар на склад, без двойного движения после загрузки.
- Настраиваемый минимум сохраняет городской запас при продажах и пополнении прилавка.
- В одиночном тестовом сейве можно отключить первую и повторную штатную заливку для одного точно настроенного магазина.
- Один тестовый маршрут может пополнять склад партиями при падении до нижнего порога, не повторяя закупку, пока груз в пути.


## Meitou: опытный заказ со склада

- Для отдельного QA-магазина добавлено окно заказа: выдача с полки и доставка грузчиком.
- Подтверждение сверяет наличие и доступ к торговцу; оплата только за выданные единицы.
- Обычное торговое окно и правила его пополнения пока без изменений.

## Meitou Bridge 0.1.3-alpha.24

- Восстановлена команда снабжения для достроенных ферм; недостроенные объекты по-прежнему отклоняются.
- Носильщик доставляет уже имеющийся у него груз вместо повторной покупки. Если нужно докупить часть партии, заказ учитывает и старый, и новый груз.
- Склад принимает столько единиц, сколько вмещает; остаток остаётся у носильщика и в заказе.
- Заказ с доставкой требует указать склад и радиус разгрузки. Сейв с грузом, но без надёжного ID носильщика больше не зависает молча и не повторяет списание.


## Подготовка Git

- Добавлены скрипты обновления, установки, резервного копирования и запуска тестовой игры.
- Добавлены инструкции для разработки и правила исключения игровых файлов из Git.

## Исходники 0.7.1-dev и подготовка Meitou

- В историю Git добавлены ноябрьские исходники Bridge, Priority и списки загрузки тестовых профилей.
- Добавлен отдельный сценарий базового замера Meitou с сохранением времени кадров и сводки.
- Подготовлен первый автономный пакет Bridge для Meitou 0.33.0 с записью о загрузке в журнал.
- Подготовлено подключение первой порции через отдельный список загрузки с защитой существующей установки.
- В ветке предпросмотра перенесена формула цены от запасов с командой leb-preview.
- В отдельной ветке добавлено применение формулы к одной явно выбранной покупке, по умолчанию выключено.
- В отдельной ветке добавлено запоминание исходного остатка после первой сделки и хранение в блоке сохранения Meitou.
- В отдельной ветке добавлены несколько независимых правил магазинов с устойчивыми ключами сохранения.
- В отдельной ветке добавлено наблюдение за выполненными штатными пополнениями и временем до пополнения.
- В отдельной ветке добавлено чтение производственного станка и журнал выпуска выбранных изделий.
- В отдельной ветке добавлен предпросмотр небольшой поставки по снимку двух станков.
- В отдельной ветке добавлен подбор ближайшего поставщика по доступным остаткам и владельцу зданий.
- В отдельной ветке добавлены ограничения штатной переноски в подборе поставщика.
- В отдельной ветке добавлен явный вызов штатной переноски для одного выбранного персонажа.
- В отдельной ветке добавлено наблюдение за одним товаром у источника, работника и получателя.
- В отдельной ветке добавлено автоматическое назначение штатной переноски одному свободному персонажу на отдельном тестовом слоте.
- В отдельной ветке добавлено поочерёдное назначение нескольких работников в одном тестовом сохранении.
- В отдельной ветке добавлено наблюдение за фактическими целями штатной переноски.
- В отдельной ветке добавлено планирование нескольких поставок без повторного распределения одного запаса.
- В отдельной ветке добавлена проверка фактического запаса перед автоматическим назначением переноски.
- В отдельной ветке добавлена выключенная по умолчанию поправка магазина от дефицита одного ресурса у связанного производителя.
- В отдельной ветке добавлено взвешивание дефицита всех компонентов штатного рецепта.
- В отдельной ветке добавлено чтение базовых цен сырья из объединённых данных игры.
- В отдельной ветке добавлен опциональный учёт штатных городских коэффициентов стоимости сырья.
- В отдельной ветке добавлено сравнение поправок нескольких подтверждённых производителей.

### ConnectedOrder036: время квитанции
- Структурный журнал больше не принимает платёжную квитанцию старше физического забора; при загрузке также отклоняет записи оплаты до даты подтверждения.

- Отдельные QA: ограниченное ожидание заполненного склада, протокол сохранения посреди выгрузки и готовый к отдельной проверке перенос выхода Workshop. Не включены в обычную сборку.

## 2026-12-31 / NY QA 1.1
- Recovered source checkpoint; rebuilt and ran 16 role admission checks and five chooser lifecycle arms on Windows Meitou 0.52. Last real two-lot run remains blocked on native marker approach; no release claim.

## 2026-12-31 / NY QA 1.2
- Integrated opt-in voluntary native porter role claim and canonical exact role gate. Windows: 49 catalogue/identity/chooser checks, 16 guard checks and 5 chooser arms; 3 PE compile gates. No live release.

## 2026-12-31 / NY QA 1.3
- Bounded discovery identity census and indexed conflicts; 52 Windows tests (1000 seeded equivalence batches) and three clean builds. Strict second-lot marker diagnostic changed no guard; 121 engine canary checks. Live diagnostic in progress.

## 2026-12-31 / NY QA 1.4
- Ported detached native M01/M28 durable authority to stock Windows 0.52 SDK, including real concurrent OS claimants, cold continuation with seven actors and 120 cats over two genuine sales, crash/no-replay negatives. Two independent runs passed. Source and reproducible runner only; not mounted in original game or a complete release.

## 2026-12-31 / NY QA 1.5
- Ported M19 native city construction, repair, and cold continuation to stock Windows SDK. Two independent 42 warm + 7 cold assertions passed: actual miner, pickup, 330 frames of builder movement, exact one material; repair and cold continuation no duplicate material. Detached test only; no automatic finished-building producer yet.

## 2026-12-31 / NY QA 1.6
- Reproducible, pinned cumulative detached Windows runner: 10 existing suites, 226 checks, two independent runs exit0. Covers freight, civic inputs, prices, contact, order modal, settlement, v2 journal, custody, caravan route, porter ledger. No live release claim.

## 2026-12-31 / NY QA 1.7
- Fixed exact physical NPC shopping receipt: rejects cloned/replaced shelf rows, cell drift, object alias and reused source object. Windows regression 72 paid-flow, 52 v2 serialization, 14 collector checks all passed; four real stock direct sales plus three real negatives in detached synthetic worlds. No live market intake.

## 2026-12-31 / NY QA 1.8
- V2 per-predecessor durable authority now permits new valid successors without releasing unresolved current holds; two actual native sale/cold cases preserved and three separate administrative signed successor CAS transitions (6 real OS contenders). Pointer rollback, old token, wrong signer, crash and corruption refused. Source QA only, no third native sale or live release claimed.

## 2026-12-31 / NY QA 1.9
- Ported M21 narrow opt-in city budget priority canary to Windows. 98 exact enabled and 11 default-excluded native assertions, four clean builds. Hungry limited NPC paid real food rather than material, injured NPC retained medkit, no food/no purse preserved stock; rich resident actual Fed=0.5. Not general treasury or live release.

## 2026-12-31 / NY QA 1.10
- Ported two managed native shop no-magic-restock warm canary to Windows. 41 actual native checks plus 2 independent compile metadata checks: two distinct paid/source-bound stores preserve physical stock and cash across original due ticks; unmanaged controls/native genesis unchanged, foreign stale owner and cap controls. Detached singleton catalogue QA only, no live/cold multi-shop rollout.

## 2026-12-31 / NY QA 1.11
- Ported M19 exact runtime workplace seam to Windows stock SDK source. 61 enabled plus 49 disabled assertions with same FCS, four clean builds. Native NPC chooses and walks to completed/repaired runtime factory and produces first real physical output only with exact opt-in owner/site authority. Foreign and wrong-town denied. No live release or cold workplace acceptance.

## 2026-12-31 / NY QA 1.12
- Static common source preflight: runtime factory, managed restock and city budget three distinct flags, 9 exact disjoint native source files, 18 single-match anchors under the same isolated source corpus. Combined compilation/live chain remains next, not acceptance.

## 2026-12-31 / NY QA 1.13
- Updated all 30 acceptance rows with verified Windows evidence and explicit remaining gaps; preserved separate detached/native scope. Loaded-map second raw lot pending, no claim of complete working assembly.

## 2026-12-31 / NY QA 1.14
- Real Windows D-only diagnosis: control passed, active first raw delivery succeeded; second exact noncenter native marker/floor/surface/contact all passed but 98.55783 distance failed artificial minimum100. Candidate 124 structural checks saved as unapplied source patch, full native rerun remains next. Clean quit, no released assembly.
