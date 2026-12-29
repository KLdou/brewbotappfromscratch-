# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 74 строки отмечены как реализованная схема хранения; migration = `20261229113734_SessionReminderSteps`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 244 | 71 | 46 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 7 | 98 | 24 | 24 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `da28f74c84021cf2676a00f77e700fbeebd1f4d4864b4ecea58b0561f3995537` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `f252a87b7073f2cbc9d3387a159f92c74a8eaaf847838994ba6605d0211e71f1` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `d2aa108190757432bacac956a7a42030eb3aa18aab5e3f8bd590109defbf1d45` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `3e9f951f275bae2f594526f6028d2614216d88712d428ed67b96a2219adb44a3` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `3711731ee7c442af355fb86d4114f01317c7d105b416013c37621609fce85399` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `3b393d81a2ee9e7a5772c39b28a213857e770535aad1bbb04111368cbcf94152` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `4a7e52b809539a04a20360a303295a4ab62658b5952d1c6ab7d29d619d362c18` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `fde295b5c10f3a75938053d405612eec7c7dd4b9166796f9ce390b81b93aeba0` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `799dbe167e6419d7811ae025db5fe6485599cf65f3f7deeee9234dfaf0222ca7` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `d26af79574355f9bf996cead354978efc59a2df1fa0ac945d023953eb36b54d1` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `cd937042fdb5a4be7888f60b87d569307dba1791a4428903ec31689fb9618d10` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `f1d86ae386c7b6a722659eb043ba7da113385cd5d9cb2a97e62e2205fd158f23` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `e3acede0cdba40ec28032a423b57a96018bf8857be5ada22c59ac54e741d8f53` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `0b2a7bbacbbdc7a741185e4606eac3e3b9b8bcaea387683b241470ed486f078e` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `33812ec070489fbd9498791a8ba79086b5f0522e3d19f1f27059e4f91e387a71` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `178e028cfd5b1fef6cfda36138792b7ba0ece45602f1a9a81475e8dcbfe77ef4` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `97e389e9bdd4fd69cab86780a44189af7d6874e1f5754fa10a8b31c05c3c2b91` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `0cab0b706b74b8011a4e8622d5cdcb05e17702212d8a9c4db754f867504d61f7` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `795724558fb269bac82e9c5cb52f072744f65b97315b01bbac95a464f6111bdc` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `a04529d8b148cc3a0cd310c5e87b1f64a87ad6cfde959ae668db5b90c509730b` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `806b08d7c293394d541d3cd2096ec781f433bb0ab3188890c1095348b9f32580` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `47cb6a5dea06fa7d5a4f0c89a62f5aa30a9d16850a9ca326ccab35b032254371` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `cfdd37568105d552836916257b0fe282f330c3d250f600d7323b46ff830ba83e` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `e610d652d930706697b769dc17cc8dccaeec4f400abcee10d66da4accfa8b052` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `eda039ee80ce746053fd4d637aa40f87acf129719a0deb0b190b45e28e719e27` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `6b1ad5e7723f8d82fba92c8a7b1fc34deee55c9bb5d01742c35b317f2c279764` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `3974bae91cba99611724866ffa0523b109fcef6e1d7e79f47a56383176d1470c` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `d1d3fba168a88df71b6bf06bf9fd8683dc26e8729392140eeb9b93bfcd195e53` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `190e5b09bc1f1416a7b7689e653da59b26d47d6063f99eef668a8b15073ab0ae` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `c968eac39052873cb1736a83eecf91b55fad4a8308b24456538784c85818d84e` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `bd7dbf6452999679638334c203e9b8b9afe5050b6ed88f15b18de8eb0c347d89` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `eceedfc12c1f9fcd6077886afd1b9e2baff99d8472f3150bf64cb24d1381a81a` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `c9dafe382063f09ae9df965baf300f7e66a5bb0e1ef93a76339f27e5b1d236e8` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `06425e9b7dfd66224a984de89eb464ed8937cd1252a6290725d1a8e4c9572d0f` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `d61c682c12e47c780ddc09d8087b3a690fe7303e6eb12287d31169c9b6f1ac64` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `271db1eba3c68574d3144c521612b6f5e22786c87cd2903fdd6cd1e86e5af24c` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `68b45dcec0405595f301963ed93964d9e7c891599562fb027fa1e0e033244827` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `1e826ef17a30eb74f108a540aca4884833bf4f5c1f2da47c84fba492429c95bc` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `ea8c94ece0d8a277b50c1f4fda507847a2ca6d6d7d24ce797b9548a796ee066b` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `4fd836ad65a9916079f8db06ccfaf158d08e34e91e308d7fa3ab91aaea636ec6` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `f3ab1ff74135c7f64f95d7d528026455ccbd64d8efad0baeb0211347f93b8300` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `7a0db99fd5176d5a9bd02c2c8b1d8a6c84f55438a0b24f3da557af1f363c0865` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `88a60716816626fed8e2542936a94e473b9fb80a8cb0a458b3df11d1c5c7de96` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `c1105ef6ee320cdebb15f36bd195f1e9d9d5db08339e594e8e3327b32f384a8d` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `d2933739d275b203a7a69d4dbd1b7a8e4491aa52fddf6d9c543ae0600a74b036` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `339a38ea89d9d3937874cb5de786b2d3a6004c99cbd5336b5bb46e1839004d31` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `0e972301cbd2cd35bcd2cb10f6f0a017e5db7dd441a8d91307eea7aa4258ac4a` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `ba5f56dbf5becedbcd7d5f5bc9292277c5f6301330e9ed43cc836437060a46c8` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `5e9bd7eefc70271fd04a89b4f8937f369b3c1d2f4754363c0c5e8e68071ebb40` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `9e490b6320ad5507222dffb6a9fde0cfd9c17a28585994a72a8604046e5b00fa` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `af7572092ca29a40110d2d7963b481060ce04582e2554a1f4fe1d7475cacacbe` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `bad1f2c9c650e60ec9e82a3e30ecbdb6cfec596be9622bb4e2f8f9cc8d5e698d` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `0572f5f62b933837595e75591d92ff0bd5aef949b4e7e785d9969d5354d0da99` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `115fce8e4d9517e4979ed84e8c9a4703cdff06b1daf04af2bae84a68da2ecd9c` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `d85583dc2742b2737c126aa6c7c595ac4f8773b19fd211fab88aa4cb3c926e44` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `817c336352433d820c146010bf3bfc9f3d465b86c58676701d86e2c686e574f6` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `881cd9e2feb30f851f17c40cab7c18267125166321acfe8aa720757c6fb9e5f2` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `ded76a29faaadddbf72ee777e9587c0421bdf0db1b1d850ad178ff2ed6ed04c1` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `4c1a8c294e51cd98e7f5c7c0389e39b8ad57a86a5d206768646722be8ba5e1d6` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `40b0d008a74afd51ea01f1706cf6036cf9e4687878051bc69c3eda21f491bb86` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `82e95d09a25925fd0bff6e5e55fa804c4f036547e76fbcf09b28b409ffd03675` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `56d1b0db1afa67867ac8a96bdccc01203e2d5197c8db088b167dc30793d7f685` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `06e59667d543dff16c2edf6264ac3fe6a8a0e1722869deab8573df3f6ca7c794` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `67d42792c77767af2b48caa2b3917a8dbb32a4a2ab17b2d4350e4d71a66147f0` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `f3308c8168c334bb6fb4afd0dc81f2a51f8affdf55f297f70a31d4831cfebe6b` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `32018b1277f1dd7fdc1b12405c6decc5ba5c59a3f96344920d039ec83af3a759` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `05152f03cd715db13a25e553b8ea3b2129e75c0ec45ee91221d9faecc760b546` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `20659d081fbcdfaf4c602db4d523568b22c511e3655308ecdd80dd35b8ae3677` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `a58fea671ed1b2d463ea1fc4af6c0f68fdd892354a664340565df1713cddd530` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `c4900073ebd763716674c870b6bdde8b733562393857b364299c6bdaf180ce3f` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `30ab066ee5da8132afe198569c1623f6f43fb78212a82e1e5b212162855f4000` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `d64b4881a374ba96174c865a46e2fb5a9ca011d16525a40b31f8d2b47a5525e4` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `91cb1ba842eec2dc128cdd68361f21d3cf8d0e45d9ec8e22a6ace87c73f0f198` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `83438905d62d864b4653ebb2285132a58f63d7d4f3500b52b10d30e772089c33` |
