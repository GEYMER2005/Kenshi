# M03: платный текст, пассивная проверка камеры и пустого ввода (только QA)

**Архив только как данные.** Не подключать этот слой к продукту. Он не даёт разрешения на покупку и не создаёт BuyItem, Intent, резерв, запись, списание или складское действие.

## Воспроизведение
1. В чистый отдельный каталог извлечь Git 24dd0b097188c7d4d9c18fae35a158910fb5f2d2, только meitou/ConnectedOrder036.
2. Последовательно применить архивные QA-слои из meitou/BridgeMarket/QA/ConnectedOrder036/HeadlessExplicitIntent: m03-headless-idempotent-yes-intent.patch (SHA-256 98A2A27B24B1A62C5B49B9429B91C43B93F3F1C3B426A444E0EAEFE1B6CE1402), затем m03-paid-caption-preview-only.patch (SHA-256 196EFC1CE245208D23B5284710674A7D538FBEB66FF8F3E532E5A41104A7AF90).
3. Проверить и применить m03-paid-preview-camera-then-empty-only.patch через git apply --unidiff-zero --check, затем git apply --unidiff-zero. Слой LF без BOM. Он меняет ровно ExplicitPickerHeadlessDriverQa.cs, NativeMountedPrefixWitness.cs и NativeShelfPurchaseReceipt.cs; дополнительных TradeSystem hooks нет.
4. Собрать meitou/ConnectedOrder036/ConnectedOrder.csproj в Release, .NET SDK 11.0.101, указав MeitouClientDirectory на изолированный Meitou 0.36.0. Проверка на чистой копии пройдена: 0 предупреждений, 0 ошибок. После первых двух слоёв три файла совпали с нативно проверенным исходником 565E551156807CA49B71D2066DBBA94803CA6813AE70C66A68C93792B0001820 с точностью до переводов строк. Первые два архивных слоя проверены с имеющейся конфигурацией Git Windows. Не форсировать core.autocrlf=false для этих старых слоёв: на этой машине архивные контексты тогда не совпали. Третий слой сам хранится в LF. После применения трёх слоёв три результирующих файла приведены к LF и совпали побайтно с соответствующими нормализованными исходниками нативно проверенного scratch.

SHA-256 LF overlay: 752F1DB4CC999B60B3115BA6F142A1B54E8006C66F00C7BD4E10D9844E611A5A.
SHA-256 Release из чистого scratch: CF6666BBF6185AE62137A00BA9249CDDD84B73BBD147A54C7E5924B0A2D3938A.
Нативно прогнанный DLL из исходного scratch: A5BE75859C9EF4D4DF1C0CBAAB61DD3687088887AEAE73817AC7B98A5549406C. Чистая сборка проверяет применимость и совпадение нормализованного исходника, но не заявляет совпадение байтов DLL или собственный запуск.

## Нативное доказательство и граница
- Yes: штатный отдельный не-split диалог, точный владелец, callback один раз после снятия PendingConfirmation, original=true, accepted=true. Свидетельство сразу уничтожено.
- На t637 один полный точный CameraViewCommand seat 0, побитово совпавший с обоими видами. Штатный обработчик реально прошёл, ссылки и порядок исходного списка совпали, физика и кошельки не менялись.
- На первом штатном пустом t638 заново подтверждены физический источник и кошельки: sourceAndPursesUnchanged=True, originalBatchEmpty=True, cameraOriginalVerified=True; noCommand/noPayment/noIntent=True.
- Отдельный No: точный native ButtonB, exactNo=True, noFollowUp=True, noIntent/noCommand/noPayment=True. Это отдельная отмена, а не продолжение наблюдения после Yes.
- Смешанный/неизвестный/поменявшийся пакет, второй непустой ввод, пропуск, пустой ввод без подтверждённой камеры или изменившийся физический источник отклоняются. Доказательство относится к пассивному QA-предпросмотру, не к покупке 3 за 90, складской доставке, рабочему продукту либо любому другому desktop пути.
