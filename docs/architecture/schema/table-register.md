# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 76 строк отмечены как реализованная схема хранения; migration = `20261231040645_AiQuotaReservation`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 244 | 71 | 46 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 9 | 120 | 27 | 26 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `9e4ddafc0d8db9a1b12c0983634ba53b695cc6b8c5bf62075576ff1ef6789ca7` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `bf38b2552a3efc50781eae0a4630539729c94605a14019130c9c8d178ecea106` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `a06c91e8ab7792be715c2ea88a34646c5607758c9a00525dfc217a98cb4844a3` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `45c393a96b85f9a1130e9da9b994dad67386f6baf7077144a91f009525c10e50` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `a4bd3d35b734ac339dc2928d18eb18a46827915323a4c6517e12696c4953e867` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `fa6486a29c4b7100eeb3016800de89c7448f4b9c02272ca27b619ebf7ab13a05` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `06e34746ac33d0b0cf72339ca82bc6c16abcb2d08c88c7fd0ab0d50e863ffa80` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `de6856eab0bce01e7fde3857bd384d02b1a88b948c11c0b351590198865a8239` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `720ae722d03032b17d814bef9e714b3d90e457fbaf3a63d587dee30f2f35b06f` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `db23b254f4699e181b2996c034fae6180b3ae77e54d0cfc0eb322a4be122e238` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `276d841586e4200f5bf27f754f85ea45f7f106d603413f11df8701ce98a8c63f` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `9ce2365ab1d2c105c5b9adf1e1691a08eaaa435b3a4b2b04ed22503e71e9b260` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `e0007efe1ed8975682cc36125d3e8f49cd94135f6ac808b3482c7e451402e75e` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `23955ca9dc847000d51a8d41ec63d684258284923071077859c7345e33df26e6` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `ad1c883dec1dace1fb13f99ab72cc5e4d855fee11b93650d748291a016242687` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `45cc9c490d206fa1039ad3b306acc7175b88c708a86b6a928df08bb137705861` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `22e11a0e72c88e425d97c8984dfc7dc59a07466b141c072894bfdcd1e02a4af2` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `618449b1e471fd1faabaf3a29b92727e9e9c9b0f449af1f6bf0bb3ea5800ac59` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `dd5c4f3171f43ba356ffb9c6092fe0554087175a5a5a38d77ab7598d3f85b87a` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `d7528b75cd4818511e9cc0f3f8f209365c5e3e72c402c90a10ccf6be6135d2ad` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `3e2ed39378b1febc301a5a6133f74f00c552f05f4d1d13fe84049592f9f4d0fd` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `925d2c06b03834e84d4ea979404918756548dd79342429f8efc7af9f9b819079` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `afa693b8e5683df0b453c58b7f8d6cd046933e07ec3ce11a89451b6035f838fe` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `5bbaf51d6a8907d7310a20ea56c39bea112e49a59bcea67deef1eb7d7a1f78c0` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `28ae7cec1b5eb792c4f75075d44a36b9dd30f01eae23bd34d16a211d5dfcfc44` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `870bcd3a8f8d166143695c2d9c8833c9514cd5fe9b01e0982a9ee129a4dc7c4d` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `affd9ad821a7e03e256ea73eb9ee666af9e43923bd8197f4d63f13c6d96d773a` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `b7d93647347bf5dc55d383faf5054f8f0ec41d05fcf3bc415af9c520d9935e18` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `72d9db07eb4f6cc619a0b527becbe83bd03974e2880f6f14a8b5298542351e30` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `2ec43d3686ea41eb50cb777e1631e72079dc3d246156479ba842bc94367084a5` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `2a4ba8b5aa474288624e46cc088d155ec4835d1656343250c4bc5b7ca0bb3ede` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `3ba30260318a8c8ca28c980e336f2d04965b7f7847cb19345161ddcd9dc11fc8` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `b3c9a3461fc85c84788499a3029e11b810ba90b9f9643c5b1cacb942f98a6dd5` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `79c4a92e0cfbf8d1a1a31e746003d8e678237b0f9c9cbca99687a01403a2b65f` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `572f68ec6d24834c1f1e040b8a80c2d80210f9c153152b520b0b616a14ffd762` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `917dab611737feb72053aa8c4b3cfef1beaaa649d2f3d7c1cc5efdcd75855bd8` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `85f827e5122850a35366d67955c3517753098d41d24c14ae4bf1829e91fb7ddd` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `d93e0effb4ed0773564acc1e1081cfe0c3a5be83041b1f7ceaa8fb39f18a12ff` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `cbe8b80a031da547119606fbd882c0e268edb59925003e22814b20c8beed0363` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `594f407b1ee09990d6ccd2edc6029f3c5833364cd4e37b5b55798a679d0731aa` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `2e05afd3af97c4f8385078078304e069bc069ded2dc4d60db93bd5e85197eec8` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `cfcee6e35a1c05fa65309825c5937e2527d07ce5118c88536ca9dd9ddf04cb73` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `6b21ac1b70812e80bf1596c8050b7513e40574812f59db14c0a4923179f20b02` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `c9363a0cd63b15d3cd9235e272610dba4ed1755788b3e2d6e60e58440042f6a7` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `3146bd2f4d26481c06c7bea0085516962b723ee8334e3b4442af282c3cb32b95` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `29da284c595cfa694ad0c375b787199f3109bf1b7c99993461180d932dbf86ac` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `9fd20bbfaf4da2732356b43ea46e64f27ac44fbbd0778bb13f23d02a2f2eaf1d` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `bd8c2ead2549533abbda4c9901eb2ebf38795492b19312c5fadcded91ced3bed` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `71d87dfae5a5cd97694a2fd1d36602937de80974dc242c0e61ae5c7710db1794` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `919ac7bec9ce671bfa052e638a64d40e05bc22f3ca0ff25ca4006694016c085d` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `214608e3874ea1bf167708e57db521515b969a7e208a6172c99605aaa9c15fbb` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `6f8c90f7c6f6da747c33bf93d4c01dfb9e83d87fd4bf2206b2f5b7634d53fa70` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `d18eda0594875ff1bea9db556184a20722b43fc717dd4213a1e98c02fbea9537` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `81a2e32ecc06ff9f985ee8de9df20a8eecbd60ab6b2a1d0209a26fcdef48d385` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `e1f0c0403980dedf447e8468f5ad6d90f808d7e912b04f962214fef6e6c783af` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `ac3779624fec8fa7d707c0a91ea500120fa24c9d9c335de0c5d257c159ead885` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `a2d3302edc28ceecb49b9f7bd8347dc195b19c2c3ba38dbf26d9b554b2bfb661` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `649ad2744d9b4896ddb91617fcbd0e290ca83827b8b654d4d597fce6bc35e0ce` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `2666a78c2a6e01fa4479a91fae17351a8ffc8e985230c2885487f0df71268001` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `eedc6999cb78480707b97ebba698899cdaa05bfd5765d81ed194e61c2b9f07a1` |
| `telegram_reply_outbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_reply_outbox) | Первый выпуск | `74c6c5906e90663a7041537acf009e5fb0aec660c0abbb0bfc1c26b81a0a4bc5` |
| `ai_quota_reservation` | [Telegram, диалоги и уведомления](modules/07-communication.md#ai_quota_reservation) | Первый выпуск | `9ed83a7123b4c2bfa28a466881c451f9c910a31ab10986ebcace8155afaa8c97` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `d0c77c071980688decfb7d3344916acb6ed397807ce56c4adb0d3eb91c3c363c` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `a9762654ebb04dafda24955c33e56dd695434b3f2dc133a3ea2c6214c7392212` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `27469e16f8a3769eff3b1df2c7617b713bf16a7a275c172a984b43ea5235820a` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `a7008bf9a6de915a37376e4132b3dac59682a3803fc15d570bc02c5dcd57fed0` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `bf605360553929d3cd54cdbbce46657b4f8b4d2f5025dfacf4a9bc3cf0b88f79` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `89d466342e159d032d713d5313613d76b407ca9c5120f66db5242e7fa0e60624` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `eff9d66d475261d4a1edac7839de1ee1e107daa74d88e63bce703c70028afb8c` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `9855e29589cb9f8fca62fd6226743d653fe5a823edc8be075f88f7659fffb001` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `b8bc03d4b43ce8a8fca9f9fa489045c12a5bf04674ee14f0c284274e3cd758fc` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `e382840889c89664dcd75d802a23595655f81d06349d85b0a0529ad2b912b9e2` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `9ff9298b3652976c8a5c42c92b92d93768100a0ad56110dcdd20fc94089697d3` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `2550c4e51db6c9c87f92c6e83340dbdfab3010329578b805ab1c084c3e6e3a62` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `58e2ce3bb081b0016838090732759189cbb64bf20810a40605092d2000e2e554` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `b2895c9d748aacd3f9e740edd30de83a9f9faae5178d78d800fe00f3b6db3d2f` |
