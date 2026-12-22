# APP-MES-08C-HISTORY-GUARDS-C1 · устранение ложноположительных проверок

Первая коррекция на 9b865c6 + остановленном результате #386, без сброса изменений.
Действуют [исходный план и команды](2026-12-22-brew-actual-results-history-guards.md).
Первый отчёт сохранить, уточнения и исправление неточностей поместить в новый отчёт.

## Проверка Codex и требования

1. HistoricalPreviewTests:118–119,389–390 не воспроизводят ни одну из двух версий.
   В 4eacf44:server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs
   (164–241,329–397) для данных этих тестов **по порядку**:
   - Revise: PreviousCorrectionsStayOnPreviousRevision, SelectedRolesRetained,
     CurrentCalculationCleared, RoleVolumeCheckpointAffected:PostBoilVolume.
   - Set: SelectionReplaced:PostBoilVolume, HistoricalCorrectionsPreserved,
     CurrentCalculationCleared, RoleVolumeCheckpointAffected:PostBoilVolume.
   - В 50fb8b2 и HEAD добавлен только RolePostBoilVolumeAffectsIbu в конце.
     CurrentCalculationAffected не существовал. Классы хеширования здесь не менялись.
   Зафиксировать одинаковые факты, ключ, issued/expires и версии для нового и старого
   preview. Независимо собрать старые коды и новый ожидаемый набор как старый плюс
   **один** код. Доказать равенство ожидаемого нового хеша реальному preview, а не только
   неравенство старому при разных часах. Старое неистёкшее подтверждение отклоняется;
   новое принимается. Сохранить остальные проверки. Для исторического Set не переносить
   хеш с hist-sel-pbv на hist-sel-pbv-committed: ключ входит в ComputeSelectionPreviewHash
   (строка 72). Воспроизвести отдельную ранее записанную операцию с её собственным ключом,
   согласованными фактами до замены и ссылками, исключить подмену вторым коммитом в той же
   фикстуре. Проверить исходные ID, WasReplayed, версию и отсутствие побочных эффектов.
   Закрывать созданные тестовые контексты. Не менять production hash или расчёт последствий.

2. SelectionHistoryTests:1634–1656 удаляет обязательный schemaVersion; отказ не доказывает
   проверку Brix. В v1 нужен schemaVersion=1, нет createdCorrectionCount и связей
   (BrewMeasurementSelectionAuditSnapshots.TryReadVersionAndCorrectionCount:223–230).
   Для каждой v1/v2 начинать с валидного replay тех же **двух** поправок и сверки их ID.
   Затем отдельно согласованно исказить JSON + строки: FG 13.5 вместо 12.5 и Unavailable
   OG при Calculated FG. Для обеих версий проверять причину и отсутствие записи.
   Разделить большой Fact :1429–1764 по независимым инвариантам, с общим seed при
   необходимости. На первом RED он дошёл только до границы 30 минут (TRX:1561);
   не приписывать этому падению проверку следующих условий. Подтвердить независимость
   тестов зависимых поправок и единиц, не откатывать уже работающий код ради RED.

3. Сейчас проверка Brix внутри ветви Refractometer после раннего возврата для Volume
   и Hydrometer (SelectionHistory.cs:650–690). Согласно исходному п.3 для Calculated с
   конкретными ключами и 1.0.0 нужна исходная Brix. Пример обхода: валидный Correct
   ареометра SG без зависимости, заменить в JSON и строке ключ и версию на
   refractometer_wcf 1.0.0, не трогая исходную SG и результат SG. Проверить исходный успех,
   затем требовать InvalidData(IdempotencyKey) без записи. Защиту известных версий
   проверять до ранних возвратов по виду/методу. Не вводить допущений для других
   формул, неизвестных версий или Unavailable; не выполнять пересчёт. Сохранить явные
   Correct для обеих известных формул с Refractometer и подменённой сырой SG.

4. HistoryTests:402–420 четыре старых unconfMutations до сих пор не проверяют отсутствие
   записи, :1348 AssertInvalidDataNoWrites не использует новые счётчики. Отдельный тест с
   schemaVersion=999 не закрывает их. Проверять для каждого отказа после seed/reset отсутствие
   Add/Remove/Save/Commit и один чистый rollback; покрыть аналогично старые негативные случаи
   в SelectionHistoryTests с локальным тестовым UoW. Предпочесть общую проверку в этих
   двух файлах, не копировать десятки одинаковых assert. Не ослаблять другие проверки.

## Рамки и проверка

- Только server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionHistory.cs,
  server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite{HistoricalPreview,History,SelectionHistory}Tests.cs,
  docs/superpowers/reports/2026-12-22-brew-actual-results-history-guards-c1-antigravity.md.
  Без других правок, git index, commit, reset, checkout, интеграций или live DB.
- Сначала усилить тесты. Для п.1 и п.2 показать, что новые положительные контроли
  ловят старые неверные фикстуры, затем поправить фикстуры. Для п.3 реальный поведенческий
  RED до правки production. Затем GREEN, style, build -m и параллельные unit по исходному
  плану. Временные результаты в .artifacts/APP-MES-08C-HISTORY-GUARDS-C1/; не трогать
  исходные свидетельства. Отчёт, полная остановка, RESULT и scripted wait.
