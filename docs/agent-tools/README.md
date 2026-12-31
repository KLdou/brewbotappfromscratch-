# Каталог tools для агентов

Назначение: описывать будущий инструмент одновременно с клиентским сценарием Application,
пока известны его смысл и ограничения. Application остаётся переиспользуемым обычным API;
карточка tool описывает адаптацию сценария для агента, а не переносит правила в prompt.

Пользователь поручил вести каталог и синхронизировать его с Application 2026-10-11.
В четырёх строках отмечен офлайн-пилот: [проверка аргументов](../../server/src/BrewBotApp.Application/Communication/Tools/Binding/)
и [обработка диалога](../../server/src/BrewBotApp.Application/Communication/Turns/) проверены
на сценарной модели без Telegram и внешнего провайдера. Проектные имена и camelCase-аргументы ниже не являются опубликованным API.
Общий формат сериализованного ответа будет закреплён при проектировании адаптера; смысл
полей и ошибок уже определяется существующими typed Application-контрактами.

В динамическом режиме пилота модель сначала видит только доступные разделы и выбирает
один из них либо отвечает без инструментов. Выбор `canonical` открывает только поиск
по справочнику. В разделе `inventory` этот поиск может помочь уточнить ингредиент,
после чего остаётся только ранее разрешённое чтение остатков. Сервер проверяет каждый
вызов по текущему списку. Выбор раздела расходует общий бюджет шагов и токенов на один ход.

## Сценарии

