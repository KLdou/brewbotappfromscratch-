# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 78 строк отмечены как реализованная схема хранения; migration = `20261231103857_TelegramReceiptOutboxLink`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 244 | 71 | 46 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 11 | 144 | 30 | 29 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `a1d9fc89e27ee5f27c0c23f0cd193e5eb745bbfed71b0005ebc73c8aa5c4c5e2` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `2793e68456d6be47cddbd8a02deb59dc4a07163c75c888b79b7ebc46f8ebdc31` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `2b069fccb458df03e28e53878db52f2adda12d58b7e00539a69eb5e5366b1d05` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `4ca0ae7cedb4ebfda6ef321b353fe50c4db9d4e420d1d8efb51e0538ae8bf4dc` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `8cdd3bd0c4695592390d4cc3b91c2401bbfec174abcae069b84bab041feae394` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `f3fb2d58dec7737d9ae23dadb7a36a2c9c73b702f137848d17f417d4dc0edae2` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `76e5ead5d423eab71e24d8b3bc27a72d5c711b7599a8f17824117339312441a3` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `22f09468b01ed281a532f03af9c7e20069e3dfcc403e148cf0b035385bd1cd39` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `d7c1b38be75b6cbfb9e5aa2bd2fa1c7f81327a145590c36fb1c6dc9516fa5280` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `0a60dee0fd604b77718fdaf0ce15ce0d55283dc6bc93c4ab271f960503bc264c` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `bd6e82c24591b284d2f46e8967a1623b8a6b39a850db43c6f6a7dee45c45fe85` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `dc47bc1f459f3a052f9fb5f8a95044a3b3eea1b73875e42be8232ed65be745c1` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `a254903673c33d753aad6e11199da37972904070009e1ee9a6f255291c54084a` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `7fdab79ca63b78cc1f5a907bba4b77b10ffd14219fa3ea5cf7fdc58d40239d8f` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `f556d7f80629ab0a32889e783be2b35fb81435b1296e581c578a82cb908c9725` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `c4c1f464c317bd651840888f90b3782e39fa423281a6c753f3f47ac6638c52fa` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `ee94e2585dcde1d22c38d32f61093c657603fded98faae0b2e0f7f8e1deb2ffa` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `929707aa432a5c1ee2fc760d8bf2dd1caf270ac7691b2f0956d7e158c82b9afa` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `92492e0b1f27a54a41c27afed52de6652a7ac6262d281cb695fb57169b2f7368` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `d76c39998b08209ef8fa5968542b30e8713a5e1f027a7a286718e74b102db424` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `81f070e4e0a8bba133210aa53f7db0609c04b5e2c9a9bbe3f96b34f7a6c365dc` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `c50ed3dee7af12d2689fca24d6f1978223ea1a89b3743bbe6dd1ab57fd9e445d` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `6d682e3205647acf270a8fda5b411150ad8df680e22196f8e78a9f58c2516a51` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `d9ea15ea2bd2c0c683ef1cfea81a5689b069268f6ced4edcc28e214cf4799812` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `0632f96df59580f953db57506049ed6a34993db81cd0b302c99e9266e51a05cf` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `32fff5b0f4f0a1c662599080c3b600f1ce473227f0e92f3784d8a29fd1f20a2d` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `4db402d66b66c48c04216b67a15b6bcb046cba82760b2a0e96663bec0dd93dba` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `17212ee5c52c68017a8c8975b2627dd537b264efa67c93f81445efc69e6efd8e` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `4a7a6dd85f60cbb79e5955d3ad4eb6c893557974cfcc400feaf368f9e36eaabd` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `958dd573c43fe7025ed63203c8208f677b64251817ff5f2a75dfba77f508b0d0` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `cf829c3020fa67a0113d54734aba5feefb03db1d2136f729f6714fd8b14a703d` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `7b7ba3fba71d05cb1dfc5a523773d2afd3da44548cc88bf7565413d4f429a292` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `c8763dd8592f5a906f21db82c4794a14100d24064dfa73f692760564e80ff7f2` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `08a479d45f18e2d4b71bf7665792c337bc08a8fc7f57c740449f07b29b4094d9` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `669dae622122bc4f93cbb1ddaed33a795cac21e22ffd7ea569dee448dabfd7dc` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `7eb0d8bcd06888b9673fab2b1e6648681d166fe12b80825fc4599e6b6a1caf62` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `baf2e6c7be01fa48fddd549b6aa4612db1141c946872d4f20a69c8fdf80b70eb` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `1f0135450898cffd0e74b63868867bf2c3fc00f10a7b4865338f0785985ef8ec` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `9ed9828fb1380a92b1c5a66a299f91a6ac397928b166ef1f49aa1002711ebe46` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `d522afe8162ee9edc22f30b706eb883dc6a6360aef318cb2b33690a73178f7ed` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `5e36c9bbabc8156ac104d5b73c4db4e41f82717ff920899f154156b463fc741f` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `e2bbfa700bb5aaf7c96e771c3f89d8ed223f8007b89dc5a3ae172d6e7cbd929c` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `64fa64862a9d3f420cf2679be252036249f2d42cfa37584a99295b957e6be20c` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `863ef116ee9f18d89f448d1fa0c01ab57041a587cdaca7d8d3b7b46378c662ca` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `ff38e5d97b1b9522d956a7f6c86998529e6e47c1643194cb4562aba9f523b8ee` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `c551f689dffee3b8157432f68f111be825e1429af206ae0fe982cfc83e978061` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `cfc2c8c1ce395c544598c6a54fd2589e0b48443fd242e40c9fbe2d25f943615d` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `74a5ec1b84713a3f4c0ceddac5a4b74efef1943c6fdfe1b4ebea99ae719a1d83` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `cb9c306101ad55d0ce9f467ce39bf981044e3fa84cc78aaf9503c33ab5413fab` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `c476de2d39ee8ed8def8295cd9a38fbeac0ce274f92b05ccffc8c2f78af95dcc` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `d2b1ed4f0400015d687f3d0fadaaa5e738724a222cee0ba4c682cfa702eb7e17` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `c9ead0cb2462bf4f891973931f257f0ea3f57cd93df18565d025f00553b41832` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `7d207f0fe5495b12e12859f4c912b128840f91e38a8ab051cf084b20cc74b0c5` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `6f98cb3ae084e0df6875e4880a87b432a7be9bad249074976345bbdce40170e5` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `3a26afba7f828d4dfdcf924fbe40cf65496dcd39243479d0a45a1e308f23a598` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `5a6d67d646476c79fe07c76ad7c39170171536fc35fae5d34511d3bf486c247b` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `1c30a508de4b4eaa9bb656a89f840af2103fc2bd4f37cda781d6bc22ee2cf9a4` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `4db717f595f0caa8199275e338e57fff774212dce3ea3de1be0d55280310cbfb` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `972399769297dc7e48d6fc1feea18e038857dbe3ab7cd7723129f93ec628428c` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `1555b26b713bb3151bde365526308b77e2b89363504a39212392ab1f2694e91d` |
| `telegram_reply_outbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_reply_outbox) | Первый выпуск | `f5a0e0b441fe115039cfbc5e8f8ed0d814ea3d92f1404d3bb21193cc9ec1c834` |
| `ai_quota_reservation` | [Telegram, диалоги и уведомления](modules/07-communication.md#ai_quota_reservation) | Первый выпуск | `3a5b3f5e908b6c8b53146f14d55da5baf9c6329b7b619f36da917abe2388f466` |
| `inventory_receipt_journal` | [Telegram, диалоги и уведомления](modules/07-communication.md#inventory_receipt_journal) | Первый выпуск | `f1539005640a6b87d75a5544b500786529c6150b450b980e9817da99e819d398` |
| `inventory_receipt_journal_update` | [Telegram, диалоги и уведомления](modules/07-communication.md#inventory_receipt_journal_update) | Первый выпуск | `9710490b9f434a602f09c308196245ae149787195bb0a530a6cc14f35fc1489b` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `d37717b27a0f0f6916da6dfcf6ebc71ec3e608378b344881c563a1697020c273` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `061dd18ef96cd4b0d34d287156408a7f057a22f96125ecd7c326f5baf1742da1` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `4963099698efa76f5ad54d5dba51a1e69170b694025b3d5ad3246b13ca8779c1` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `081cd5bd4dc53af56ea4c84ba4cebba898f300bf6c259522d5e241c1b96ae155` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `225090c069174186b18556195515f16c173818d597b295cad273e62a26f489fc` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `bcca0b3ea9aa7d898d591940267859faed1ce52a28d348c7209ff01a546a7383` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `aeca5d7fb4319dfd4001e466db3db7daaa1c9af16df56d8899d1f1d40b0a1aa8` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `4c8b97638cb1e8e0f36d9afbe152c6cb129b77df55407f2002883862407b8ef2` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `ded532dad9ca6b914bfad33c684797a714f9c162ca704eda7baaec09406f6915` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `f7e4d72c48512b3522d8c31c9a55ce83f686204d4aa3d173bd3311424b241fda` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `14dfd795f27bc259f3ee50403457caaae7f909d33eda1564d8a7ab3dc5b55d02` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `b546b09e4de00edfab14e385b93c5b5277413b2979f80d22f2ac89e416674583` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `620b2e3dc2e7bc3fad8ad3ff98a3efe9773b8937a8dde1a56aba50085996d2c0` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `a86db5e417d870df762504ed67f8b9a90e54a6a8665d296c863ba39561e4c6e8` |
