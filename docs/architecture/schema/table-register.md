# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 78 строк отмечены как реализованная схема хранения; migration = `20261231085617_InventoryReceiptJournal`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 244 | 71 | 46 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 11 | 143 | 29 | 27 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `8943912c157e0b56a2619c23d4da946adfa43fc014264a1bff897fd01e71af48` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `7222bc189d00dcfcf14c3a75700fa051326cde6b0faae16640ecaaa64fc415d0` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `3759b50660fc73a332df476504dae408fc501cdd34aeb7bbf1dab2bb7f4ce47a` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `5b319ed77a24a0c5aa129b3b4e3806eaf98efd0a2132820c78e98b905e168b9c` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `9d4638cfb180c839a2c09c80817758d7ec266da4793b6732e7c8409067c6b15b` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `de84be7fd28f61c954bb7ccdc33c20adab33dcaa2e6f859bfdb4622b37b6ef19` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `4ad1fff1b430dcb78a706db0428db0f0e95637df93395610ce22ed62ebec3c49` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `3bc5ab4bcf11e1d30e797704875b070d7db665662c19c5f04ec6b74cfef353d7` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `a9782d0eda12974ee9ba20172848599ac19418f2dd1d13858f8bd81c8f25f18e` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `9ad760ab7da204edd0afafb062cd18f0287f281074549c7bcdb2573a4d01c69a` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `61ae1b817b6471808a53ce594b4c8ad4eb45dd8a65afcb93c752eaa45db89c60` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `844fd1117e07d3f3126065135c0f25de5cee872c86d21323d63936dc2b6764e9` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `66a30c3a5aa7587c5fadc23b9842eae43783ca80bf2d30c7f6cc0bfecc66ccb1` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `f43afdd17cdda5f9cb578b923fda8738f39c9c297c033fb2fd827c0ac5d8091d` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `5657fb1bb6d7d2ee04d53b346c8c9fa3af4b25eecacd8df6d5395cc1f75b3935` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `361d9552a5c60c1ac81a579f57aa7b070674a5501c627584d4a8c31af6a29217` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `afe8ca2cc6f50c4f2332fba3a0bdb689b89b50834e7d746d320f5e06432042c1` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `0c9980ae5ef677df69531975fe127c1707118ca61e7229893f117d3d3f474da4` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `4e74a70b1138cd19461b9b3bf237e037f96130854f42a14f52d434057ac51186` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `f6d8c16444dd87df0757eea5d51612c33e5dfe983835aa2f1165f817d8f5d463` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `d96492f2341fdf4c2979e984fec417202202ba6c4253468ec082428d5c4f1e5c` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `587b22c74d5268feb31221e67c658d4ce989f7e6793babd803c99e4f84fc4576` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `51adf287ccc73e713b03f39454bb8bc8c63f0fc679e69f2247355072f049b9c4` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `cbd61893c151a781915db9a5845804102fb75aa426178ceeb0e06c1d7da68e33` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `1d6b655ad28f419b23d03b9df8e7828634607c59cc34531cef6496a87a6f2a98` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `e42276941810e0fce0d462dbac552e5ab9f32ab773a2bc5166102d5c284c04b2` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `97ba11342dee57be9e388a7b3765217d5fb76339bd204cc3c12cf0013550128b` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `3092e6c86bb41e7b4a844aff983b1aba967ce967c920f99088870f955c5903a1` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `65a64869569a14e2398dc44312fedd948225e5426f6a754411b8c5c70f4d2fbb` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `5534607be74b743947357fc55690bb3143b51557daa0529a4451d17ff8a5ccbc` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `3cf8c7f8aeec9ab1f82384cd553bd761f00d80c1960fa790e94b4305e6a2d781` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `a2ea316b4b9b791cf3206d6f620725d00b625c0f8573b5d6fcdca8ffb4921214` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `d405b5102058dadb64acc5bec2050ca48573edf6ffd60612379c379d9c578288` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `e5eda32a621f93ee483beea7c44e61218e090d296729c0f858b72f55b5edd185` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `f5bbb7a9c074eaa0fdc4dbafeeeb926a8856043707fe237b6a8de42100f44f73` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `2c406c537ac10c9c92fea99eb82bdca6f8456130a9ed33287c376cf32735c596` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `f2de1524f1ca7ed6e67d19d8725854152b0079adf051a170446f64b056695c59` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `57c75f06cd4b6431c1e521f08927376cdfcfb28969a21d23eb13d2af820e54c4` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `d69e05745d75c96dbb0c0b2b4538a750b60295e29b79a7383cf6fcb571bd9d6a` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `996c652dbc4ebbd43f4a764fcda95b1ca39d028de8c66ac69821c44bc570cff2` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `59c1ff0466845e68400b9fbf82b7f87cd9ad6f3f7bb4b7df8fed445fc9674f7b` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `ddc162b568c1ccf6f482ddc1943035ac4615856fdf0ef6ab0ef0237780ac7310` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `a80ef162bd8438a66945e5cca17a6570f78deb40fd908fe04b074e1ec1509416` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `04b0d738efe10066641842f6072564990eae2c641240edfb84f48d00e7bef556` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `a731f260b00c99dcbc3387dfc8a8c0ac45457a3c9f2ba7db867673b65890e1bb` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `6492674cbabc3d7fef6ce38801dd500ed7efe34808a9a7aa9f61b62eecd78e0d` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `010a8100d8fc7c9a1884865ecb146de227d02ec8cf2982649fc4b8abf28ba16f` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `cd0e43b64a5dd4fc6da5f512cb65d26d99df6dcddd602cdf5e83db6080a277a6` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `03a8f9cf4de3115eec389e555a8fee3fac38b94d209477cb9b7805ad5d91200f` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `97201eb4583887a65b32a4126f27814032134f03a175b40a6fc6b8e10e9c5adb` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `c203961161ed16742805b27530ac333a08b291ca1863658c708735ed09b24b56` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `16a5ca9b7647c947fe413ec52d541c757e1a6bb313c8d81756bd6b2f854ede9b` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `c81d07c07142c931844fb21d9aa358c0ddc6c208f9ab9799ce3a0a4c96bee434` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `37c12d47df6063ba1c5541d0536719967a648d729c393430b337b0b8f8ce92b2` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `cd02923d4fa298108412d67a36b3353beb8dd1ae30f4947f41496d220207d6aa` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `60ab239eb0fd324069eca9846248c434bfc5022ea70f53e4007f5e6dd1dbe15c` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `34864d00ff9a346c68d0104623a65dacb423e89512a0db07111ab93f9c2387c4` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `a4f801153ae099d27b48120c5056a075d30bd0387ecdde6d24ce3a1845c77ad5` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `dd2d1e42643c665ccdf53754d541ee6e75e5ef0b0ff0f38f5d33c8e018936f96` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `55abe5604feb903abcfa0b2b38826cdb3efe17bd7d6ff987ba6d1caf5e525193` |
| `telegram_reply_outbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_reply_outbox) | Первый выпуск | `317338330477da10fe9e426419034064ba430d23849e0cfc29386d81ebf551bf` |
| `ai_quota_reservation` | [Telegram, диалоги и уведомления](modules/07-communication.md#ai_quota_reservation) | Первый выпуск | `e2cec8554dc3d1e15e5e88364f79419b05f0cb02ad86e70ef292c63d8a15aacd` |
| `inventory_receipt_journal` | [Telegram, диалоги и уведомления](modules/07-communication.md#inventory_receipt_journal) | Первый выпуск | `c3269838ac127f7ecc7301a8ad3a8fdccc57c279284adb052e5260b7a1b65b9a` |
| `inventory_receipt_journal_update` | [Telegram, диалоги и уведомления](modules/07-communication.md#inventory_receipt_journal_update) | Первый выпуск | `0df2ef385d94b03969184dc8507c96e837e2e29c027a48926fc38eefbc10c09b` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `77c562f2f6fee6ab417add4b180b266a61034d8f84d4bd07e6f744f246dec218` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `57c2fe04fd1796bdebb01d52c3de477e72d6ab5e0bd73e01ee6dfe51254421a9` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `441e440458dada097a93539d06df5619dcdbb202b1a84100064cf4657668c256` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `2218a608e08bf5eb982d45596050513f639a0aecced284863e88beff3a34041a` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `1cf30ec8c9dd4e59862d39b126bea5d581da3503a5393abfc27332a381b09410` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `6126c9311cc5e8e353c2398b86f1f0c2a4c252e2f6558cd171aea2ceb4761be6` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `9cd470f07a413948c369932c802558230b00140ae84d4a6fd3c3bf130cec77f9` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `576f7e5bb3527b9cf88dc66e8f4c27152f47a430004bbf5061019cdc1c5d1670` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `4203867c13ba57c2c5dc072e6e2c4a741db897be222e00a5c01cc6e6d924e9a4` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `887c499389d7278d1fbe2dbe6b5dfbdfa967663d3b0fdaa60d1674ada2fc6f3d` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `e5a8f10bbefaf0dc2fb907d0dfc00bdd3852e353b1a065b7988f21ed3eb88c3d` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `d5190183024f4083014d8440db06294e0aa00474596f426779c2f407b0da6bf8` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `d37f04bd51b5e133dcf777829ba4102a47e13c2b02090e95c3b904e3bd63a5fa` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `2cdd110cdb4bdfe6afe1180a21a7ff1a9535e15792911d2c744f0939ad9a2598` |
