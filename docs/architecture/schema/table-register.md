# Реестр проверенной схемы хранения

Сгенерировано из catalog.py. Все 75 строк отмечены как реализованная схема хранения; migration = `20261230194522_TelegramReplyOutbox`; live catalog verification = true. Статус не означает готовность бизнес-функций.

| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |
| --- | ---: | ---: | ---: | ---: | --- |
| [Identity, доступ и операции](modules/01-identity.md) | 10 | 115 | 25 | 15 | [SVG](svg/01-identity.svg) |
| [Глобальные справочники и расчётные допущения](modules/02-dictionary.md) | 6 | 86 | 7 | 7 | [SVG](svg/02-dictionary.svg) |
| [Оборудование, приборы и исходная вода](modules/03-equipment-water.md) | 5 | 69 | 11 | 5 | [SVG](svg/03-equipment-water.svg) |
| [Рецепты, снимки и планы](modules/04-recipes-plans.md) | 11 | 230 | 50 | 29 | [SVG](svg/04-recipes-plans.svg) |
| [Упаковки, складской журнал и резервы](modules/05-inventory.md) | 7 | 93 | 26 | 19 | [SVG](svg/05-inventory.svg) |
| [Фактическая варка, измерения и расчёты](modules/06-brewing.md) | 15 | 244 | 71 | 46 | [SVG](svg/06-brewing.svg) |
| [Telegram, диалоги и уведомления](modules/07-communication.md) | 8 | 110 | 26 | 25 | [SVG](svg/07-communication.svg) |
| [Магазины и покупки: последующий этап](modules/08-stores.md) | 6 | 98 | 10 | 11 | [SVG](svg/08-stores.svg) |
| [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md) | 7 | 73 | 15 | 9 | [SVG](svg/09-knowledge-sharing.svg) |

