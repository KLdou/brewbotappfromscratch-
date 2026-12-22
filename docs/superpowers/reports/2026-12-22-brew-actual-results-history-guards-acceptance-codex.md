# APP-MES-08C-HISTORY-GUARDS · приёмка Codex · 2026-12-22

База feat/application 9b865c6. Принято после [C1](../plans/2026-12-22-brew-actual-results-history-guards-c1.md).
[План](../plans/2026-12-22-brew-actual-results-history-guards.md),
[первая передача](2026-12-22-brew-actual-results-history-guards-antigravity.md),
[коррекция](2026-12-22-brew-actual-results-history-guards-c1-antigravity.md). Оба RESULT остановлены.

## Сверка с требованиями и реестром

- 50fb8b27a199 №1: при совпадающем ID несовместимая сохранённая роль — повреждение
  Selections, не ошибка пользователя. Дубликат валидного назначения и новая неподходящая
  цель по-прежнему различимы. Проверены PreBoilGravity и OG.
  №2: по 4eacf44 и 50fb8b2 независимо сверены два упорядоченных набора кодов
  PostBoilVolume. Для Revise и Set изменялся только RolePostBoilVolumeAffectsIbu.
  Незавершённое подтверждение не проходит, записанная операция с собственным ключом
  воспроизводит прежние ID и версию. Пункты 3–4 не закрыты этим шагом.
- a8c535b52942 №1: возраст свидетельства определяется на момент записи, не повтора;
  допустимы 0 и 29:59.999999, недопустимы будущее и возраст от 30 минут. Проверены
  оба источника в Revise и ChangeSelection, сохранено исключение старой Revise.
  №2: отказ без Add/Remove/Save/Commit и ровно один чистый откат, включая четыре
  повреждения неподтверждённого Record. Пункты 3–4 открыты.
- 4eacf447e5db №1: для обеих версий аудита сначала успешный повтор двух поправок по ID,
  затем согласованные искажения JSON и строки. Отклоняются зависимая Calculated FG
  при Unavailable OG и 13.5 вместо 12.5 Brix. SG не инвертируется.
  №2: проверка сырой Brix для двух известных формул версии 1.0.0 до ранних возвратов
  по методу и виду. Отдельно подтверждён прежний пропуск при подмене ключа у ареометра.
  Не вводились ограничения на неизвестные версии и Unavailable.
  №3: для v1 и v2 подтверждается существование прежней ревизии и принадлежность её
  фактов. Независимого идентификатора вытесненной ревизии в этих форматах нет.
  Граница явно указана в [карточке](../../agent-tools/measurements/selection-and-corrections.md);
  нельзя достраивать факт выбора по живому состоянию. Формат аудита не изменён.
  №4: в тестах nullable Brix проверена предпосылка об округлении к тому же десятичному
  значению и о разделителе групп. №5: проверены перечисления обеих пакетных выборок,
  а не только обращения к GetTable. Это проверка тестовой модели, не счётчик SQL на БД.

## Независимые проверки

Первоначальная передача не принята: неверные старые коды и ключ, отсутствующая версия
в примере v1, неполные проверки отсутствия записи. В первом общем тесте отказ на
границе срока не доказывал прохождение до последующих условий. См. исправления в C1.

Контроль чувствительности: временно вернул только ошибочные списки кодов из первой
передачи и удаление schemaVersion в тестовых примерах. Команда:
`dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewMeasurementWriteHistoricalPreviewTests|FullyQualifiedName~ChangeSelectionAsync_Set_OG_replay_enforces_dependent_FG_consistency_for_v2_and_v1_audits" --results-directory .artifacts/APP-MES-08C-HISTORY-GUARDS-C1-codex-controls --logger "trx;LogFileName=controls.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

    Negative controls FAIL (ожидаемо) passed=0 failed=3 skipped=0 elapsed=24.13s exit=1
    PostBoilVolume_ReviseAsync: Assert.Equal, ожидаемый и фактический хеши не совпадают.
    .artifacts/APP-MES-08C-HISTORY-GUARDS-C1-codex-controls/controls.log

У Set тоже различались хеши, у v1 отклонён исходный контроль до подмены Brix.
Обе фикстуры восстановлены с проверкой текста, окончания строк LF. В финальном TRX
подтверждено прохождение трёх сценариев и отдельной проверки необработанной SG.

16 логических процессоров, exit 0: `dotnet tool restore` (0,36 с),
`dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` (31 с),
`dotnet csharpier format .` (1,73 с),
`powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` (40,11 с),
`git diff --check -- <файлы этапа>` (0,06 с),
`dotnet build server/BrewBotApp.slnx -c Release -m` (14,29 с, 0 ошибок и предупреждений).
Параллельно для Application/app и Infrastructure/infra:
`dotnet test server/tests/BrewBotApp.<Layer>.Tests/BrewBotApp.<Layer>.Tests.csproj -c Release --no-build --results-directory .artifacts/APP-MES-08C-HISTORY-GUARDS-C1-codex-final --logger "trx;LogFileName=<tag>.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

    Application PASS passed=1149 failed=0 skipped=0 elapsed=4.32s exit=0
    Infrastructure PASS passed=2887 failed=0 skipped=0 elapsed=165.37s exit=0

Схема и GET не менялись. Интеграции по целевой политике не запускались.
Удалены четыре проверенных каталога доказательств (обе передачи, контроль и финальная
проверка); ошибок очистки нет. Сохранены планы, отчёты и отдельный черновик MES-09.
Согласование текста и кодов предпросмотра с автопересчётом — следующий шаг §3.
