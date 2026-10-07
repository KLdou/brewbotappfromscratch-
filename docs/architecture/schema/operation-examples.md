# Примеры строк операций: «спиши 20 грамм магнума»

Это иллюстрации **предложенной** схемы, не строки работающей БД и не выполненные списания.
Пять таблиц операций согласованы; concrete Application command names ещё не реализованы.
В примерах AdjustInventory обозначает самостоятельное списание, RecordIngredientUsage —
запись расхода на конкретную варку. Статусы и поля соответствуют [каталогу](catalog.json).

USER1, PKG1, OP1, MSG1 и остальные короткие имена заменяют реальные UUID.
H_REQUEST/H_PREVIEW заменяют полные SHA-256 из 64 hex-символов. T0 — время записи запроса,
T1 — время commit, T_EXPIRES — конкретный срок ожидания. Общие created_at/updated_at,
id/user_id и технические поля показаны только там, где нужны для объяснения.

## A. Одна упаковка, свободного остатка достаточно

У USER1 одна подходящая открытая непросроченная упаковка Magnum PKG1:
initial_unit=g, current_amount=100, concurrency_version=7. Для примера AA=12% известна;
без AA списание тоже допустимо. Активных резервов нет. Пользователь/Telegram identity,
Canonical Magnum и исходное conversation_message MSG1 уже существуют.

Контекст примера — самостоятельное списание со склада, без привязки к варке.
Фраза сама по себе не разрешает выбрать произвольную сессию. При установленном контексте
конкретной варки применяется вариант C; при неоднозначном контексте приложение уточняет.

### domain_operation: одна строка после выполнения

| Поле | Значение |
| --- | --- |
| id / user_id | OP1 / USER1 |
| kind | AdjustInventory |
| idempotency_key | tg:brewbot:update:8801 — условный серверный ключ входящего запроса |
| request_hash | H_REQUEST |
| status | Committed |
| source_message_id | MSG1 |
| target_plan_id / target_session_id | NULL / NULL |
| candidate_recipe_version_id / candidate_measurement_revision_id / candidate_usage_revision_id | NULL / NULL / NULL |
| expires_at / committed_at | NULL / T1 |
| confirmed_preview_hash / confirmed_at | NULL / NULL |
| confirmation_source_message_id / confirmation_callback_digest | NULL / NULL |
| error_code | NULL |

Prepared → Committed. Для однозначного расхода свободного остатка отдельное подтверждение
не добавляется. Поля согласия NULL не означают ошибку и не мешают статусу Committed.

### operation_expectation: одна строка

| id | user_id | operation_id | entity_kind | entity_id | expected_version |
| --- | --- | --- | --- | --- | ---: |
| EXPECT1 | USER1 | OP1 | InventoryItem | PKG1 | 7 |

Это версия **до** изменения. После commit она остаётся 7 как основание операции.
Текущая версия упаковки уже будет 8. Отсутствие новых резервов и конкурентного изменения
общей корзины также проверяет Application под согласованными блокировками; одна версия
упаковки сама по себе не доказывает неизменность всех резервов Canonical.

### operation_stock_line: одна строка

| Поле | Значение |
| --- | --- |
| id / user_id / operation_id | LINE1 / USER1 / OP1 |
| position / inventory_item_id | 0 / PKG1 |
| amount_delta | -20 |
| existing_usage_id / requested_actual_amount | NULL / NULL |
| existing_transaction_id / associate_amount | NULL / NULL |
| ingredient_kind / alpha_acid_percent | Hop / 12 |

Остальные известные свойства берутся из выбранной упаковки; неизвестные остаются NULL.
Единица amount_delta — неизменяемая InventoryItem.initial_unit, здесь g.
Эта строка описывает подготовленное действие, а не второе складское движение.

### operation_plan_impact: ноль строк

Чужих резервов нет, поэтому фиктивная строка «влияние нулевое» не создаётся.

### domain_audit: одна строка

| id | user_id | operation_id | entity_kind | entity_id | action | details |
| --- | --- | --- | --- | --- | --- | --- |
| AUDIT1 | USER1 | OP1 | InventoryItem | PKG1 | StockDeducted | NULL |

Коды kind/entity_kind/action здесь иллюстрируют будущий закрытый набор Application;
их не придумывает LLM. Первичное количество находится в InventoryTransaction,
не в audit.details. Связь с изменением восстанавливается по operation_id и пакету.

### Что произошло вне таблиц операций