| Таблица | Модуль / словарь | Этап | SHA-256 описания |
| --- | --- | --- | --- |
| `app_user` | [Identity, доступ и операции](modules/01-identity.md#app_user) | Первый выпуск | `1cbd29198605b5eb28de425077d24a6c5323c8c173ae61fd3813702127589b2a` |
| `user_identity` | [Identity, доступ и операции](modules/01-identity.md#user_identity) | Первый выпуск | `af6e24b0c0104ca81fcb0e4e5a9875d69370b1d523aae4205e2e7e8673507b57` |
| `telegram_access` | [Identity, доступ и операции](modules/01-identity.md#telegram_access) | Первый выпуск | `61661525646a16f7557a635d9976a7f053f61a6567edd9a19291d3578463f68a` |
| `api_session` | [Identity, доступ и операции](modules/01-identity.md#api_session) | Первый выпуск | `e3e9e052da4d34f05b4256b380cc61f5bc6e51758fae626164dfc0a63ff9ab86` |
| `user_settings` | [Identity, доступ и операции](modules/01-identity.md#user_settings) | Первый выпуск | `04a698c63e75711d1964922bdb6a2357c29948afbab774e79718eca3924f260a` |
| `domain_operation` | [Identity, доступ и операции](modules/01-identity.md#domain_operation) | Первый выпуск | `8ad792b9b854bf48c8edbd03d0805ca592829bdd65247264f935e3c512d04fc2` |
| `operation_expectation` | [Identity, доступ и операции](modules/01-identity.md#operation_expectation) | Первый выпуск | `4a8915583742a7ea21947d3321f8eda835e30af5add791af10465f4dfd96b46c` |
| `operation_stock_line` | [Identity, доступ и операции](modules/01-identity.md#operation_stock_line) | Первый выпуск | `7f1f80d456be2ebdd4aaeb78e8e982eb7f8de04cfdc941c5a64065aa12b53311` |
| `operation_plan_impact` | [Identity, доступ и операции](modules/01-identity.md#operation_plan_impact) | Первый выпуск | `77292c022deaea184c1409eb00095acbab75b9e62ff252dfe1778e0456bca2c3` |
| `domain_audit` | [Identity, доступ и операции](modules/01-identity.md#domain_audit) | Первый выпуск | `dcfebe47411b1130529362c8a14e2f4af68a93a2a78a0540d10b417ad013c973` |
| `canonical_ingredient` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient) | Первый выпуск | `569af88ebe4695815a4ee782a3cbeeee64bc6fca6419d9fc40bbf1f720cbab0e` |
| `ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_tag) | Первый выпуск | `64cfba9fae84583d1e7395eaeb4911c2ce6bbbb996322f3b6415da303d2cdd37` |
| `canonical_ingredient_tag` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#canonical_ingredient_tag) | Первый выпуск | `7c0af27ed9bac8e18ac10c4c31cb48f25ab26e58dcaacefef70260f9b2ef2fdd` |
| `beer_style` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#beer_style) | Первый выпуск | `050b6df2c41bd0aaa23b5f43ce49a1dc466769deeb0212ad0bac969090630fbb` |
| `ingredient_reference` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#ingredient_reference) | Первый выпуск | `2b66ec5bd4ee8f431f7918410ad9e1f0f81507fc66ce3c1f056a9b65b5190d2e` |
| `calculation_policy` | [Глобальные справочники и расчётные допущения](modules/02-dictionary.md#calculation_policy) | Первый выпуск | `c9cfb494e59020f873aa778b825a13b1c812d1ac5bdef43b1c37e7542c865528` |
| `equipment` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment) | Первый выпуск | `121a323986e11c51d2b9b2d506fba18ed5c5399624f4c0805f0c8cc0799566ca` |
| `equipment_power` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_power) | Первый выпуск | `682df4ca8c23161fc3a94b28867ab4ca6db468cff1ae561c2a3925c0454526d8` |
| `equipment_performance` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#equipment_performance) | После базового цикла | `9d6885ec3a847d95cfb84eaf9c82d3fe60c57e14a15861fa5cc757d45f866e70` |
| `measurement_device` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#measurement_device) | Первый выпуск | `0a35e1a870c4f75800deb03c3e5568d190186c785d042d411afddb86dfeb946f` |
| `water_profile` | [Оборудование, приборы и исходная вода](modules/03-equipment-water.md#water_profile) | Первый выпуск | `e06db236e4e7624e5cdb2f819c5887dabc4ff9caaee379eb0bd4f171fd41a2ca` |
| `recipe` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe) | Первый выпуск | `203be17e4f38be19c83eb3d708d912a031516e4657855e2dff57df03f3cae44e` |
| `recipe_version` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_version) | Первый выпуск | `9f8f46a20bf4fce27b1a1b58a8f3467139d2cbe72e2bf01a100bf8028e8d574c` |
| `recipe_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_ingredient) | Первый выпуск | `31d6c9490365bf44f84f72d7df57d667cd91686d5aefd1109458f696638c75cd` |
| `recipe_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#recipe_step) | Первый выпуск | `a3cad33921e91f9689b4db09595d9fe48bacf56538add125640e3d32e9d5a980` |
| `brew_plan` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan) | Первый выпуск | `ffc6ad666560ee0c3e369e597d44cad97e36c47dc30bf77ea14081e7aeacb942` |
| `brew_plan_ingredient` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_ingredient) | Первый выпуск | `300241f0aa6c6d2d53aa27d9f334d226c077ad7a101719bd2c7948ddae3f0b4b` |
| `brew_plan_step` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_step) | Первый выпуск | `9c85b6b126035af34a05ae97802e4e79fcacd845366465acc9863a1a36947550` |
| `brew_plan_equipment` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_equipment) | Первый выпуск | `2470b684d742bdf557b7ae00a6230585d667bc12fc6ea55b28bc659c88973c35` |
| `brew_plan_water` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water) | Первый выпуск | `61a839df89e6637e3bfd392afcab4992b6b7ec22c07b14b50292314e4207b270` |
| `brew_plan_water_addition` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_water_addition) | Первый выпуск | `c13778f88a1638bda41e7713184b174ffd569b9f09ee66311ee3f9c38cd1c69f` |
| `inventory_item` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_item) | Первый выпуск | `ccd6059b6df4aba77e3957941eaef420ef6693abe15dd2effc737ea5a1303fb6` |
| `inventory_valuation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_valuation) | Первый выпуск | `37feab142a2835161a0e3e9a1161befb91f4563b025f8bb59f2b5dacc9647021` |
| `inventory_transaction` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_transaction) | Первый выпуск | `f913eaaa52d66032119604b2f7f0fdbe8046dc2302e6db3d32e2034a68f8a342` |
| `inventory_reservation` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_reservation) | Первый выпуск | `384c47e33d791a8fa7780e7b90b200cd3a3adc39760bc159885dd5194534e1ef` |
| `reservation_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#reservation_event) | Первый выпуск | `0dfcf817aa2721d4f3bc0178bb9fb6f1d2752ab4823a2a6599d5c9d2b0d1bf76` |
| `inventory_mapping_event` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#inventory_mapping_event) | Первый выпуск | `0151237b9d73252cf61123185e4c00d3b0a306246de6bf3942f23409fde3ca22` |
| `ingredient_stock_policy` | [Упаковки, складской журнал и резервы](modules/05-inventory.md#ingredient_stock_policy) | Первый выпуск | `6fc879a74d2bccee45708ee31ac3c99ae23cd13181922c3d714f94a3a7dc05b4` |
| `brew_session` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session) | Первый выпуск | `1c26c708d7b2e47593e03893e975a0f158090b8c42506a25df7e838f24b7d110` |
| `brew_session_step` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_session_step) | Первый выпуск | `43a9e273425237a455d58752992f025ef4e663b787ff853b08232b48cf223827` |
| `brew_ingredient_usage` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_ingredient_usage) | Первый выпуск | `1b2f338b4a6853e5ee2b2c08103c61263fad52595ab02bc160928ef8bb98e8e9` |
| `brew_usage_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_usage_revision) | Первый выпуск | `31543bd42130ff184f6f85268c0b7034bab0397b7073fe86acdc8e959dc88361` |
| `usage_ledger_allocation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#usage_ledger_allocation) | Первый выпуск | `1456c8205c325285250006531d36801aecb9e283f6b996902c1f00015b1366bf` |
| `brew_measurement` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement) | Первый выпуск | `f4406cff6abd644a4ce0fb799830793e8ca53298fdb15a460cb173f0ac442a63` |
| `measurement_revision` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_revision) | Первый выпуск | `c27658339a24f1d8aed900e1fef7e411264a7ddcc77c2aa14b2f8915bbea4e4c` |
| `measurement_correction` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#measurement_correction) | Первый выпуск | `3652bc688fa544ca086414e136c4304d779dba7f25fea5d0a7473f42ab3d719a` |
| `brew_measurement_selection` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_measurement_selection) | Первый выпуск | `e4db5afb43618612319a30a3b832222674a4482bf9caaf152baedba36f4bf0ec` |
| `brew_calculation` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_calculation) | Первый выпуск | `a1586f794987dfdc057e306895567b74f1102bb3733ef2b5d9f8991cef4691d9` |
| `calculation_usage_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_usage_input) | Первый выпуск | `43fec75397033bd75e29b968e6e20cf39aab6aea6e3070045796c6cbd94359bf` |
| `calculation_measurement_input` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#calculation_measurement_input) | Первый выпуск | `b922bea34757c0a40e66cda29506a4e7d4dd230cae9cd4489c58e833096ddd07` |
| `brew_event` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_event) | Первый выпуск | `1f963c5c56f460812604bd6a7ca7a156230cdeba2d1665927064fe4a3d2a72b6` |
| `brew_equipment_use` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#brew_equipment_use) | Первый выпуск | `4b41ac677e48e55ec73553e791c50a813483ca1aca8e091d17878e29c4a65c2d` |
| `packaging_entry` | [Фактическая варка, измерения и расчёты](modules/06-brewing.md#packaging_entry) | Позже | `ac7171088bf89e6c3cd18ef58b2eb8d39348cd040dc18a13e981615abbe7178f` |
| `telegram_inbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_inbox) | Первый выпуск | `ce44ce28e0560eb6b0dec860d267e23e115f7616c94f1d097e87244bdcc8d778` |
| `conversation` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation) | Первый выпуск | `c983909d410a04b0cfc85b378b538a4e4f117ab248306a059470709d838f445a` |
| `conversation_message` | [Telegram, диалоги и уведомления](modules/07-communication.md#conversation_message) | Первый выпуск | `23442ce3a22a383f81f6e0cc0981032bc6116a14279ce8bf9cc647376bef23bb` |
| `tool_execution` | [Telegram, диалоги и уведомления](modules/07-communication.md#tool_execution) | Первый выпуск | `1b31af22abc2f3ce853ed84d6e85f77ab5fc0d6cbdee981f2a65ce84deab14f7` |
| `notification` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification) | Первый выпуск | `8b496b89f06c94ba5db3143edc33d934f3a831a21832883c90dd325127f301f4` |
| `notification_delivery` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery) | Первый выпуск | `617aa0de36a23d2d0af79200c7f7e08bf8518ccc0bc831e9fca037a79d1c559f` |
| `notification_delivery_item` | [Telegram, диалоги и уведомления](modules/07-communication.md#notification_delivery_item) | Первый выпуск | `fe4133ce3e272ec00d3c6dda3f41598d0dde5a962d973403b801fcb8734e9bf5` |
| `telegram_reply_outbox` | [Telegram, диалоги и уведомления](modules/07-communication.md#telegram_reply_outbox) | Первый выпуск | `506a946801ae53c6e803f8f5ef3ca04130aeb61ebbb4bf5781d7660cb31dc1a0` |
| `store` | [Магазины и покупки: последующий этап](modules/08-stores.md#store) | Первый выпуск: только модель; парсеры позже | `77d9cea91735ac30500707bc4ec8ec9ae5d5e99740cb724ceea73a45eadf5a53` |
| `store_offer` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer) | Первый выпуск: только модель; парсеры позже | `6d437c3bab04927b90e01ee9e7d4bf1ef65e289c13a56ec3614eaeb61a333409` |
| `store_offer_history` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_offer_history) | Первый выпуск: только модель; парсеры позже | `2687402cb00941262dd8cdbe109755b2713ebda09a4e62c76194f2686488ce1c` |
| `store_delivery_rule` | [Магазины и покупки: последующий этап](modules/08-stores.md#store_delivery_rule) | Позже: магазины/покупки | `78f6e5cd10904ecc2afae78f109d71104293243b4a49abd2fdf35e4aeef71929` |
| `shopping_list` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list) | Позже: магазины/покупки | `6d55745e8677bf31e646d1dffd39c9092f993724776a0084679d8bcc5cfc0be3` |
| `shopping_list_item` | [Магазины и покупки: последующий этап](modules/08-stores.md#shopping_list_item) | Позже: магазины/покупки | `25a6b4b4d39b0b38080f7fdc8b609f8e3bea7d6db138c5274db5886a987558e2` |
| `knowledge_document` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document) | Первый выпуск | `907648a03ac93165bf411e1fc773b500f645295c959e0ab762c07ba924b98f15` |
| `knowledge_document_version` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_document_version) | Первый выпуск | `597f363b02c56489a86e92d01e144ae42c40b9264109882c33daf3e7334b9989` |
| `knowledge_chunk` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#knowledge_chunk) | Позже: RAG | `551e3a525688561a0a316bdfd82b2b8f6a65e3b83acfbb44868da72fb6a7a47c` |
| `answer_source` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#answer_source) | Первый выпуск | `1a336716f3efed820d4ae390dee97c6db663213f3be6d480fb8483153a32f12e` |
| `recipe_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#recipe_share) | Позже: sharing | `b26e33d621bcda275a164f5eab41f697d13fe7b57237e9341bd5cc63fe907a07` |
| `brew_session_share` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#brew_session_share) | Позже: sharing | `0b52ce4874578b41b694381913bf636e3362178390d550bbc6c332ed9ef20f02` |
| `asset` | [Источники знаний, последующий RAG и публикация](modules/09-knowledge-sharing.md#asset) | Позже: файлы | `1e34e758f011390138fde751efc26bd429894a6ac4692720ee1365888aeb35c9` |
| `brew_plan_revision` | [Рецепты, снимки и планы](modules/04-recipes-plans.md#brew_plan_revision) | Первый выпуск | `279a1504e614fa88957c19e4d5258567d86584e1166429b8aca91d0a3f388394` |
