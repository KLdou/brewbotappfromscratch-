# APP-MES-08C-CONFIRM-C1 · Полный снимок согласия и недостающие проверки

Codex, 21 декабря. Коррекция 1 к [основному плану](2026-12-21-brew-measurement-confirmation.md),
[первая передача](../reports/2026-12-21-brew-measurement-confirmation-antigravity.md),
RESULT 350 → REVIEWING 351. Ветка feat/application, HEAD 2ea129b, без промежуточного
коммита. Продолжай с текущего diff CONFIRM. Не сбрасывать его. Не менять HEAD,
индекс, не коммитить, без merge, push, worktrees и CLI агентов. AGENTS.md и все
контракты основного плана сохраняются. Предыдущие отчёт и evidence не трогать.

## Наблюдения и обязательные исправления

1. В текущем ComputeRevisePreviewHash после currentRevisionId пишется снимок без
   RevisionNumber; номер связан только у зависимости. Между тем Revise назначает следующий
   номер по currentRevision.RevisionNumber. По §1 исходного плана нужны ID и номер
   у обеих сторон. Сначала поведенческий RED: получить preview, менять только
   положительный номер ревизии цели без смены ID, содержимого и версий, предъявить
   точное доверенное свидетельство старого preview. Ожидаем Conflict(ConfirmedPreviewHash)
   и отсутствие записей/сброса указателя, а сейчас возможно сохранение под иным номером.
   Включить номер цели в ещё не опубликованный v3 и провести его в обе ветки вычисления.
   Не менять v1 request, v2 ChangeSelection, replay, DTO и аудит. Дополнить карточку.
2. Новый тест ReviseAsync_OG_preview_hash_invalidates_when_dependent_FG_revision_or_selection_changes...
   реально меняет только версии назначений. Через репозиторий, не только чистый хеш,
   доказать зеркальную смену ревизии FG (тот же метод и значение, другой ID), появление,
   снятие и замену зависимости при неизменной версии сессии. Для каждой устаревшей
   попытки проверить точную ошибку и отсутствие записей. Для Revise проверить void
   и несовместимую зависимость уже на preview. Проверить, что смена зависимости
   на независимую FG отражается в последствиях, поправка новой FG без ссылки на OG;
   обратный переход без выбранной OG даёт Unavailable, без ложного обещания результата.
   Для независимой FG не запрашивать лишнюю OG. Проверить последствия ChangeSelection
   при снятии OG с зависимой FG и при независимом методе.
3. В Clock_advancing... второй положительный случай после чтения есть лишь у ChangeSelection,
   ConfirmedAt == now не ловит подмену подтверждения серверной отметкой. Для обеих команд
   доказать успешное чтение за 1 мкс до дедлайна с ConfirmedAt раньше now, сверить
   времена операции, аудита, ответа и создаваемых поправок/ревизии; отклонить уже
   переданный ConfirmedAt с остатком 100 нс (не путать его с часами сервера).
   Оставить обе отрицательные границы 30:00. Дополнительные сценарии могут быть
   зелёными до исправления; не изображать их как RED.
4. Удалить больше не вызываемый BuildSelectedRolesQueryable, перенести проверки
   его SQL на заменившую его реальную проекцию без потери покрытия. Исключить
   зеркальное дублирование загрузки и сборки OG/FG binding в Revise одним общим
   путём для выбранной связанной роли. Не расширять рефакторинг на другие команды.

## Границы

Только файлы исходного allowlist, нужные для этих исправлений:
- server/src/BrewBotApp.Application/BrewMeasurements/Commands/BrewMeasurementRequestHash.cs;
- server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository
  с суффиксами .Revisions.cs, .Projections.cs, .Confirmation.cs и при необходимости
  .Dependencies.cs;
- server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs;
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteDependencyTests.cs,
  BrewMeasurementWriteSqlTranslationTests.cs, при необходимости BrewMeasurementWriteConfirmationTests.cs;
- docs/agent-tools/measurements/record-and-revise.md;
- docs/superpowers/reports/2026-12-21-brew-measurement-confirmation-c1-antigravity.md;
  только .artifacts/APP-MES-08C-CONFIRM-C1/ для нового evidence.

## Проверки

Выполнить §3 основного плана целиком с заменой каталога на APP-MES-08C-CONFIRM-C1.
RED по п.1 в Infrastructure на первой передаче, затем GREEN, две полные параллельные
unit-проверки после style и Release build. Без живой БД или интеграционных запусков.
Отчёт с точными результатами, ограничениями, очисткой и остановкой. STOP и файловый
протокол обязательны. После RESULT продолжать scripted wait. Codex владеет планами
и только черновиком под .artifacts/codex-8c-replay/ во время выполнения.
