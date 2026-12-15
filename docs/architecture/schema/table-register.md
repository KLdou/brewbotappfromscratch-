# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 74 строки отмечены как реализованная схема хранения; migration = `20261215090725_ActualResultInputs`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 241 | 68 | 46 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 7 | 98 | 24 | 24 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `062163190d19193a7a6dceb4f8223bbbcfab365f1f11ea33e3ba9d69ffa5ae41` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `6adb6380531328fe2f98927a9caf5877cef4dea0e699190e981c4c0dfae886c8` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `aaf8eb23a03ab7896bec3fb2058c80f459cdfb21f73fb659cde137a70200dbe9` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `cddeefaec19e80c9f072d7153fb0375b44b115ad2dee526c5ddc39f9d72f713b` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `6460f69b6536dc06bbf1e1bdd9dac0b498728dd35d3b09b41d93146b9ea80086` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `003941b81f9a2e30199da052e4d8f2d76854c193dc36438cdbf278225972f665` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `78f9b26b1097141cef94dd3e033015e0735ee5cf8c01e16c191e6ae14c1a12e7` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `826dccfcafb74e0d57a22678ea16e44396ac5c5bbdf0d7834c8750f295d28082` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `06b21f9b4d181141403cab6187d8367587f74cce55177a6465cecf53c7914b4b` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `a569c8fb5da2ab235f89074c12ff524d55e397ed401119e3907fccb783deabd3` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `4fca3285dc041ae2547a0f74fce60ae701e5a3f4e04bf60b6e7f83cd7adbce48` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `20df18db253ae0076a9a0e56c2e7e31cf27e4071ca7b7ff9f294a560f31e055c` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `2356a223893902e2cbdf5ab0887fb4fae87b10e6c3825718dbf2f0a508d1e7f8` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `19becb08ab774007051fec484076fd26b0aea85ad0c95ea2f5e5316b8ba5fb68` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `edbda86e4a2d2f88b92da63cdbe74bc6621616aa66c5c0ffffec8582e27f2f93` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `f4205bfb8c1e9bbd625a713360a2fab3ad8e04f898be1cb976eb5d1a12da9cd3` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `839c9903b2a3ad72f78554566d5a93183bfbbb089d78d1f624e5754236e58445` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `2604bf6eb2673a602119b7bbd9145884fd79b85e4b0dd14ca574a7a659ea605f` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `3b70da644530dfc949d7b5f03af2240537c6181af7e6dfefc194fc98d4e9ff77` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `9db589cb0a5d4f582f2208ba8d0c5d274a0631325cdc5a51aa29841755b1385e` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `c1555779483a025112fd84635703de8cb5e202b6fa32b226cfd4d2bd79d91d86` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `fbf99dfc7afd41a54fc29700c6a70843de2c4c3497dba8c6ea400a225663d296` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `58f51ec88e9abd1f86cef115e2a1635026a9650bcd88604c8bfd8e0b917cc50d` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `2d1a847485958185729977f81eec4290292be89c5abfff605043bbe18547a185` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `147b7b76fd34830c3a4cbe8ecb45f7e7a3a11d96871aa4539995b07060ea1aec` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `01953f20535d353bdfdfa3c8594ef40c079201780c4ca2f615f539075efa61a5` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `13f2e7d60811d6973c24e5bba4209284029ff85eac33d6e66663ebaf25f9fd09` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `e3cfd89fa8098ab0b2685189657b0c2cab9ebbb3d20c552e785e033158b4918e` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `dc54b22f4aab32aece167423cf4ddb5fd0d9136985b8016c4ca9f5906c19aabd` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `2cc0c85f8790772095aeb42098cbd593301bd51081ab67087d1ba7755b3d98da` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `94b77576d2f08143a1b7827a5993c21c3bcb07580cb9608adabc5790ff981c13` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `cd3509914cd1e91710dff861bd3af68bbeb5b224e1244042b1cf5a93dffc4246` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `a97f75e0d89028224e68b2214f81087113f53ab3677a261668260f0a5ee5984a` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `91682bdaee4ae639a10c36dfc54244ed0237f41b88502ad69d83cfd41491072d` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `f13e0182acfd7d731e18260ea8d0cd5d335d1e78f483206c5050b710bbc152cb` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `beafe461420d64888e66bff6d5d6a8bf0ffb8ca00febc16b89527d1622d96ae5` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `f4149c460b77f2b60775f27c9615c5ac9351f75b7c949333880021fa94f6a4c9` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `f19fbd290e69bb6f4273b3e9c9bb7a2ef3e3b88fb5ff5fce9b5163f5a1027683` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `ff17950f68bf138301d8e543d9cfdeca5d74da534195941922f2bc82016da277` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `0eb371848b24e39e2356bcb2a888a2bdb8bdf27657631ba7e136631d985826af` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `12c2be9bd25be0c22ace8cf1adbbf46338937457d330657e43e88665af4a6105` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `a75376b8fa9ce1c5d024d4b19feccbd424f5c645c972e95e90f79560c716e2b7` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `4ebc4c945716b932b23574b3b4358ba35fb1c16eae4f5300e8ad6364370c30b9` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `72698a3c9dffeb6eeb47d92aedd7b57a3450dc15ed461e6f2c80bb12d6fd789b` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `32e827bef68b3f162dc0c822b2d5ef9f77c19de600f170ba4a48a5fea620a5c2` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `79925a9ddb20db55ed73ab0fc6b8a578f3ba7dabb366dcb7d67272909563c189` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `58004573d5e731fee70d969f517b0eefb0430f1242d1817b8e53ed0579912df1` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `7602601731b53549b11729f23f9a4951492d8e56183d71f96c981fc6c06afff7` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `d4d6ab3f1fc44312073eff63f33d89f91dffed6b32c597b3ba9846c8d9e45bcf` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `93163c18ecaf977d9946e80442af10cc5405c48755b7d76746098e33a990cdc0` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `d7bda86189502d2a5db1f3f25498060d0d7b1ed0b22c5e9b7317953165e8966b` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `424f8f9e186254e7c09bd6fa6ca133125db163d97df65bacdd459f859ed86ae4` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `d63fa03c6ee96293555abcbcad8029d8057f806c77f3d0f8060c49fc7a1400ef` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `fb6fb08316fc073c8f8556aad6c4e6953ea4b7b22147a88362185b024b866492` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `3c6d6d98d94ee13da4f159663f349317a772fc26ce9afbfb8d498f69771d3ae5` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `97a52f950f3c6bef3b746d141a35eb2c19d2d0c1badfc4316f6ad5c32a08bdef` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `d317ea6e61ab81f618fbd58dc50fbd1eca5975633f587ff01143b607ac917106` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `460eeafa75a057a75bc24ac44791afe7007268237b4f6b1b9e8fa2ee9c20b6c3` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `739939efb0e44c4afb78913fcb6475a040b4933e2103dd229494b4e24440afc2` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `e84b6107d9ba5d14f0122a0943096ad2af10d7c78858c8a5437de1b3c594a96a` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `4dcf467e90b8ca1f673dc337c2929143a149f59ba9252b8ea3b3280c72464ccc` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `df3b4cb22f616b3a1273bf3aab482e0a7cf9b010e274fd9d52edd86b5bd4f3de` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `809e1fc5306081e6d2fa93f9215830243aca292fc4e9e75e21c6ba6e2a62d07b` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `6361ff351f1d8419bd06ee3435b239b6cbad803825fa5c7abef56666e69e9bd1` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `ddac8e64cdff63f9ad9f47bc9be8c110429ab145991b77413323af05987fc99f` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `042216832b6a6ad4208b0c60e86f66b33dc818534437b0827d09a64f924258b5` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `2045dfc03eb3e0b75314cd356532f23d08254c140f7dfa1df15d1bba6f496021` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `fa092b4453d13eaec35142db963b037b81d59581f7aa9aae663cf94d7fc6663d` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `0a5ab5f5c753bfdaf530484f18309f93d78c2009e817025055386a7eaf4eff67` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `2864d9ef1d67b608d1a5a98d4e8a0343c4d49a835ca6855f4a5fb59ff7bbdd35` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `7b3e9cf152448f22af4124335dc493c27acf1af978b4f53c761945d2a1158488` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `fdb075a94db5b26332eb115ce302d3f913509dcf953c525718e179310675d43e` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `702800bda5f8f3a9eaa9aa86591bd8770d3833863c93a38cd81ad3687d90f684` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `e58deb87534e4ec32b4cffa87116c40ddc0c41a8112d3485c92184c8b316836f` |
