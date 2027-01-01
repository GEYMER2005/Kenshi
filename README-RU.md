# LivingEconomyBridge

> **Внимание:** этот раздел описывает историческую Lua-ветку. Для Meitou 0.52 используйте [актуальную инструкцию установки](https://github.com/GEYMER2005/Kenshi/blob/main/README-RU.md). Старые сценарии перенесены в [development/legacy-tools](development/legacy-tools/README.md) и не являются установщиком 0.52.

Мод для Kenshi. Репозиторий GEYMER2005/Kenshi закрытый. Для первой установки нужна тестовая копия из закрытого Release backup-2026-12-16. Все семь томов и SHA256SUMS.txt должны лежать рядом. Сверьте SHA-256 каждого тома и откройте Kenshi.7z.001 в 7-Zip. Папку test-game держите рядом со скриптами проекта.

| Действие | Способ |
|---|---|
| Получить коммиты с GitHub | development/legacy-tools/UPDATE.bat |
| Скопировать актуальные файлы модов в test-game | development/legacy-tools/INSTALL.bat |
| Сохранить моды и списки загрузки | development/legacy-tools/BACKUP.bat |
| Запустить тестовую игру | development/legacy-tools/START.bat |
| Отменить опубликованный коммит | git revert с последующим git push |

Перед обновлением закоммитьте или временно сохраните локальные правки через git stash. development/legacy-tools/UPDATE.bat принимает только fast-forward. development/legacy-tools/INSTALL.bat создаёт резервную копию и заменяет совпадающие файлы двух модов. Он сохраняет дополнительные локальные файлы и порядок загрузки. Если коммит удаляет игровой файл или меняет список модов, примените это отдельно после резервного копирования. Проверяйте оба списка загрузки в test-game/data. Перед тестом игрового мира подтвердите, что сохранения изолированы от основной игры.