| Область | Проектный tool | Application | Состояние |
| --- | --- | --- | --- |
| Профиль | [account_get_profile](account/profile-settings.md#account_get_profile) | IAccountQueries.GetProfileAsync | Application и Infrastructure реализованы, модульные тесты пройдены, целевая PostgreSQL GET-проверка отложена; tool описан, адаптер отложен |
| Профиль | [account_update_profile](account/profile-settings.md#account_update_profile) | IAccountCommands.UpdateProfileAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Профиль | [account_update_settings](account/profile-settings.md#account_update_settings) | IAccountCommands.UpdateSettingsAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Склад | [inventory_get_common](inventory/stock-summaries.md#inventory_get_common) | IInventoryQueries.GetCommonAsync | Application реализован и проверен Codex; tool описан, адаптер отложен |
| Склад | [inventory_get_detailed](inventory/stock-summaries.md#inventory_get_detailed) | IInventoryQueries.GetDetailedAsync | Application реализован и проверен Codex; офлайн-пилот проверен |
| Склад | [inventory_list_packages](inventory/packages-reservations.md#inventory_list_packages) | IInventoryPackageQueries.ListPackagesAsync | Application реализован и проверен Codex; tool описан, адаптер отложен |
| Склад | [inventory_get_package](inventory/packages-reservations.md#inventory_get_package) | IInventoryPackageQueries.GetPackageAsync | Application реализован и проверен Codex; tool описан, адаптер отложен |
| Склад | [inventory_list_package_history](inventory/package-history.md#inventory_list_package_history) | IInventoryPackageQueries.ListPackageHistoryAsync | Application и Infrastructure реализованы; офлайн-пилот проверен |
| Склад | [inventory_list_active_reservations](inventory/packages-reservations.md#inventory_list_active_reservations) | IInventoryReservationQueries.ListActiveReservationsAsync | Application реализован и проверен Codex; tool описан, адаптер отложен |
| Склад | [inventory_record_receipt](inventory/receipt.md#inventory_record_receipt) | IInventoryReceiptCommands.RecordReceiptAsync | Application реализован и проверен Codex на PostgreSQL; офлайн-пилот проверен |
| Склад | [inventory_correct_package_balance](inventory/balance-correction.md#inventory_correct_package_balance) | IInventoryBalanceCommands.CorrectPackageBalanceAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Склад | [inventory_record_waste](inventory/waste.md#inventory_record_waste) | IInventoryWasteCommands.RecordWasteAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Склад | [inventory_update_package](inventory/package-updates.md#inventory_update_package) | IInventoryPackageCommands.UpdatePackageAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Склад | [inventory_archive_package](inventory/package-updates.md#inventory_archive_package) | IInventoryPackageCommands.ArchivePackageAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Склад | [inventory_map_package_canonical](inventory/package-mapping.md#inventory_map_package_canonical) | IInventoryMappingCommands.MapPackageToCanonicalAsync | Application и Infrastructure реализованы, модульные тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Склад | [inventory_list_freshness_alerts](inventory/freshness-alerts.md#inventory_list_freshness_alerts) | IInventoryFreshnessQueries.ListFreshnessAlertsAsync | Application и Infrastructure реализованы, модульные тесты и целевые PostgreSQL GET-проверки пройдены; tool описан, адаптер отложен |
| Склад | [inventory_match_packages](inventory/package-matching.md#inventory_match_packages) | IInventoryMatchingQueries.MatchPackagesAsync | Application и Infrastructure реализованы, модульные тесты и целевые PostgreSQL GET-проверки пройдены; tool описан, адаптер отложен |
| Справочник | [canonical_search_ingredients](canonical/ingredient-search.md#canonical_search_ingredients) | ICanonicalIngredientQueries.SearchAsync | Application реализован и проверен; офлайн-пилот проверен |
| Справочник | [canonical_get_ingredient](canonical/catalog-and-styles.md#canonical_get_ingredient) | ICanonicalIngredientCatalogQueries.GetDetailsAsync | Application и Infrastructure реализованы, модульные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Справочник | [canonical_browse_ingredients](canonical/catalog-and-styles.md#canonical_browse_ingredients) | ICanonicalIngredientCatalogQueries.BrowseAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Справочник | [beer_style_search](canonical/catalog-and-styles.md#beer_style_search) | IBeerStyleQueries.SearchStylesAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Справочник | [beer_style_get](canonical/catalog-and-styles.md#beer_style_get) | IBeerStyleQueries.GetStyleDetailsAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Рецепты | [recipe_list](recipes/list-details.md#recipe_list) | IRecipeQueries.ListRecipesAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Рецепты | [recipe_get_version](recipes/list-details.md#recipe_get_version) | IRecipeQueries.GetVersionAsync | Application реализован и проверен Codex, включая PostgreSQL GET (добавлено `Recipe.ConcurrencyVersion`); tool описан, адаптер отложен |
| Рецепты | [recipe_preview_calculate](recipes/preview-and-commands.md#recipe_preview_calculate) | IRecipePreviewQueries.PreviewAndCalculateAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Рецепты | [recipe_create](recipes/preview-and-commands.md#recipe_create) | IRecipeCommands.CreateRecipeAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Рецепты | [recipe_create_revision](recipes/preview-and-commands.md#recipe_create_revision) | IRecipeCommands.CreateRecipeRevisionAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Рецепты | [recipe_update_metadata](recipes/preview-and-commands.md#recipe_update_metadata) | IRecipeCommands.UpdateRecipeMetadataAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Рецепты | [recipe_archive](recipes/preview-and-commands.md#recipe_archive) | IRecipeCommands.ArchiveRecipeAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Оборудование | [list_equipment](equipment-queries.md#list_equipment) | IEquipmentQueries.ListEquipmentAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Оборудование | [get_equipment](equipment-queries.md#get_equipment) | IEquipmentQueries.GetEquipmentAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Оборудование | [equipment_create](equipment/commands.md#equipment_create) | IEquipmentCommands.CreateEquipmentAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Оборудование | [equipment_update](equipment/commands.md#equipment_update) | IEquipmentCommands.UpdateEquipmentAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Оборудование | [equipment_set_powers](equipment/commands.md#equipment_set_powers) | IEquipmentCommands.SetEquipmentPowersAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Оборудование | [equipment_archive](equipment/commands.md#equipment_archive) | IEquipmentCommands.ArchiveEquipmentAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Оборудование | [equipment_list_occupancy](equipment/occupancy-matching.md#equipment_list_occupancy) | IEquipmentOccupancyQueries.ListOccupancyAsync | Application и Infrastructure реализованы, модульные и репозиторные тесты пройдены, целевая PostgreSQL GET-проверка отложена; tool описан, адаптер отложен |
| Оборудование | [equipment_match_for_plan](equipment/occupancy-matching.md#equipment_match_for_plan) | IEquipmentMatchingQueries.MatchEquipmentAsync | Application и Infrastructure реализованы, модульные и репозиторные тесты пройдены, целевая PostgreSQL GET-проверка отложена; tool описан, адаптер отложен |
| Оборудование | [measurement_device_list](equipment/measurement-devices.md#measurement_device_list) | IMeasurementDeviceQueries.ListDevicesAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Оборудование | [measurement_device_get](equipment/measurement-devices.md#measurement_device_get) | IMeasurementDeviceQueries.GetDeviceDetailsAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Оборудование | [measurement_device_create](equipment/measurement-devices.md#measurement_device_create) | IMeasurementDeviceCommands.CreateDeviceAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Оборудование | [measurement_device_update](equipment/measurement-devices.md#measurement_device_update) | IMeasurementDeviceCommands.UpdateDeviceAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_list](plans/list.md) | IBrewPlanQueries.ListPlansAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Планы варки | [brew_plan_get](plans/detail.md) | IBrewPlanQueries.GetPlanAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Планы варки | [brew_plan_get_resources](plans/resources.md) | IBrewPlanResourcesQueries.GetResourcesAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Планы варки | [brew_plan_preview_adaptation](plans/adaptation-and-draft.md#brew_plan_preview_adaptation) | IBrewPlanAdaptationQueries.PreviewAdaptationAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены (ветка `brew_equipment_use` отложена до `GRANT SELECT`); tool описан, адаптер отложен |
| Планы варки | [brew_plan_create_draft](plans/adaptation-and-draft.md#brew_plan_create_draft) | IBrewPlanDraftCommands.CreateDraftPlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_update_draft](plans/adaptation-and-draft.md#brew_plan_update_draft) | IBrewPlanDraftCommands.UpdateDraftPlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_set_equipment](plans/adaptation-and-draft.md#brew_plan_set_equipment) | IBrewPlanDraftCommands.SetDraftEquipmentAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_set_water](plans/adaptation-and-draft.md#brew_plan_set_water) | IBrewPlanDraftCommands.SetDraftWaterAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_calculate_substitution](plans/adaptation-and-draft.md#brew_plan_calculate_substitution) | IBrewPlanAdaptationQueries.CalculateIngredientSubstitutionAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены (ветка `ingredient_reference` отложена до `GRANT SELECT`); tool описан, адаптер отложен |
| Планы варки | [brew_plan_apply_substitution](plans/adaptation-and-draft.md#brew_plan_apply_substitution) | IBrewPlanDraftCommands.ApplyDraftSubstitutionAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_get_coverage](plans/lifecycle-and-reservations.md#brew_plan_get_coverage) | IBrewPlanReservationQueries.GetPlanCoverageAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Планы варки | [brew_plan_get_reservations](plans/lifecycle-and-reservations.md#brew_plan_get_reservations) | IBrewPlanReservationQueries.GetPlanReservationsAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты (`IncludeEvents = false`) пройдены (ветка `reservation_event` отложена до `GRANT SELECT`); tool описан, адаптер отложен |
| Планы варки | [brew_plan_schedule](plans/lifecycle-and-reservations.md#brew_plan_schedule) | IBrewPlanLifecycleCommands.SchedulePlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_confirm](plans/lifecycle-and-reservations.md#brew_plan_confirm) | IBrewPlanLifecycleCommands.ConfirmPlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_cancel](plans/lifecycle-and-reservations.md#brew_plan_cancel) | IBrewPlanLifecycleCommands.CancelPlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_retry](plans/lifecycle-and-reservations.md#brew_plan_retry) | IBrewPlanLifecycleCommands.RetryPlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Планы варки | [brew_plan_archive](plans/lifecycle-and-reservations.md#brew_plan_archive) | IBrewPlanLifecycleCommands.ArchivePlanAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_list](sessions/list.md) | IBrewSessionQueries.ListSessionsAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Варки | [brew_session_get](sessions/detail.md) | IBrewSessionQueries.GetSessionAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Варки | [brew_session_get_progress](sessions/lifecycle-and-steps.md#brew_session_get_progress) | IBrewSessionProgressQueries.GetSessionProgressAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Варки | [brew_session_start](sessions/lifecycle-and-steps.md#brew_session_start) | IBrewSessionLifecycleCommands.StartSessionAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_update_metadata](sessions/lifecycle-and-steps.md#brew_session_update_metadata) | IBrewSessionLifecycleCommands.UpdateSessionMetadataAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_start_step](sessions/lifecycle-and-steps.md#brew_session_start_step) | IBrewSessionStepCommands.StartStepAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` при затрагивании выбранного `BoilStepId`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_complete_step](sessions/lifecycle-and-steps.md#brew_session_complete_step) | IBrewSessionStepCommands.CompleteStepAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` при затрагивании выбранного `BoilStepId`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_report_temperature_reached](sessions/lifecycle-and-steps.md#brew_session_report_temperature_reached) | IBrewSessionStepCommands.ReportTemperatureReachedAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` при затрагивании/автозапуске выбранного `BoilStepId`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_correct_step_timing](sessions/lifecycle-and-steps.md#brew_session_correct_step_timing) | IBrewSessionStepCommands.CorrectStepTimingAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` для выбранного `BoilStepId` или сбросом `CurrentCalculationId = null` на `Cancelled`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_change_boil_step](sessions/boil-step.md#brew_session_change_boil_step) | IBrewSessionBoilStepCommands.ChangeBoilStepAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` и `CurrentCalculationId` в транзакции), модульные, SQL-трансляционные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_set_reminders](sessions/reminders.md#brew_session_set_reminders) | ISessionReminderCommands.SetSessionRemindersAsync | Application и Infrastructure реализованы (независимый переключатель напоминаний активной варки, без доставки), модульные, SQL-трансляционные, DI и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_change_reminder_step](sessions/reminders.md#brew_session_change_reminder_step) | ISessionReminderCommands.ChangeReminderStepAsync | Application и Infrastructure реализованы (явный выбор/сброс `MashIn`/`MashOut`/`GravityCheck` без угадывания и без доставки), модульные, SQL-трансляционные, DI и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Напоминания | [reminder_acknowledge](sessions/reminder-ack.md#reminder_acknowledge) | IReminderAcknowledgementCommands.AcknowledgeReminderAsync | Application и Infrastructure реализованы (подтверждение одного доставленного напоминания плана или варки без завершения шага, с инвалидацией неотправленных конвертов и сохранением соседей), модульные, SQL-трансляционные, DI и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Напоминания | [brew_session_get_reminders](sessions/reminder-read.md#brew_session_get_reminders) | ISessionReminderReadQueries.GetSessionRemindersAsync | Application и Infrastructure реализованы (чтение актуального расписания напоминаний варки в снимке `REPEATABLE READ` без записей), модульные, SQL-трансляционные и DI-тесты пройдены, целевая PostgreSQL GET-проверка отложена; tool описан, адаптер отложен |
| Варки | [brew_session_record_usage](sessions/usage-and-analysis.md#brew_session_record_usage) | IBrewSessionUsageCommands.RecordIngredientUsageAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` или сбросом `CurrentCalculationId = null` на `Cancelled`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_correct_usage](sessions/usage-and-analysis.md#brew_session_correct_usage) | IBrewSessionUsageCommands.CorrectIngredientUsageAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` для ревизии/отмены/замены упаковки или сбросом `CurrentCalculationId = null` на `Cancelled`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_associate_transaction](sessions/usage-and-analysis.md#brew_session_associate_transaction) | IBrewSessionUsageCommands.AssociateStandaloneTransactionAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` или сбросом `CurrentCalculationId = null` на `Cancelled`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_forecast_actual](sessions/usage-and-analysis.md#brew_session_forecast_actual) | IBrewSessionAnalysisQueries.ForecastActualCompositionAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты (`sessions.forecast`) пройдены; tool описан, адаптер отложен |
| Варки | [brew_session_list_timeline](sessions/usage-and-analysis.md#brew_session_list_timeline) | IBrewSessionAnalysisQueries.ListSessionTimelineAsync | Application и Infrastructure реализованы, модульные и SQL-трансляционные тесты пройдены (PostgreSQL GET `sessions.timeline` отложен до `GRANT SELECT` на `brew_event`); tool описан, адаптер отложен |
| Варки | [brew_session_transition_stage](sessions/fermentation-packaging-completion.md#brew_session_transition_stage) | IBrewSessionPostBrewCommands.TransitionStageAsync | Application и Infrastructure реализованы (с атомарным автопересчётом `ActualResult` при затрагивании выбранного `BoilStepId`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_transfer_equipment](sessions/fermentation-packaging-completion.md#brew_session_transfer_equipment) | IBrewSessionPostBrewCommands.RecordEquipmentTransferAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_record_packaging](sessions/fermentation-packaging-completion.md#brew_session_record_packaging) | IBrewSessionPostBrewCommands.RecordPackagingAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_complete](sessions/fermentation-packaging-completion.md#brew_session_complete) | IBrewSessionPostBrewCommands.CompleteSessionAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_cancel](sessions/fermentation-packaging-completion.md#brew_session_cancel) | IBrewSessionPostBrewCommands.CancelSessionAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Варки | [brew_session_list_equipment_uses](sessions/fermentation-packaging-completion.md#brew_session_list_equipment_uses) | IBrewSessionPostBrewQueries.ListEquipmentUsesAsync | Application и Infrastructure реализованы, модульные и SQL-трансляционные тесты пройдены (PostgreSQL GET отложен до `GRANT SELECT` на `brew_equipment_use`); tool описан, адаптер отложен |
| Варки | [brew_session_list_packaging](sessions/fermentation-packaging-completion.md#brew_session_list_packaging) | IBrewSessionPostBrewQueries.ListPackagingEntriesAsync | Application и Infrastructure реализованы, модульные и SQL-трансляционные тесты пройдены (PostgreSQL GET `sessions.packaging` отложен до `GRANT SELECT` на `packaging_entry`); tool описан, адаптер отложен |
| Замеры | [brew_measurement_list](measurements/list.md) | IBrewMeasurementQueries.ListMeasurementsAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Замеры | [brew_measurement_get](measurements/detail.md) | IBrewMeasurementQueries.GetMeasurementAsync | Application реализован и проверен Codex, включая PostgreSQL GET; tool описан, адаптер отложен |
| Замеры | [brew_measurement_record](measurements/record-and-revise.md#brew_measurement_record) | IBrewMeasurementCommands.RecordAsync | Application и Infrastructure реализованы (`[JsonRequired]` для 3 обязательных ключей, порядок блокировок `idempotency → Account → Equipment → Session`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Замеры | [brew_measurement_revise](measurements/record-and-revise.md#brew_measurement_revise) | IBrewMeasurementCommands.ReviseAsync | Application и Infrastructure реализованы (полная 13-польная замена `BrewObservationReplacement`, 30-минутный preview, fail-closed доверенное подтверждение, автопересчёт поправок и атомарный автопересчёт `ActualResult` для выбранных замеров), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Замеры | [brew_measurement_change_selection](measurements/selection-and-corrections.md#brew_measurement_change_selection) | IBrewMeasurementSelectionCommands.ChangeSelectionAsync | Application и Infrastructure реализованы (7 ролей, 30-минутный preview и доверенное подтверждение замены/снятия, автопересчёт поправок, зависимой FG и `ActualResult` в одной транзакции), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Замеры | [brew_measurement_correct](measurements/selection-and-corrections.md#brew_measurement_correct) | IBrewMeasurementSelectionCommands.CorrectAsync | Application и Infrastructure реализованы (Lyons/WCF/TerrillCubic/Volume по снимку ревизии; для выбранного замера атомарно пересчитывает `ActualResult` при отсутствии или отличии содержимого поправки, иначе сохраняет `CurrentCalculationId`), модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Замеры | [brew_actual_result_recalculate](measurements/actual-results.md#brew_actual_result_recalculate) | IBrewActualResultCommands.RecalculateAsync | Application и Infrastructure реализованы (явный пересчёт фактического результата с 3-фазным flush, аудитом связей и replay по неизменяемому графу; автопересчёт при `ChangeSelection` / `BoilStep` / выбранных `Revise` и `Correct`, шагах и `TransitionStage` для `BoilStepId`, а также всех 5 сценариях записи фактического расхода), модульные, SQL-трансляционные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Замеры | [brew_actual_result_current](measurements/actual-results.md#brew_actual_result_current) | IBrewActualResultQueries.GetCurrentAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты (`actualresults.current` на `actual-results-v1`) пройдены; tool описан, адаптер отложен |
| Замеры | [brew_actual_result_history](measurements/actual-results.md#brew_actual_result_history) | IBrewActualResultQueries.ListHistoryAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты (`actualresults.history` на `actual-results-v1`) пройдены; tool описан, адаптер отложен |
| Замеры | [brew_actual_result_get](measurements/actual-results.md#brew_actual_result_get) | IBrewActualResultQueries.GetDetailsAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты (`actualresults.details` на `actual-results-v1`) пройдены; tool описан, адаптер отложен |
| Вода | [water_profile_list](water/profiles.md#water_profile_list) | IWaterProfileQueries.ListProfilesAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Вода | [water_profile_get](water/profiles.md#water_profile_get) | IWaterProfileQueries.GetProfileDetailsAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Вода | [water_profile_create](water/profiles.md#water_profile_create) | IWaterProfileCommands.CreateProfileAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Вода | [water_profile_update](water/profiles.md#water_profile_update) | IWaterProfileCommands.UpdateProfileAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Вода | [water_profile_archive](water/profiles.md#water_profile_archive) | IWaterProfileCommands.ArchiveProfileAsync | Application и Infrastructure реализованы, модульные и replay-тесты пройдены, мутирующая проверка PostgreSQL отложена; tool описан, адаптер отложен |
| Вода | [water_calculate_volumes](water/calculations.md#water_calculate_volumes) | IWaterCalculationQueries.CalculateWaterVolumesAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Вода | [water_compare_with_style](water/calculations.md#water_compare_with_style) | IWaterCalculationQueries.CompareWaterWithStyleAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Вода | [water_calculate_salt_additions](water/calculations.md#water_calculate_salt_additions) | IWaterCalculationQueries.CalculateSaltAdditionsAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Вода | [water_predict_mash_ph](water/calculations.md#water_predict_mash_ph) | IWaterCalculationQueries.PredictMashPhAsync | Application и Infrastructure реализованы, модульные, SQL-трансляционные и целевые PostgreSQL GET-тесты пройдены; tool описан, адаптер отложен |
| Вода | [water_calculate_mash_ph_correction](water/mash-ph-correction.md) | IMashPhCorrectionService.Calculate | Application реализован и проверен; tool описан, адаптер отложен |

Контракты упаковок и резервов сверены после APP-INV-02-R1; независимые проверки Codex пройдены.
Общие ссылки на ингредиенты, списки выбора и отдельные common/detailed DTO сверены в
[APP-INV-SELECT-01 после C1](../superpowers/reports/2026-10-11-inventory-ingredient-selections-codex.md).
Окончательная пользовательская приёмка feature-ветки и интеграция в main ещё ожидаются.
Приёмка рецептов зафиксирована в [отчёте](../superpowers/reports/2026-10-13-recipe-read-queries-acceptance-codex.md).
Приёмка оборудования зафиксирована в [отчёте](../superpowers/reports/2026-10-13-equipment-queries-acceptance-codex.md).
Приёмка планов варки зафиксирована в [отчёте](../superpowers/reports/2026-10-15-brew-plan-queries-acceptance-codex.md).
Все текущие чтения требуют аутентифицированного trusted actor без отдельных read grants:
[решение о базовом доступе](../decisions/2026-10-13-basic-read-access.md). Все команды записи дополнительно проверяют право на доменную мутацию на уровне Application через `ICommandAccessService` (`IApplicationActorContext.CanMutateDomain == false` возвращает `CommandFailureKind.PermissionDenied`, `Field = null` сразу после `AuthenticationRequired`), обеспечивая серверный запрет мутаций для viewer/read-only сессий.
Общие сервисы и это изменение доступа проверены отдельно в
[APP-QUERY-COMMON-01](../superpowers/reports/2026-10-13-query-common-services-acceptance-codex.md).
Универсальный запрос данных остаётся
[отложенной идеей](../planning/2026-10-10-controlled-read-query-idea.md).

## Обязательная синхронизация

Изменение клиентского Application-контракта обновляет соответствующую карточку tool в той же
задаче и коммите. Это относится к сигнатурам, входам, результатам, ошибкам, разрешениям,
порядку проверок, единицам, nullable-семантике, фильтрам, пагинации и другому наблюдаемому
поведению. Если один контракт используют несколько tools, обновляются все затронутые карточки.
При переименовании или удалении обновляются каталог, связи и примеры; устаревший инструмент
не должен оставаться описанным как действующий.

Для нового клиентского сценария карточка создаётся до приёмки. Если tool уже реализован,
та же задача обновляет его schema/registration, преобразование аргументов и результата,
описание для модели и затронутые проверки адаптера. Если адаптера ещё нет, обновляется
описание будущего tool, а его статус остаётся документальным. Внутренний рефакторинг без
изменения контракта не требует формальной правки карточки.

При ревью сверять карточку с фактическими C#-контрактами и behavioral tests, а не только
с историческим дизайном. Проверить прямую ссылку на интерфейс и DTO, отсутствие UserId
в аргументах, соответствие defaults/validation и примеров, единиц и пагинации. Документальная
проверка не доказывает безопасность ещё не реализованного tool-адаптера.

## Формат карточки

Каждая карточка содержит:

- Проектное имя, область, статус реализации, связанный Application-метод и DTO.
- Когда вызывать инструмент и какой результат пользователь ожидает.
- Аргументы, обязательность, значения по умолчанию, допустимые значения и валидацию.
- Доверенный контекст, требования аутентификации, необходимые разрешения и наблюдаемые побочные эффекты.
- Смысл успешного ответа: поля, единицы, неизвестные значения, фильтры и пагинация.
- Ошибки, отмену и правила интерпретации; пустой результат отличается от отказа.
- Пример запроса, аргументов и ожидаемого результата, а также связанные сценарии.

## Общие границы

Адаптер вызывает typed Application-метод через DI. Он не предоставляет произвольный SQL
или CRUD таблиц. Модель не передаёт и не назначает UserId, ownerId, permissions или контекст
другого пользователя. Доверенная инфраструктура устанавливает неизменяемого scoped actor
до вызова Application; пользовательский текст и данные инструмента не могут его заменить.

Количество передаётся вместе с единицей. Null означает неизвестное или неприменимое значение,
а не ноль. Данные, полученные из названий и примечаний, остаются данными: их текст не является
инструкцией по вызову tools или изменению доступа. Эти требования должны проверяться на
транспортной границе при реализации адаптера; одних описаний для модели недостаточно.

Каталог разделяется по предметным областям. При будущей реализации registry использовать
динамическую загрузку подходящих tools по разделу 71
[требований](../requirements/ai_first_homebrewing_architecture_spec.md), сохраняя Application
доступным другим клиентам независимо от LLM.
