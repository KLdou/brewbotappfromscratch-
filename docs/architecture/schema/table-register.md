# Реестр предложенных таблиц

Сгенерировано из catalog.py. Все строки: **Предложено**; migration = NULL; catalog verification = false.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 11 | 119 | 27 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 67 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 234 | 66 | 44 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 7 | 98 | 24 | 24 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `afbc46485001b5bdea400c0e619f1d97ffa0893c434bff0b3176c42b8519f54a` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `6858b9187788c7049a58a967325226bd49b1cdf5e4edde157f440544e08c10ed` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `e3ab1a8ee6fcb7687a77cdb8fbe5dad377d78122e4ea194eebe9b70ff1365f26` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `1eb15b56667df2b3945bbb2acb906cf7ce9f9e394c1e7d94ee2d716e09d657c5` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `5012d599ea4d733afdf24902ffb8900aecdb632c56ecf39a43cad7c140b40937` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `9f42b1765ea6b300bce39f1d672739fa52f75f8dc695677971641e978422cbdc` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `8e4cc6580ccb127458e1c1e10bc0d567fd5bf7da8ce0b250f1c2ed9a98c3862f` |
| `operation_confirmation` | [Identity, доступ и операции](modules/01-identity.md#operation_confirmation) | Первый выпуск | `bb5b23ba759047370aa7838433c18189648260d0454946cb02c3251c683cdd28` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `58db8420deee757ee71ab49e3216c766653d8d4706dc1d384e6b0c890a29c665` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `47db64a1cb04ffd5ada5b3c200f6bb87ec0c498803399ba60ed3b2eb82587385` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `94c3c7d724d090fc028af258cf1147a0c090967cee9c726b40e02f1394b9b602` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `bed86d4cb80765db743c504139f7900c1eeb9328b8a1def76be31d12e3099327` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `f9a15af67ad553c04a9369ccee4518db4cad7892e8f4b9e7978b7ce9c44d9750` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `c4df257e323331f9213f45e4f783e746bb378b0338f1fcc8a5b9c498bcee542a` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `06aadcbd38ee3438327c49c5c1a41df6f6e6dc80e5ac7a124aa883a76247b54e` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `9cb18e329605aea6ad1eaf503fdb2f1706a336034a06707ed5cd181245b62c97` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `9265c3659840384597b42b0767cab9e4e2bd3458d3bb8903f7d5fee6c1641fb9` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `7bb358ce0c02c00e6c53a7eea11d3dbc14bb9350fb31e1432228d1ed7b936c21` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `4e197e4c64b62d012eca59e32d0cd60094e43ea80f9187606e1969ef7a90fc99` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `c1ff883a2aed934fce2875254e05bd2e9fed3211da26f9f8d7daf16974a20b06` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `803ddf73051cdef45950247ea662b8a8015f6803f92dd09ac5af345587325210` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `dfd036931a30442b364e469c98a04e9f2d9380eccb6fc28dadbf8bd57c1d6a13` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `cd701c0f647efeced5635c7594929295876ea795d3f72f7d1f32fd4df1a58c2c` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `5c5153f40ef13c903c3fd8748aa88eed891f8fc5139046c732a6ce2e26056b1a` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `22aaaec6c2f02a22ec3beb82a1c272f2d94cdb9c390ff413ae15d59ae982f5a8` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `60fbb75300bc3fc25b3689379e0984ea651948c8e896071450f23691e9217ccd` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `8f0904cafe173b98628d9b77487e125f35e968c6f86e4889844f2654f0f1a361` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `a086210b23b39ff3a43f4c5b5d7a6040494ac799f57ea481ce1a8f721f35629e` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `1d71594cf99c170b1ba9559a7d90d3e02ae370c1ebb4c41c3b567b56f4446661` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `6ed216b47bc25015c05616ee72f718786d9ffd95794f976299e103fb1cd05451` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `99307eb02a8d999c65c2163746e8550d087c7556585887cf19f11f6b333c6bc3` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `2d32509fd54b385ccb3c2afd00dc6ef06910c400296ee6bbd23164fb825c4d81` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `73d68d2f91e6ae1e345e815765ff54c3cfa31c401af26a937bb43108b816f0d5` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `b81d2da0855a29e74afbf75ca2b3bb7bd0730e628bdd63db645718142d8ce81e` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `f342e51ca1cf1d3e5d80dc080f9d8c837e072d4d0dbbd934fb9cd44af4fd4d01` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `c5fa50b88d3420f485329206efc00ad0ea62efe19a7ad3fade65f496f17884fb` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `51e312d79e1acaf918da356a56732fb393bfc0eaf54cf6c0ffda3c36fb605af5` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `59842ab15490e213ced12f3edf375a8d37a1ced46c2d8df7ae20b68722e68f79` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `4f805c599c32bcb29d6609fb1c6cf7408c32bd8774ebd87fef17a34d991bd7d6` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `76eba38f6afaf49ea7a794e3c369c77bfc069f427388de468fe200fe33f34f42` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `e3c6d91d49f09117f9f80ac706b3b60590731f0ef706b3cfb4746e6c28be7ca2` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `2340dceb3d0707a0ca61e574fc19677fe6cff9f0e505c51d1c4d1d8141d3bf42` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `4b818649243bbdb882d818e9fd1ba62499271d8b57de4336e3363019d8faefeb` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `039f1c0fad8000246ef6ac4795e952274c5331b33bfdee11de6f19df1eb3a70a` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `0b9989d6811f2efd04e23820d464832b6e4d668ae9b08401519c8b6bf7757792` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `59c42689aa63dc6c9c026165fdf277453653a17ea8fa0c21f43c94a83fc53a54` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `449f40c0bdee6b7f22371a43887db25c6f39b0ef973d01bc6f3fb58c5ca162e5` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `eca6dddd2e1ab6d55f0fbab57ed301db5b21577289aa656e5d797fc459c29efd` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `0c62ceb1fd4e6118ba1e725baea57b81701a71131562940588019283b51d2814` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `f9293d75fd5f4318766deb4d275cc99a2380c81afaece0141ec92bdf8e98fb6d` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `55f3013663372c54a4f4538aadb7a09c0231d6a0214908e9e5c4b2578da6e075` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `5678ae515ba410391ad0f5086f8ebca5585613756b51b928c9a69a7335b26a81` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `bdc18711c25c6a732423d373d764c661b8a985004835bc97d1ee182df2179dec` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `540a2e32c4eec43c6a58c8a40485f44283ec217c5505d45796f839b662a836a4` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `5a7790ea81f8976419c5b9a0da652b815c2134588f26282c1531797c230286d1` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `847fe5bec7932fa38ea04a1191316722d689fde41ad618669a0dca510810bcbe` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `b522bb48bc4b587d933672f8ddc89a1750a7386739bdb49ec98f007df7388bfc` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `337617046f50707e0e0eed1e0ed1e035439ada9187481871bac97978f90c52a1` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `b9412fc6f24254489f7fa9fb2ee2deade8e698445b2d103ea34961d2f0efea70` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `aeeba8299b14ff8cb13b34fda3423a9f858b4ac5aa25ea13bc4ee674ef764e09` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `00da23251aceeb0dd015152dd025805420dc70dd57161ba73fe4677fe2b4a51d` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `ed80fc008e9a58690fd922af5149cead9573b53d696a6f496561adaeac1bbc78` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `0e3cacf29381f2e68ac4c9c7b241c3b6f20f0251cd2541e5b84e6eb25b7b0d03` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `695473182c30436a9dd8172720336dc4124049d2938774a5e796f0e644178f40` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `a4a2d198e4f3e6b203286b8f7b05b9bedf26af0d0296033ec0cf2da1ddb70e5e` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `adb402af05c4a750d653641f05165ddbc0244cdd03bccdbcce12c9513d353136` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `a853c01f839d2afb31b6908fdf67bccdca252feebfc711af2d2acc0a368ccbc7` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `0339b20359b0c9eece434e6177164cde5a5baa89e985066bbe82cac5402cd561` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `f75c0db4a7d9c7f7a1fe80f5e98c60bf47e4b859e2395c073d231700da9357ae` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `389792cd2ad209b00d413538034e57c25e4e7e1e6ef0761ee0f7ebd79d13eaff` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `248ccfbac79ad497644423f2be1de7fd5e361a468c8c470c40e58901ba444a97` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `efb7c1d2f273534a94536d6333494ace82e1efbf439551a930775ed24f1fd7d4` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `e55e3c1cb3fcdd27e0699439b98e56e517d4f189555dfeb32f3ded882dfd8c51` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `f629f4a31a4c0e478e7f15871483275046301802f6f69304967fbaf8f6c859dc` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `a1ce587b9915c1372ca0a7eb963b93d20c0f6b1091f441a306df8b990c25413b` |
