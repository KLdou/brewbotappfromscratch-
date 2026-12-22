# APP-MES-08C-PREVIEW-CONSISTENCY-C1 · контроль сценариев и карточки

Codex, 2026-12-22. Коррекция 1 к [заданию №392](2026-12-22-brew-measurement-preview-consistency.md).
База feat/application 88c44e1ecabd0f9d7bcfc2e297202d0ad0ce89ba + весь WIP передачи №394.
Сохранить исходный отчёт и результаты, код продукта прошёл отдельное чтение. Основания,
контракт и все ограничения исходного плана продолжают действовать. Не менять production.
Codex проверил исходный RED в TRX. Ниже — недостающие доказательства и документация.

## Что исправить

1. В BrewMeasurementWritePreviewConsequencesTests:81–117 вторая пара OG/PreBoilGravity
   повторяет первый сценарий: сортировка по Role (Projections.cs:112) ставит совместимую
   OG первой. Нужен подлинно зеркальный случай: сохранённый PostBoil/BeforeAlcohol,
   роли FG (уже несовместима) и OG (совместима), новая Fermentation/AlcoholPresent.
   Для всех трёх отказов проверить отсутствие изменений версий замера и сессии, ссылки
   на ревизию, новых строк, операции, аудита, события, поправок, расчёта, flush и commit.
   Не подменять это одним RolledBackCleanly: в захватывающем UoW он лишь флаг.
2. В том же файле (и при необходимости Application-тесте) закрыть реальную дыру:
   прежние сообщения тоже содержали "using the selected OG" и "Unavailable", поэтому
   нынешняя проверка текста пропускает исходный дефект. В дополнение к существующим
   проверкам требовать именно условность (попытка и возможность отказа **из-за FG**).
   Проверить обе ветки Revise/ChangeSelection при изменении как FG, так и OG.
   - Добавить настоящую Revise выбранной FG в 1.012 SG (Refractometer, AlcoholPresent)
     с пригодной выбранной OG, получить preview и подтвердить: как и для Set FG,
     именно новая ревизия FG, Unavailable/RefractometerRequiresRawBrix, без ссылки и
     значения экстракта OG. Проверить строку нового ActualResult и указатель.
   - Для Revise OG с зависимой FG (существующий случай null/SG offset) проверить
     соответствующий текст, факт непригодности самой OG и отсутствие извлечённого OG у FG.
     Проверить смену выбранной OG через ChangeSelection с зависимой FG: условность
     текста и точный результат поправки после подтверждения. Без привязки к порядку строк.
   - Существующие положительные контроли не ослаблять. Не переписывать калькулятор.
3. В BrewMeasurementWritePreBoilGravityTests:772–890 проверка сохранности есть только
   сразу после Revise. Сразу после Clear проверить **новый** ActualResult по указателю,
   без PreBoilGravity во входах, и сохранность обоих предыдущих результатов (Replace
   и Revise), их реальных входов и поправок. Сравнить по копиям значимых значений до
   операции (не ссылкам на те же объекты), в т.ч. наличие и соответствие CorrectionId
   нужной ревизии. Допустим локальный helper для повторяющихся проверок.
4. В BrewMeasurementWriteHistoricalPreviewTests исправить названия обоих тестов и
   комментарии :250 и :630: 50fb8b2 больше не принимается как новый preview.
   Проверки legacy 4eacf44 и 50fb8b2, независимые списки, новый preview и replay сохранить.
5. Исправить карточки именно в местах противоречий, а не только раздел preview:
   - record-and-revise.md:61–63 и selection-and-corrections.md:77 обещают
     UnavailableOriginalGravity независимо от входов FG. Сверить с
     BrewMeasurementCorrectionService.cs:216–298. Сначала raw SG и неподходящее смещение
     FG дают собственные причины без ссылки на OG. Только после этих ранних проверок
     для AlcoholPresent различаем отсутствие и непригодность OG. Не утверждать, что
     все проверки (например WCF самой FG) предшествуют OG.
   - selection-and-corrections.md:111 и record-and-revise.md:84 различить коды по роли:
     FgCorrectionAttemptsSelectedOg для самой зависимой FG при выбранной OG,
     DependentFgCorrectionRecalculated для замены/правки OG при зависимой FG. Clear OG
     отдельно. Не обещать выдачу кодов строковым полем DTO вместо их участия в хеше.
   - Во всех трёх карточках удалить устаревшие фразы о нереализованных автотриггерах
     Steps/PostBrew/Usage (уже 9b865c6). Не заявлять готовность MES-09, HTTP или AI.
     Для boil-step различить исторический набор с CurrentCalculationCleared при non-null
     и без кода расчёта при null. Это предыдущий формат последствий, в том числе у
     операций после появления автопересчёта, а не только до него.

## Только следующие файлы

- server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite{PreviewConsequences,PreBoilGravity,HistoricalPreview}Tests.cs
- docs/agent-tools/measurements/{record-and-revise,selection-and-corrections}.md
- docs/agent-tools/sessions/boil-step.md
- docs/superpowers/reports/2026-12-22-brew-measurement-preview-consistency-c1-antigravity.md

## Проверки

Регрессии исправной реализации — GREEN. Не выдумывать RED; для п.2 отрицательный
контроль: тем же предикатом теста отвергнуть точную прежнюю безусловную фразу из
git show 88c44e1:server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs.
Без замены production. Выполнить все команды исходного плана: целевой фильтр обоих
проектов, style, diff --check, один финальный build Release -m, параллельные полные unit
Release --no-build. Указать точные команды, CPU, exit, счётчики, длительности, ограничения,
очистку и остановку в отчёте. Никаких интеграций, схемы, git index, commit и чужих правок.
Новые логи и TRX только .artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/. Соблюдать STOP.
В RESULT использовать ровно result.outcome, result.message, result.commands_stopped=true,
result.report_path (абсолютный), не status/summary. Продолжать scripted wait.