| Таблица | Результат |
| --- | --- |
| inventory_transaction | Новая TX1: user_id=USER1, inventory_item_id=PKG1, operation_id=OP1, line_number=0, kind=ManualAdjustment, amount_delta=-20, reason=«Самостоятельное списание Magnum по запросу пользователя», correction_of_id=NULL, occurred_at=NULL |
| inventory_item | У PKG1 current_amount: 100 → 80; concurrency_version: 7 → 8 |

occurred_at не выдумывается из времени сообщения: момент физического расхода не указан.
created_at фиксирует запись. Initial receipt упаковки уже существует, его не добавляем повторно.
Никаких BrewSession/Usage/UsageRevision/Allocation для самостоятельного списания не создаётся.
Итого новые строки: 1 operation + 1 expectation + 1 stock line + 0 impact + 1 audit
и 1 transaction; существующая упаковка обновлена. Запись входящего сообщения относится
к транспорту и не является дополнительным доменным списанием.

Фактические изменения, ledger, audit и статус Committed фиксируются одной транзакцией.
Повтор того же запроса возвращает OP1 и не создаёт TX2 или вторую строку расхода.
Два самостоятельных сообщения с одинаковым текстом не считаются автоматически одним запросом.

## B. Та же команда затрагивает будущий резерв

Независимый пример: PKG1 содержит 100 г; у будущего плана PLAN2 требуется и зарезервировано
90 г, fulfilled_amount=0. Свободно 10 г. Списание 20 г возможно физически, но создаст
нехватку 10 г. Используем OP2 и новое исходное сообщение MSG2.

До ответа пользователя есть operation со status=AwaitingConfirmation, expires_at=T_EXPIRES,
committed_at=NULL и всеми четырьмя confirmation-полями NULL. StockLine предлагает -20 г.
К expectation упаковки добавляются версии затронутого PLAN2 и его Reservation RES2.

| Таблица | Дополнительная подготовленная строка |
| --- | --- |
| operation_expectation | operation_id=OP2, entity_kind=BrewPlan, entity_id=PLAN2, expected_version=4 |
| operation_expectation | operation_id=OP2, entity_kind=InventoryReservation, entity_id=RES2, expected_version=3 |
| operation_plan_impact | operation_id=OP2, reservation_id=RES2, reserved_reduction=10, resulting_deficit=10 |

Все строки принадлежат USER1. До подтверждения склад остаётся 100 г, резерв 90 г;
складского движения и audit выполненного изменения ещё нет.

После реального сообщения согласия MSG_CONFIRM того же владельца и повторной проверки
в domain_operation записываются confirmed_preview_hash=H_PREVIEW, confirmed_at=T1,
confirmation_source_message_id=MSG_CONFIRM, confirmation_callback_digest=NULL,
status=Committed, committed_at=T1. H_PREVIEW должен совпадать с конкретными показанными
и повторно проверенными последствиями, а не только с текстом исходного запроса.
Для нажатия кнопки вместо message-ссылки записывается проверенный callback digest.

Одна транзакция добавляет InventoryTransaction -20 г, уменьшает пакет до 80 г,
снижает reserved_amount RES2 до 80 г и оставляет required_amount=90 г. Дефицит 10 г
вычисляется из required - fulfilled - reserved. ReservationEvent хранит reserved_delta=-10,
fulfilled_delta=0 и OP2; аудит содержит изменения упаковки и резерва. Версии затронутых
корней увеличиваются. Отдельной строки operation_confirmation не существует.

При изменившихся последствиях или истёкшем предложении старое согласие не применяется.
Если физически есть лишь 15 г, предложение списать 20 г не выполняется: сначала
пользователь исправляет склад или количество. Статус Committed и ledger -20 до этого запрещены.

## C. Расход относится к конкретной варке

Если известен и проверен контекст SESSION1, команда RecordIngredientUsage имеет
target_session_id=SESSION1 и target_plan_id соответствующего плана. К expectation
упаковки добавляются затронутые версии сессии/резерва по контракту команды.

Помимо InventoryTransaction -20 г, создаются BrewIngredientUsage для PKG1/SESSION1,
его BrewUsageRevision amount=20/unit=g и UsageLedgerAllocation consumed_delta=20,
kind=StockEffect, transaction_id того же движения. Не создаётся второе списание
на 20 г. План и исходный рецепт не переписываются.

Если это **тот же расход, уже записанный вариантом A**, после отдельного подтверждения
создаётся связь с TX1 через kind=Associate. Новой InventoryTransaction -20 г нет,
остаток остаётся 80 г. Совпадение одного названия Magnum этого не доказывает:
проверяются конкретные операция, упаковка и нераспределённое количество.
