# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 74 строки отмечены как реализованная схема хранения; migration = `20261007192548_InitialFullSchema`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 234 | 66 | 44 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 7 | 98 | 24 | 24 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `438e878843840ffa5f006d9b6774a4eb2efca059df529e8d6545118295affafc` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `388f2e9b3332b973eb3a9a24df3df10e12f923c6b7dbfb4fc2761f7781ddb1da` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `65e239dda15bf5671ad9457458d4ab62e4af3a36c48a70b0c52e798985e7754a` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `1e1b5305ccdbe9c64c8417473bfc337033279353cc3862b780cad512e186686b` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `fde8e7f75b9ad670eb73f833bdb601bcca69ab4485ff33c498a735d375d46a82` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `57b953bac076f22f5585c31bf0ad318a8b270f7f6bd5a41d015895f098847824` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `4293a8dba83867ba40a60c97cae97db91fba2abb849b20d5afae00f6327c8c81` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `858666e26032b40f0461b2d5c27c295414a175c0e4c0b10c2e51c5cd428d85fb` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `72b21e160abe176baa3be7d5b58cffdfdfb05933d7fffeefa6c72894f45a3345` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `5a2c0e4e597872560ec449095016e7311c3f06177b866a4119df52f7c5cdb6f1` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `de15ff99436c72a9383fa09a2789b85d394b1b1892d1063c437cb8ce132cbf6b` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `977f9599fc0874ef7420b617495f588c7d64bed170fc8cbdf65fee49750fddb2` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `cd3c2e8a2129e072b8106f88811c1f8204125fdf2a4acbc995d1e55ec00cad61` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `1f5d01a4b333cb98fd43ad8751cb065c74431ed02fe083a0a7a3fa51dd945e2b` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `f194f3055b35631b49e3b68affcc17ace86f2895e5c26408b586889beb23da5b` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `b1fd263c61c10c9894834572868d4dc7cda5323b92432d8d7ad8a59ea5b873f1` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `14bbddcc8662e321df22deb92debbbe316f6be710cb73e3c9192fe653aeab1a2` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `72d343691b9bffbc48a01a6599292997700aecceaad96d88ee0805f3ef020304` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `c16100ac006ca24a65d2d4c7f6552dffe45b9d4be7161812e94a12ac97176618` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `a146f51b9d60f8d69c9731539c2aabd77c8931c7f4e566be308b13e73edc096d` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `f064405e47ee17fdfeef101ae4df1b2d39db143a807d19de95811369207148b6` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `c2a3d6cb64530d9ab3cf64fc1636562d57d2c56bd4ac18c22ed310adf3fa8efa` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `1f28ad575c8b32bfc33563edef503a3e291762ecb45cb22504727cc1d124f248` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `caaf3b11ba9cde164aa8e8bcaec64df4bf1538f5fc5036bf9201a5493d4171ae` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `4ecbd73f5b007e7e26399eb9ab301301626f18a65816380a8f5aa7cdea31d584` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `7e8f221c5ed1aee57af08eeb0a2e8b1c5f650b37ac88898670f757acb7e6f5e3` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `fa181dc9ff3d21dc50932162dc40a361c5d105966f73070ab1cc1c026d0268a8` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `95172d9c9de837544f8cb1796784aa6aa2fff90954b1702567dd921aaaab7854` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `7bd7954cce265ec2d4a16a24b814ac4cd8f2bb5be0a665ad77044cc74baf47d9` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `4f42cb54e6c3976c607014444666130b7c43a5f19c17af4032081efd68de805c` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `7df02aadacae2b7ff336c7fbdb114da58cd164a764a8544b2ee51b45e1f05643` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `0030f77cd39a3b99375b75025b50cd15d0cc4ff4e72d6e359b1c532a402bd426` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `6c082c5073edbae15f5028306e8e60f1f858cd1536547278abafa628106e1de2` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `9531a4fc12245d4e1d0fbfa1b9c4992e27d34c8de0937c497c63dc8e268b48a4` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `49ab4e85a25e2169dde0487c97bde82280df5b3b1c8fc906be4c8ef5c25a387a` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `1485717c1aed524dee4ed5f55758911c1380d831f7f66ba75636cfb35edd70e9` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `e101b68ae0a3d0d96cff7705feae7de3a8c01e3194254fe8aff09181f396b3c1` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `8c46bdd0b2e501f29b1cd77f07979e303e944937a1fb17b8ed60ce6c77213b51` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `76542f7ce953bf9a3ac30d666ef5da6c6a63a41c0461b12423f4dc2bdcc6d20e` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `7ab657e5c5d37e10f0a3ce21cb44e129340439a36e013aaf46048ba20236974e` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `c122650409889377bea1c57320f166820367dd3a6bde3623b72eb9e7c1207c69` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `dbdfe9a88bc827395159c0b3ce199eb4fdc2df48908357a1e5ad420c54b3e772` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `d98b21480052f400c050501fbe351ff3aeda6b58260189e48c53405560b34a7d` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `0617942cba998f28b680ca09591fcc27fff1e7112e31842b89c5fd010815d417` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `eca911a5cc4cab1c9119b398272222cd2a13a5a427c571aa465800f6f705c398` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `c60d26c1d449d9efbd20f59a232634d6e1f03596386385f183c14818143d3d29` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `e97041cdfbdb3479759d6e5b16d4ec4c1bae85155915f936d818d5345ce66f5d` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `7ab569c97a5a3073aaf358c0ca016a1e1c8d16985b04978cf6284dcbca647413` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `73275e8f3bf755631f4743f3618c964489049d0a2cf49bef6de590f4ee3e942f` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `84a519b68d48d45f740748c480d95a90dd7dcb7392c4d963dbd6cf7458d591e9` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `144c6ff5df045633da04f64f1305b7fd7be68b22f00c0ab020ef62c444b9c21b` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `66cd9f8de91da00d0cdcdf05d7fa07fd63c5424bf5659f458f2c1bcae89ebbc4` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `3b7f6f9ee67dddc4c7204c689a3809b3316fe70d8d7375e182222d856b1c434d` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `b434c53a7fcc8e0238e3c7d82cc0972eb66a4f82b4157c18001ebac2dfd90554` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `d7fa2b374769454cfa42621daf512f8b4cd380c36a06ea724b658383acc40247` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `9999c4b6a4eced8f7d3740f2ede605852b61c1a510e484198c783a4da32cb57a` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `616df8400874aff1a9f138b942e39a60e0dbff936fe2fac518e8e90c08f90100` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `c344d77f2b7d363504742d091e514b54779c20b3d3dcb8f6297677b84bb27ae7` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `2be4e5bc368ca6c5298440d8db0bb9dcaedd66ae05690b34cf2c2533f817264c` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `743dc49693238f6f6b6892cfee94c792aff265301f917b7311e31ea4aa04e3af` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `e41e5ef120a9c8c15dc3a8ecd3d92375fcdf1a764032d2a642484db679d7ba6f` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `570b66c56290cfaf13fb8bd8077c6d285a0e2d64dcedb6a53f019b313ca5112d` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `61c94e3625ab930384132f795812f6eada0ee267f2db067e4d8e7fde0a21b23a` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `20839b6eff5598f82da86865de71b3d5f54f324ae4d26d48a890018c73b6df75` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `3b7484398ec967ca9cbfba98bf9732ea9d8da1284ec1b8ed2ba2bda11cdf8e64` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `869bb43708a58f1f99da9563cb39f2a2128fa1e0a051030b7b19d86b95332b74` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `544ac3aaf6852a20cb62a61ca999fb618e5fbb9bcaccb0f837d724f7319b5921` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `88b17f32837b405919945692918c7b43cc2e3733b740987cac923cd23c86ec12` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `f998581100779d10482fcf4efa77be7b28c0e2c033b288e8419000c2af6112fc` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `1cb1895ec91b7a1e9b067c3ed209c19e5768eefb8c2dc188644dea275bfdd816` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `a5748a423bc58b874fe345a0bd78b501928e8610389887d5026fa1851a25713d` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `5c990fd4baf8de6744a18a713f17cbddd89e7eb52fa5d1d616265e6c2e77f986` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `b832fb3b6907a3b2ed3d0e010a9d7275aac6e1fabd1ac415de13ea0194c65113` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `78c8c5426d0c89a2d578dde487ca11892106799a03fc58dfa21ac6c27e130337` |
