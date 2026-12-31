"""Canonical persistence schema metadata for generated documentation; never connects to a database."""

from __future__ import annotations

import hashlib
import re


TABLES: dict[str, dict] = {}
MIGRATION_ID = "20261231103857_TelegramReceiptOutboxLink"
PERSISTENCE_STATUS = "Реализована схема хранения"
MODULES = {
    "01-identity": "Identity, доступ и операции",
    "02-dictionary": "Глобальные справочники и расчётные допущения",
    "03-equipment-water": "Оборудование, приборы и исходная вода",
    "04-recipes-plans": "Рецепты, снимки и планы",
    "05-inventory": "Упаковки, складской журнал и резервы",
    "06-brewing": "Фактическая варка, измерения и расчёты",
    "07-communication": "Telegram, диалоги и уведомления",
    "08-stores": "Магазины и покупки: последующий этап",
    "09-knowledge-sharing": "Источники знаний, последующий RAG и публикация",
}


def name(value):
    return value if len(value.encode("utf-8")) <= 63 else value[:50] + "_" + hashlib.sha256(value.encode()).hexdigest()[:12]


def col(key, sql_type="text", nullable=False, default=None, note="", check=None):
    return {"name": key, "type": sql_type, "nullable": nullable, "default": default, "note": note, "check": check}


def uid(key, nullable=False, note=""):
    return col(key, "uuid", nullable, note=note)


def text(key, nullable=False, note=""):
    return col(key, nullable=nullable, note=note, check=f"btrim({key}) <> ''")


def enum(key, values, nullable=False, default=None, note=""):
    return col(key, "varchar(40)", nullable, default, note, f"{key} IN ({', '.join(repr(v) for v in values.split('|'))})")


def num(key, nullable=True, minimum=None, maximum=None, note="", sql_type="numeric(18,6)"):
    parts = [f"{key} <> 'NaN'::numeric"]
    if minimum is not None:
        parts.append(f"{key} >= {minimum}")
    if maximum is not None:
        parts.append(f"{key} <= {maximum}")
    return col(key, sql_type, nullable, note=note, check=" AND ".join(parts))


def instant(key, nullable=False, default=None, note="UTC; timestamptz"):
    return col(key, "timestamptz", nullable, default, note)


def integer(key, nullable=False, minimum=0, default=None, note="", sql_type="integer"):
    return col(key, sql_type, nullable, default, note, f"{key} >= {minimum}" if minimum is not None else None)


def boolean(key, default=None, note=""):
    return col(key, "boolean", default=default, note=note)


def digest(key, nullable=False, note="SHA-256, lower-case hexadecimal; не секрет"):
    return col(key, "char(64)", nullable, note=note, check=f"{key} ~ '^[0-9a-f]{{64}}$'")


def amount(prefix="", nullable=False):
    return [num(prefix + "amount", nullable, 0, note="Количество в указанной базовой единице"),
            enum(prefix + "unit", "g|ml|each", nullable, note="g: масса; ml: объём; each: счётные единицы")]


def properties():
    return [enum("ingredient_kind", "Malt|Hop|Yeast|WaterAddition|Adjunct|FiningOrProcessingAid|Other", True,
                 note="Если Canonical неизвестен, тип может быть указан отдельно; NULL — неизвестный тип"),
            text("manufacturer_name", True), text("country_of_origin", True), text("form", True),
            integer("crop_year", True, 1900), num("alpha_acid_percent", maximum=100, minimum=0),
            num("color_ebc", minimum=0), num("extract_percent", minimum=0, maximum=100),
            enum("extract_basis", "AsIs|DryBasis|Unknown", True), num("moisture_percent", minimum=0, maximum=100),
            num("concentration_percent", minimum=0, maximum=100),
            enum("concentration_basis", "MassFraction|VolumeFraction|Unknown", True),
            num("density_g_per_ml", minimum=0), enum("grain_state", "Whole|Milled", True)]


def targets():
    return [num("target_volume_ml", minimum=0), enum("target_volume_basis", "PreBoil|PostBoil|IntoFermenter|Packaged", True),
            num("target_og_brix", minimum=0, maximum=100), num("target_fg_brix", maximum=100),
            num("target_abv_percent", minimum=0, maximum=100), num("target_ibu", minimum=0),
            num("target_color_ebc", minimum=0), num("efficiency_percent", minimum=0, maximum=100),
            enum("efficiency_basis", "MashExtraction|IntoFermenter", True)]


def ions(prefix=""):
    return [num(prefix + ion + "_ppm", minimum=0, note="ppm, исходные/целевые/расчётные значения различаются префиксом")
            for ion in ["ca", "mg", "na", "cl", "so4", "hco3"]]


def step_fields():
    return [enum("kind", "Action|Timed|Wait|Measurement|Heating|Fermentation"), integer("position"),
            text("name"), text("description", True), integer("duration_seconds", True),
            integer("relative_offset_seconds", True), num("temperature_min_c", minimum=-273.15),
            num("temperature_max_c", minimum=-273.15), num("ph_min", minimum=0, maximum=14),
            num("ph_max", minimum=0, maximum=14), enum("expected_measurement", "Density|PH|Temperature|Volume|Other", True)]


def table(module, key, purpose, fields, *, owned=True, mutable=True, archived=False, phase="Первый выпуск", rules=()):
    columns = [uid("id", note="UUID создаёт приложение; DB default отсутствует")]
    if owned:
        columns += [uid("user_id", note="Владелец; берётся из аутентифицированного контекста")]
    columns += fields
    columns += [instant("created_at", default="CURRENT_TIMESTAMP", note="Время записи, не время физического события")]
    if mutable:
        columns += [instant("updated_at", default="CURRENT_TIMESTAMP"),
                    integer("concurrency_version", minimum=1, default="1", sql_type="bigint", note="Версия оптимистической конкуренции; не номер рецепта")]
    if archived:
        columns += [instant("archived_at", True)]
    entry = {"name": key, "module": module, "purpose": purpose, "owned": owned, "mutable": mutable,
             "phase": phase, "columns": columns, "pk": ["id"], "unique": [], "checks": [], "fks": [], "indexes": [],
             "rules": list(rules), "status": PERSISTENCE_STATUS, "migration": MIGRATION_ID, "catalog_verified": True}
    TABLES[key] = entry
    if owned:
        unique(key, "owner", "user_id", "id")
    for c in columns:
        predicate = c.pop("check", None)
        if predicate:
            check(key, "value_" + c["name"], predicate)
    return entry


def unique(t, suffix, *keys):
    TABLES[t]["unique"].append({"name": name("uq_" + t + "_" + suffix), "columns": list(keys)})


def check(t, suffix, expr, note=""):
    TABLES[t]["checks"].append({"name": name("ck_" + t + "_" + suffix), "expression": expr, "note": note})


def index(t, suffix, *keys, where=None, unique=False, method="btree", purpose=""):
    TABLES[t]["indexes"].append({"name": name("ix_" + t + "_" + suffix), "keys": list(keys),
                               "where": where, "unique": unique, "method": method, "purpose": purpose})


def fk(t, keys, peer, target=None, *, cross_owner=False, delete="RESTRICT", suffix=None, deferrable=False):
    keys = [keys] if isinstance(keys, str) else list(keys)
    target = ["id"] if target is None else ([target] if isinstance(target, str) else list(target))
    if TABLES[t]["owned"] and TABLES[peer]["owned"] and not cross_owner and "user_id" not in keys:
        keys = ["user_id"] + keys
        target = ["user_id"] + target
    TABLES[t]["fks"].append({"name": name("fk_" + t + "_" + (suffix or "_".join(keys))),
                            "columns": keys, "table": peer, "target": target,
                            "on_delete": delete, "on_update": "NO ACTION", "match": "SIMPLE",
                            "deferrable": deferrable, "cross_owner_exception": cross_owner})
    candidates = [TABLES[peer]["pk"]] + [u["columns"] for u in TABLES[peer]["unique"]]
    if target not in candidates:
        unique(peer, "anchor_" + "_".join(target), *target)


# Identity and typed preparation of consequential stock commands.
m = "01-identity"
table(m, "app_user", "Внутренний пользователь, независимо от Telegram", [text("display_name", True), boolean("is_admin", "false")], owned=False, archived=True)
table(m, "user_identity", "Подтверждённая внешняя идентичность", [enum("provider", "Telegram"), text("external_user_id"),
      col("telegram_chat_id", "bigint", True)], archived=True)
unique("user_identity", "provider_external", "provider", "external_user_id")
unique("user_identity", "one_per_user", "user_id")
TABLES["user_identity"]["rules"].append("Первый выпуск: один Telegram-аккаунт — один BrewBot-пользователь. User и Identity создаются атомарно; объединение аккаунтов не предусмотрено.")
table(m, "telegram_access", "Разрешённые внешние пользователи; bootstrap до создания User", [col("telegram_user_id", "bigint", check="telegram_user_id > 0"),
      boolean("allowed", "true"), uid("changed_by_user_id", True), text("note", True)], owned=False)
unique("telegram_access", "external", "telegram_user_id")
table(m, "api_session", "Сессия Mini App с разрешением только на предметное чтение", [col("token_digest", "bytea", check="octet_length(token_digest) = 32"),
      enum("permission", "Viewer", default="'Viewer'"), instant("expires_at"), instant("revoked_at", True)], rules=["Секрет токена и Telegram initData в БД не сохраняются."])
unique("api_session", "token", "token_digest")
check("api_session", "expires", "expires_at > created_at")
table(m, "user_settings", "Настройки отображения и интерпретации ввода", [text("time_zone", note="IANA; проверяет код"),
      col("language", "varchar(16)", default="'ru'"), enum("unit_system", "Metric|Imperial", default="'Metric'"),
      enum("density_unit", "Brix|SG", default="'Brix'"), enum("density_method", "Hydrometer|Refractometer", True),
      uid("default_density_device_id", True), boolean("reminders_enabled", "true"), integer("repeat_seconds", minimum=1, default="300")])
unique("user_settings", "one_per_user", "user_id")
table(m, "domain_operation", "Идемпотентная команда, подготовка и подтверждение", [text("kind"), text("idempotency_key"), digest("request_hash"),
      enum("status", "Prepared|AwaitingConfirmation|Committed|Rejected|Expired"), uid("source_message_id", True),
      uid("target_plan_id", True), uid("target_session_id", True), uid("candidate_recipe_version_id", True),
      uid("candidate_measurement_revision_id", True), uid("candidate_usage_revision_id", True), instant("expires_at", True), instant("committed_at", True),
      digest("confirmed_preview_hash", True), instant("confirmed_at", True), uid("confirmation_source_message_id", True),
      col("confirmation_callback_digest", "bytea", True, check="octet_length(confirmation_callback_digest) = 32"),
      text("error_code", True)], rules=["Ключ создаёт адаптер/сервер, а не модель. Один ключ с другим request_hash отклоняется.",
      "Ожидающая подтверждения операция не удерживает DB-транзакцию или блокировки.",
      "Подтверждение хранится в этой строке; без необходимости отдельного согласия все четыре поля NULL. После commit доказательство согласия неизменно.",
      "Параметры остатков находятся в operation_stock_line; рецепта/замера — в типизированной кандидатной ревизии."])
unique("domain_operation", "idempotency", "user_id", "idempotency_key")
check("domain_operation", "pending_expiry", "status <> 'AwaitingConfirmation' OR expires_at IS NOT NULL")
check("domain_operation", "commit_time", "(status = 'Committed') = (committed_at IS NOT NULL)")
check("domain_operation", "confirmation_evidence", "(confirmed_at IS NULL AND confirmed_preview_hash IS NULL AND confirmation_source_message_id IS NULL AND confirmation_callback_digest IS NULL) OR (confirmed_at IS NOT NULL AND confirmed_preview_hash IS NOT NULL AND num_nonnulls(confirmation_source_message_id, confirmation_callback_digest) = 1)")
table(m, "operation_expectation", "Проверяемая версия затронутого корня команды", [uid("operation_id"), text("entity_kind"), uid("entity_id"),
      integer("expected_version", minimum=1, sql_type="bigint")], mutable=False, rules=["Вспомогательная ссылка entity_kind/entity_id не FK; допустимые корни и их версии проверяет сервис команды."])
unique("operation_expectation", "target", "user_id", "operation_id", "entity_kind", "entity_id")
table(m, "operation_stock_line", "Типизированные изменения склада до подтверждения", [uid("operation_id"), integer("position"), uid("inventory_item_id"),
      num("amount_delta", False), uid("existing_usage_id", True), num("requested_actual_amount", minimum=0),
      uid("existing_transaction_id", True), num("associate_amount", minimum=0), *properties()], mutable=False)
unique("operation_stock_line", "line", "user_id", "operation_id", "position")
table(m, "operation_plan_impact", "Превью затрагиваемых резервов и нехватки", [uid("operation_id"), uid("reservation_id"),
      num("reserved_reduction", False, 0), num("resulting_deficit", False, 0)], mutable=False)
unique("operation_plan_impact", "reservation", "user_id", "operation_id", "reservation_id")
table(m, "domain_audit", "Неизменяемая история команд и изменения связей", [uid("operation_id"), text("entity_kind"), uid("entity_id"),
      text("action"), col("details", "jsonb", True, note="Только дополнительный контекст/снимок аудита; первичные факты в типизированных таблицах")], mutable=False,
      rules=["entity_id не универсальный FK и не источник доменных данных; аудит дополняет, а не заменяет реляционные записи."])

# Global dictionary/reference data. No user-specific aliases or commercial SKU.
m = "02-dictionary"
table(m, "canonical_ingredient", "Глобальная административная идентичность ингредиента", [col("canonical_key", "varchar(100)", check="btrim(canonical_key) <> ''"),
      enum("kind", "Malt|Hop|Yeast|WaterAddition|Adjunct|FiningOrProcessingAid|Other"), uid("parent_id", True), text("name"),
      col("aliases", "text[]", default="'{}'::text[]", note="Сохраняются исходные алиасы; неоднозначность допустима"), text("description", True), boolean("is_active", "true")], owned=False,
      rules=["Изменения дерева сериализуются advisory lock; одинаковый kind и отсутствие циклов проверяются внутри транзакции.",
      "Только административные команды; импорт Unified сохраняет проверенные IDs, ключи, имена и алиасы."])
unique("canonical_ingredient", "key", "canonical_key")
TABLES["canonical_ingredient"]["columns"].append(enum("default_stock_mode", "Tracked|AssumedAvailable", default="'Tracked'",
    note="Глобальная явно настроенная политика бытового ингредиента; пользователь может переопределить"))
check("canonical_ingredient", "stock_mode", "default_stock_mode IN ('Tracked', 'AssumedAvailable')")
check("canonical_ingredient", "not_self", "parent_id IS NULL OR parent_id <> id")
table(m, "ingredient_tag", "Независимая глобальная классификация", [col("key", "varchar(100)", check="btrim(key) <> ''"), text("name"), text("category", True), text("description", True)], owned=False)
unique("ingredient_tag", "key", "key")
table(m, "canonical_ingredient_tag", "Связь ингредиента с тегом", [uid("canonical_ingredient_id"), uid("tag_id")], owned=False, mutable=False)
TABLES["canonical_ingredient_tag"]["columns"] = [c for c in TABLES["canonical_ingredient_tag"]["columns"] if c["name"] != "id"]
TABLES["canonical_ingredient_tag"]["pk"] = ["canonical_ingredient_id", "tag_id"]
style_ranges = []
for field, ceiling in [("og_brix", 100), ("fg_brix", 100), ("abv_percent", 100), ("ibu", None), ("color_ebc", None)]:
    style_ranges += [num(field + "_min", minimum=None if field == "fg_brix" else 0, maximum=ceiling),
                     num(field + "_max", minimum=None if field == "fg_brix" else 0, maximum=ceiling)]
for ion in ["ca", "mg", "na", "cl", "so4", "hco3"]:
    style_ranges += [num(ion + "_min_ppm", minimum=0), num(ion + "_max_ppm", minimum=0)]
table(m, "beer_style", "Стиль с явным стандартом/версией и диапазонами", [text("standard"), text("standard_version"), text("dataset_revision"), text("code"), text("name"), text("description", True),
      *style_ranges, enum("chloride_sulfate_preference", "Malt|Balanced|Hop", True), uid("source_document_version_id", True), boolean("is_active", "true")], owned=False, mutable=False,
      rules=["Изменение содержимого создаёт новую dataset_revision; старый рецепт сохраняет прежние диапазоны. Отдельно разрешается только отключить выбор через is_active.",
      "Диапазоны ионов воды и chloride/sulfate preference входят в стиль; отдельная таблица рекомендаций не выделяется. Неизвестные значения NULL; исходная вода хранится отдельно в WaterProfile."])
unique("beer_style", "standard_code", "standard", "standard_version", "dataset_revision", "code")
table(m, "ingredient_reference", "Версионированные средние справочные свойства", [uid("canonical_ingredient_id"), integer("revision_number", minimum=1),
      *properties(), uid("source_document_version_id"), text("source_locator", True), instant("effective_from")], owned=False, mutable=False,
      rules=["Числа не засеваются без проверки источника и смысла extract/efficiency. Изменение создаёт новую запись."])
unique("ingredient_reference", "revision", "canonical_ingredient_id", "revision_number")
table(m, "calculation_policy", "Неизменяемая версия явно применённых стартовых допущений", [text("key"), integer("revision_number", minimum=1),
      num("initial_efficiency_percent", False, 0, 100), enum("efficiency_basis", "MashExtraction|IntoFermenter"),
      num("malt_absorption_ml_per_g", minimum=0), uid("source_document_version_id"), text("description")], owned=False, mutable=False)
unique("calculation_policy", "revision", "key", "revision_number")

# Equipment and reusable source-water records.
m = "03-equipment-water"
table(m, "equipment", "Отдельное оборудование; неизвестные ограничения остаются NULL", [enum("kind", "Kettle|Fermenter|Mill|Chiller|TemperatureController|MeasuringDevice|Other"), text("name"),
      enum("operational_status", "Unknown|Serviceable|Faulty|Maintenance", default="'Unknown'",
           note="Техническое состояние; не занятость. Unknown не означает исправность"),
      text("status_note", True, note="Пояснение состояния, например: не работает нагреватель"),
      num("capacity_ml", minimum=0), num("working_min_ml", minimum=0), num("working_recommended_ml", minimum=0),
      num("working_max_ml", minimum=0), num("fermentation_max_ml", minimum=0), num("boil_off_ml_per_hour", minimum=0),
      text("notes", True), col("metadata", "jsonb", True, note="Не расчётные параметры")], archived=True,
      rules=["Изменение operational_status/status_note выполняет Application с optimistic version и domain_audit; отдельная таблица текущего состояния не нужна.",
      "Занятость определяется открытыми фактическими интервалами BrewEquipmentUse. Изменение технического состояния или архивирование автоматически их не закрывает."])
table(m, "equipment_power", "Известный уровень мощности, в ваттах", [uid("equipment_id"), integer("watts", minimum=1)], archived=True)
unique("equipment_power", "watts", "user_id", "equipment_id", "watts")
table(m, "equipment_performance", "Предложение параметров по истории, без автоперезаписи оборудования", [uid("equipment_id"), uid("power_id", True),
      num("heating_c_per_second", minimum=0), num("boil_off_ml_per_hour", minimum=0), integer("sample_count", minimum=1),
      instant("sample_from"), instant("sample_to"), enum("state", "Suggested|Accepted|Dismissed"), uid("decision_operation_id", True)], phase="После базового цикла")
table(m, "measurement_device", "Подтип Equipment с текущими параметрами; история калибровок не создаётся", [uid("equipment_id"), enum("kind", "Hydrometer|Refractometer|PhMeter|Thermometer|Other"),
      num("raw_offset"), text("offset_unit", True), num("calibration_temperature_c", minimum=-273.15), num("wort_correction_factor", minimum=0), text("notes", True)], archived=True)
unique("measurement_device", "equipment", "user_id", "equipment_id")
table(m, "water_profile", "Один переиспользуемый источник воды", [text("name"), *ions(), num("ph", minimum=0, maximum=14),
      uid("source_document_version_id", True), text("notes", True)], archived=True)

# Recipe revisions are the source snapshot; plans have their own adapted typed rows.
m = "04-recipes-plans"
table(m, "recipe", "Идентичность рецепта и принятая текущая ревизия", [text("name"), enum("state", "Proposed|Saved"), enum("visibility", "Private|Unlisted|Public", default="'Private'"),
      uid("current_version_id", True), uid("copied_from_recipe_id", True), text("internal_notes", True), text("public_notes", True)], archived=True,
      rules=["Proposed — внутренний черновик, не сохранённый пользователем рецепт; viewer его не показывает.",
      "Публичное копирование отложено; единственная намеренная межвладельческая ссылка — provenance copied_from_recipe_id."])
table(m, "recipe_version", "Неизменяемое содержимое ревизии, включая имя и источник", [uid("recipe_id"), integer("revision_number", minimum=1),
      uid("parent_version_id", True), text("name_snapshot"), uid("beer_style_id", True), *targets(), uid("calculation_policy_id", True),
      text("source_kind", note="Dialogue|Generated сейчас; импорт позже"), text("source_url", True), text("source_name", True), text("source_author", True),
      text("source_format", True), col("source_raw", "jsonb", True, note="Неизменяемый исходный материал; не замена типизированным строкам"),
      uid("proposal_operation_id"), instant("accepted_at", True)], mutable=False,
      rules=["Содержимое и дети вставляются одной транзакцией; после финализации не обновляются. Единственное разрешённое завершение кандидата — accepted_at.",
      "Правка предложения создаёт новую кандидатную ревизию. Номера могут иметь пропуски; это не concurrency_version."])
unique("recipe_version", "revision", "user_id", "recipe_id", "revision_number")
table(m, "recipe_ingredient", "Исходная строка состава; AA NULL не является опорой для точной коррекции", [uid("recipe_version_id"),
      uid("canonical_ingredient_id", True), text("original_name"), *amount(), *properties(), integer("position"),
      enum("stage", "Mash|Boil|Whirlpool|Fermentation|Packaging|WaterTreatment|Other"), text("notes", True)], mutable=False)
table(m, "recipe_step", "Иерархический технологический процесс исходной ревизии", [uid("recipe_version_id"), uid("parent_step_id", True), uid("ingredient_id", True), *step_fields()], mutable=False)
table(m, "brew_plan", "Адаптированный план и ссылка на неизменяемую исходную ревизию", [uid("source_recipe_version_id"), text("source_recipe_name"), text("name"),
      enum("status", "Draft|Planned|Started|Cancelled|Completed"), col("scheduled_on", "date", True), instant("scheduled_at", True),
      text("schedule_time_zone", True), enum("schedule_precision", "Unscheduled|Date|Instant", default="'Unscheduled'"), instant("frozen_at", True),
      *targets(), uid("beer_style_id", True), uid("calculation_policy_id", True), uid("current_calculation_id", True), text("notes", True)], archived=True,
      rules=["Изменение Recipe не обновляет план. После frozen_at содержимое и дочерние строки заморожены; lifecycle-status меняется отдельной командой.",
      "Ready отсутствует: обеспеченность ингредиентами вычисляется отдельно по потребностям, резервам и актуальным остаткам и не меняет lifecycle-status плана.",
      "Draft показывает потребность и доступность без активных резервов. Переход в Planned создаёт потребности/резервы и выделяет только доступный подходящий запас; нехватка допустима и показывается отдельно.",
      "Default target_volume_basis IntoFermenter задаёт сервис и записывает явно; DB не придумывает цель при NULL."])
check("brew_plan", "schedule", "(schedule_precision = 'Unscheduled' AND scheduled_on IS NULL AND scheduled_at IS NULL AND schedule_time_zone IS NULL) OR (schedule_precision = 'Date' AND scheduled_on IS NOT NULL AND scheduled_at IS NULL AND schedule_time_zone IS NOT NULL) OR (schedule_precision = 'Instant' AND scheduled_on IS NOT NULL AND scheduled_at IS NOT NULL AND schedule_time_zone IS NOT NULL)")
table(m, "brew_plan_ingredient", "Адаптированный состав и сохранённые свойства/допущения", [uid("brew_plan_id"), uid("source_recipe_version_id"), uid("source_ingredient_id", True),
      uid("canonical_ingredient_id", True), uid("unmapped_package_id", True), text("original_name"), *amount(), *properties(),
      uid("ingredient_reference_id", True), enum("property_basis", "Package|Recipe|Reference|Explicit|Unknown"),
      enum("stock_mode", "Tracked|AssumedAvailable"), integer("position"), enum("stage", "Mash|Boil|Whirlpool|Fermentation|Packaging|WaterTreatment|Other")])
check("brew_plan_ingredient", "unmapped_tracked", "canonical_ingredient_id IS NOT NULL OR stock_mode = 'AssumedAvailable' OR unmapped_package_id IS NOT NULL")
table(m, "brew_plan_step", "Плановый процесс, включая брожение, с относительными смещениями", [uid("brew_plan_id"), uid("source_recipe_version_id"),
      uid("source_step_id", True), uid("parent_step_id", True), uid("ingredient_id", True), *step_fields()])
table(m, "brew_plan_equipment", "Снимок выбранного оборудования и мощности", [uid("brew_plan_id"), uid("equipment_id"), uid("power_id", True),
      text("role"), text("name_snapshot"), num("capacity_ml", minimum=0), num("working_min_ml", minimum=0), num("working_max_ml", minimum=0),
      num("fermentation_max_ml", minimum=0), integer("watts", True, 1), num("heating_c_per_second", minimum=0), num("boil_off_ml_per_hour", minimum=0)])
unique("brew_plan_equipment", "role_equipment", "user_id", "brew_plan_id", "role", "equipment_id")
water_targets = []
for ion in ["ca", "mg", "na", "cl", "so4", "hco3"]:
    water_targets += [num("target_" + ion + "_min_ppm", minimum=0), num("target_" + ion + "_max_ppm", minimum=0)]
table(m, "brew_plan_water", "Отдельная группа Mash/Sparge, ровно один исходный источник", [uid("brew_plan_id"), enum("kind", "Mash|Sparge"),
      uid("water_profile_id", True), text("source_name", True), num("volume_ml", minimum=0), *ions("source_"), num("source_ph", minimum=0, maximum=14),
      *water_targets, *ions("predicted_"), enum("treatment_state", "NotCalculated|Calculated|UnknownSource|Incomplete"),
      text("calculation_method", True), text("notes", True)])
unique("brew_plan_water", "group", "user_id", "brew_plan_id", "kind")
table(m, "brew_plan_water_addition", "Назначение обычной строки состава группе воды; количество не дублируется", [uid("brew_plan_id"), uid("water_group_id"), uid("ingredient_id")])
unique("brew_plan_water_addition", "ingredient", "user_id", "brew_plan_id", "ingredient_id")

# Inventory balance + immutable ledger; independent adjustments have no required brew link.
m = "05-inventory"
table(m, "inventory_item", "Одна физическая упаковка/партия", [uid("canonical_ingredient_id", True), text("original_name"), *amount("initial_"),
      num("current_amount", False, 0), *properties(), enum("package_state", "Sealed|Open|Unknown", default="'Unknown'"),
      col("purchased_on", "date", True), col("opened_on", "date", True),
      col("best_before", "date", True), col("milled_on", "date", True), text("storage_location", True), uid("shopping_list_item_id", True),
      uid("current_valuation_id", True), text("notes", True)], archived=True,
      rules=["initial_amount/unit неизменяемы; current_amount — проверяемая проекция суммы журнала с начальным приходом.",
      "Одна упаковка не объединяется с другой по имени/Canonical. Разные размерности не суммируются."])
table(m, "inventory_valuation", "Неизменяемая стоимость упаковки/базового количества", [uid("inventory_item_id"), num("price", False, 0, sql_type="numeric(18,4)"),
      col("currency", "char(3)", check="currency ~ '^[A-Z]{3}$'"), num("basis_amount", False, 0),
      enum("basis_unit", "g|ml|each"), text("source"), uid("operation_id")], mutable=False,
      rules=["Цена неизвестна: строки нет. Коррекция цены создаёт новую строку; старые usage-ревизии сохраняют прежнюю valuation_id."])
check("inventory_valuation", "basis_positive", "basis_amount > 0")
table(m, "inventory_transaction", "Неизменяемое изменение количества; нет обязательной ссылки на варку", [uid("inventory_item_id"), uid("operation_id"),
      integer("line_number"), enum("kind", "Receipt|Purchase|BrewUsage|ManualAdjustment|Waste|Correction|Return|Other"),
      num("amount_delta", False), uid("correction_of_id", True), instant("occurred_at", True), text("reason")], mutable=False)
unique("inventory_transaction", "operation_line", "user_id", "operation_id", "line_number")
check("inventory_transaction", "nonzero", "amount_delta <> 0")
table(m, "inventory_reservation", "Потребность плана и текущая выделенная часть; дефицит вычисляется", [uid("brew_plan_id"), uid("plan_ingredient_id"),
      uid("canonical_ingredient_id", True), uid("inventory_item_id", True), *amount("required_"),
      num("fulfilled_amount", False, 0), num("reserved_amount", False, 0),
      enum("status", "Active|Fulfilled|Released|Cancelled"), instant("expires_at", True)],
      rules=["Потребность без Canonical обязательно привязана к конкретной упаковке; с Canonical может быть без упаковки.",
      "Первое выделение происходит при переходе плана Draft -> Planned одной Application-командой. Draft использует строки состава для предварительного расчёта, а не активные reservations.",
      "required_amount не стирается при потере обеспечения. deficit = max(required - fulfilled - reserved, 0).",
      "Плановая дата варки не expires_at; в первом выпуске expires_at NULL, освобождение по явной операции."])
unique("inventory_reservation", "ingredient", "user_id", "brew_plan_id", "plan_ingredient_id")
check("inventory_reservation", "identity", "canonical_ingredient_id IS NOT NULL OR inventory_item_id IS NOT NULL")
check("inventory_reservation", "accounting", "fulfilled_amount + reserved_amount <= required_amount")
check("inventory_reservation", "inactive", "status = 'Active' OR reserved_amount = 0")
table(m, "reservation_event", "История выделения, расхода, освобождения и дефицита", [uid("reservation_id"), uid("operation_id"),
      num("reserved_delta", False), num("fulfilled_delta", False), text("reason")], mutable=False)
table(m, "inventory_mapping_event", "История подтверждённой канонической классификации упаковки", [uid("inventory_item_id"),
      uid("old_canonical_id", True), uid("new_canonical_id", True), uid("operation_id")], mutable=False,
      rules=["Команда меняет текущую классификацию связанных actual-usage; исходные снимки свойств не переписываются."])
table(m, "ingredient_stock_policy", "Явное пользовательское исключение для бытовых ингредиентов", [uid("canonical_ingredient_id"), enum("mode", "Tracked|AssumedAvailable")],
      rules=["Никакой массовой фиктивной записи соли/сахара на склад; расход без склада допускается только по явной политике."])
unique("ingredient_stock_policy", "ingredient", "user_id", "canonical_ingredient_id")

# Actuals are revisioned; date-only density is a first-class fact.
m = "06-brewing"
table(m, "brew_session", "Одна фактическая попытка по замороженному плану", [uid("brew_plan_id"), text("name", True),
      enum("status", "Brewing|Fermenting|Packaging|Completed|Cancelled"), instant("started_at"), instant("completed_at", True), instant("cancelled_at", True),
      boolean("reminders_enabled", "true"), uid("current_calculation_id", True), text("internal_notes", True), text("public_notes", True)], archived=True,
      rules=["UNIQUE plan: повтор старта возвращает ту же сессию. Cancelled нельзя возобновить, actual-данные можно исправлять.",
      "Замороженные строки BrewPlan являются операционным снимком; дублировать весь план ещё раз в JSON сессии не нужно."])
unique("brew_session", "one_per_plan", "user_id", "brew_plan_id")
check("brew_session", "terminal_times", "(status = 'Completed') = (completed_at IS NOT NULL) AND (status = 'Cancelled') = (cancelled_at IS NOT NULL)")
table(m, "brew_session_step", "Фактические экземпляры шагов; план остаётся в BrewPlanStep", [uid("brew_session_id"), uid("brew_plan_id"),
      uid("plan_step_id", True), uid("parent_step_id", True), enum("kind", "Action|Timed|Wait|Measurement|Heating|Fermentation"),
      text("name_snapshot"), integer("position"), enum("status", "Pending|Active|Completed|Skipped|Cancelled"),
      instant("estimated_start_at", True), instant("estimated_end_at", True), instant("actual_start_at", True), instant("actual_end_at", True),
      instant("confirmed_at", True), text("notes", True)], rules=["Прошедший таймер не завершает шаг; actual_start управляет последующими напоминаниями."])
table(m, "brew_ingredient_usage", "Идентичность расхода одной упаковки; текущая классификация отдельно от снимка", [uid("brew_session_id"), uid("brew_plan_id"),
      uid("plan_ingredient_id", True), uid("inventory_item_id", True), uid("canonical_ingredient_id", True),
      enum("stock_mode", "Tracked|AssumedAvailable"), uid("current_revision_id", True)],
      rules=["Для распределения по двум упаковкам создаются два usage в одной команде. Подмена упаковки — отмена старого usage и новый usage.",
      "Привязка Canonical позже меняет эту классификацию с аудитом, а не original_name/характеристики исторической ревизии."])
check("brew_ingredient_usage", "tracking", "(stock_mode = 'Tracked') = (inventory_item_id IS NOT NULL)")
table(m, "brew_usage_revision", "Неизменяемое фактическое количество и свойства; корректировка создаёт ревизию", [uid("usage_id"), uid("brew_session_id"),
      integer("revision_number", minimum=1), uid("operation_id"), text("original_name"), uid("canonical_at_use_id", True),
      *amount(), *properties(), uid("valuation_id", True), instant("occurred_at", True), boolean("is_void", "false"), text("notes", True)], mutable=False)
unique("brew_usage_revision", "revision", "user_id", "usage_id", "revision_number")
check("brew_usage_revision", "amount_void", "(is_void AND amount = 0) OR (NOT is_void AND amount > 0)")
table(m, "usage_ledger_allocation", "Связь уже учтённого складского движения с расходом, без повторного списания", [uid("usage_id"), uid("inventory_item_id"),
      uid("transaction_id"), uid("operation_id"), integer("line_number"), num("consumed_delta", False),
      enum("kind", "StockEffect|Associate|ReverseAssociation"), uid("reverses_id", True)], mutable=False,
      rules=["Положительное consumed_delta связывает расход, отрицательное — возврат/отмену связи. Остаток меняет только InventoryTransaction.",
      "Сервис под блокировкой проверяет знак/доступную нераспределённую часть исходного движения и равенство состава сумме действующих связей.",
      "Associate не создаёт новую InventoryTransaction. ReverseAssociation сохраняет прежнюю связь и её историю."])
unique("usage_ledger_allocation", "operation_line", "user_id", "operation_id", "line_number")
check("usage_ledger_allocation", "nonzero", "consumed_delta <> 0")
check("usage_ledger_allocation", "reversal", "(kind = 'ReverseAssociation') = (reverses_id IS NOT NULL)")
table(m, "brew_measurement", "Идентичность наблюдения и текущая принятая ревизия", [uid("brew_session_id"),
      enum("kind", "Density|PH|Temperature|Volume|Other"), uid("current_revision_id", True)], rules=["Несколько наблюдений за день допустимы; уникальности по дате нет."])
table(m, "measurement_revision", "Неизменяемый raw-замер с реальной точностью даты/времени", [uid("measurement_id"), uid("brew_session_id"),
      integer("revision_number", minimum=1), uid("operation_id"), num("raw_value", False, sql_type="numeric(28,12)"), text("raw_unit"),
      enum("stage", "Mash|PreBoil|Boil|PostBoil|IntoFermenter|Fermentation|Packaging|Other|Unknown", default="'Unknown'"), uid("step_id", True),
      enum("method", "Hydrometer|Refractometer|PhMeter|Thermometer|Volumetric|Other|Unknown"), uid("device_id", True),
      text("device_name_snapshot", True), num("temperature_c", minimum=-273.15), col("observed_on", "date"),
      instant("observed_at", True), text("observed_time_zone"), enum("time_precision", "Date|Instant"),
      enum("fermentation_context", "BeforeAlcohol|AlcoholPresent|Unknown"), num("instrument_offset"), text("instrument_offset_unit", True),
      num("calibration_temperature_c", minimum=-273.15), num("wort_correction_factor", minimum=0),
      boolean("is_void", "false"), text("notes", True)], mutable=False,
      rules=["Время суток для плотности не требуется. observed_on не выводится из created_at для поздней записи.",
      "Валидность raw_unit для kind и локальная дата observed_at проверяются кодом; сырые значения не заменяются конверсией."])
unique("measurement_revision", "revision", "user_id", "measurement_id", "revision_number")
check("measurement_revision", "precision", "(time_precision = 'Instant') = (observed_at IS NOT NULL)")
table(m, "measurement_correction", "Производный результат и воспроизводимые входы коррекции", [uid("measurement_revision_id"), uid("brew_session_id"),
      uid("original_extract_revision_id", True), text("formula_key"), text("formula_version"),
      num("corrected_value", sql_type="numeric(28,12)"), text("corrected_unit", True), num("original_extract_brix", minimum=0, maximum=100),
      enum("state", "Calculated|Unavailable"), text("unavailable_reason", True)], mutable=False)
check("measurement_correction", "result", "(state = 'Calculated' AND corrected_value IS NOT NULL AND corrected_unit IS NOT NULL AND unavailable_reason IS NULL) OR (state = 'Unavailable' AND corrected_value IS NULL AND corrected_unit IS NULL AND unavailable_reason IS NOT NULL)")
table(m, "brew_measurement_selection", "Выбор OG/FG, плотности до кипячения и четырёх объёмных контрольных точек без дублирования raw", [uid("brew_session_id"),
      enum("role", "OG|FG|PreBoilGravity|PreBoilVolume|PostBoilVolume|IntoFermenterVolume|PackagedVolume"), uid("measurement_id"), uid("operation_id")])
unique("brew_measurement_selection", "role", "user_id", "brew_session_id", "role")
result_fields = [num(k, minimum=0) for k in ["pre_boil_ml", "post_boil_ml", "into_fermenter_ml", "packaged_ml", "predicted_into_fermenter_ml", "ibu", "color_ebc"]]
result_fields += [num("og_brix", minimum=0, maximum=100), num("fg_brix", maximum=100), num("abv_percent", minimum=0, maximum=100)]
table(m, "brew_calculation", "Неизменяемый результат/прогноз с версиями методов и источников", [uid("brew_plan_id"), uid("brew_session_id", True),
      enum("scope", "Plan|ActualForecast|ActualResult"), integer("plan_version", minimum=1, sql_type="bigint"),
      integer("session_version", True, 1, sql_type="bigint"), uid("calculation_policy_id", True),
      text("engine_version"), text("ibu_method", True), text("ibu_formula_version", True), text("abv_method", True), text("abv_formula_version", True),
      num("effective_efficiency_percent", minimum=0, maximum=100), enum("effective_efficiency_basis", "MashExtraction|IntoFermenter", True),
      enum("efficiency_source", "Policy|Explicit|ObservedCurrent|Unknown"),
      *result_fields, col("missing_input_codes", "text[]", default="'{}'::text[]")], mutable=False,
      rules=["NULL означает не рассчитано/неизвестно. measured/checkpoint и predicted_into_fermenter не подменяют друг друга.",
      "Новая actual-ревизия инвалидирует текущий указатель результата и инициирует расчёт кодом; старый результат остаётся в истории."])
check("brew_calculation", "scope", "(scope = 'Plan') = (brew_session_id IS NULL) AND (brew_session_id IS NULL) = (session_version IS NULL)")
check("brew_calculation", "effective_efficiency", "(effective_efficiency_percent IS NULL) = (effective_efficiency_basis IS NULL) AND (efficiency_source = 'Unknown') = (effective_efficiency_percent IS NULL)")
for key in ["usage", "measurement"]:
    table(m, "calculation_" + key + "_input", "Точная ревизия входа исторического расчёта", [uid("calculation_id"), uid("brew_session_id"),
          uid(key + "_revision_id"), *([uid("correction_id", True)] if key == "measurement" else [])], mutable=False)
    unique("calculation_" + key + "_input", "input", "user_id", "calculation_id", key + "_revision_id")
measurement_input_role = enum("role", "OG|FG|PreBoilGravity|PreBoilVolume|PostBoilVolume|IntoFermenterVolume|PackagedVolume", True,
                              note="Явная роль замера именно в этом расчёте; исторические/неразмеченные входы остаются NULL")
check("calculation_measurement_input", "value_role", measurement_input_role.pop("check"))
TABLES["calculation_measurement_input"]["columns"].append(measurement_input_role)
unique("calculation_measurement_input", "role", "user_id", "calculation_id", "role")
TABLES["calculation_usage_input"]["columns"] += [uid("canonical_at_calculation_id", True), uid("ingredient_reference_id", True)]
for field, ceiling, sources in [("effective_extract_as_is_percent", 100, "Snapshot|Reference|Unknown"),
                                 ("effective_alpha_acid_percent", 100, "Snapshot|Unknown"),
                                 ("effective_color_ebc", None, "Snapshot|Reference|Unknown")]:
    c = num(field, minimum=0, maximum=ceiling)
    check("calculation_usage_input", "value_" + field, c.pop("check"))
    source = enum(field + "_source", sources)
    check("calculation_usage_input", "value_" + source["name"], source.pop("check"))
    TABLES["calculation_usage_input"]["columns"] += [c, source]
    check("calculation_usage_input", field + "_known", f"({source['name']} = 'Unknown') = ({field} IS NULL)")
table(m, "brew_event", "Дополнительная неизменяемая хронология, не event sourcing", [uid("brew_session_id"), uid("operation_id"), text("kind"),
      instant("occurred_at", True), text("description"), uid("step_id", True), uid("usage_id", True), uid("measurement_id", True),
      col("metadata", "jsonb", True, note="Только поясняющий контекст; количества/измерения хранятся отдельно")], mutable=False)
table(m, "brew_equipment_use", "Фактический интервал занятости и снимок применённого оборудования", [uid("brew_session_id"), uid("brew_plan_id"),
      uid("plan_equipment_id", True), uid("equipment_id"), text("role"), text("name_snapshot"), num("capacity_ml", minimum=0),
      integer("watts", True, 1), instant("started_at"), instant("ended_at", True), uid("end_event_id", True)],
      rules=["Нет EXCLUDE/уникальности, запрещающей пересечение: конфликт — предупреждение.",
      "Ферментер занят с фактического заполнения до фактического освобождения при розливе/переливе; Cancelled и плановая дата его автоматически не освобождают."])
check("brew_equipment_use", "end", "(ended_at IS NULL) = (end_event_id IS NULL) AND (ended_at IS NULL OR ended_at >= started_at)")
table(m, "packaging_entry", "Будущие количества тары, без отдельного складского учёта упаковки", [uid("brew_session_id"), text("container_kind"),
      integer("filled_count", minimum=1), num("nominal_volume_ml", False, 0), col("packaged_on", "date"), uid("operation_id")], phase="Позже", mutable=False)

# Telegram ingress, model traces, domain notifications and transport outbox are separate.
m = "07-communication"
table(m, "telegram_inbox", "Дедупликация входящих updates до доверенного actor-контекста", [text("bot_key"), col("update_id", "bigint"),
      col("telegram_user_id", "bigint", True), uid("verified_user_id", True), col("chat_id", "bigint", True),
      enum("status", "Received|Claimed|Processed|Rejected|Failed"), col("raw_update", "jsonb", True, note="Транспортный payload с ограниченным сроком хранения; без credentials"),
      instant("lease_until", True), uid("lease_owner", True), integer("attempts", default="0"), text("error_code", True)], owned=False,
      rules=["Техническая карантинная таблица не является пользовательским доменом. После проверки allowlist фиксируется verified_user_id; чтение только инфраструктурой."])
unique("telegram_inbox", "delivery", "bot_key", "update_id")
table(m, "conversation", "Ограниченный логический контекст внутри Telegram-чата", [uid("identity_id"), text("title", True),
      uid("active_plan_id", True), uid("active_session_id", True), text("summary", True), instant("summary_as_of", True)], archived=True,
      rules=["Summary не является источником остатков и результатов. При нескольких активных варках контекст уточняется."])
table(m, "conversation_message", "Текст сообщения или успешная транскрипция", [uid("conversation_id"), uid("inbox_id", True),
      enum("role", "User|Assistant|System|Tool"), enum("kind", "Text|VoiceTranscript|ToolResult"), text("text"),
      text("raw_transcript", True), instant("raw_transcript_expires_at", True), text("bot_key", True),
      col("chat_id", "bigint", True), col("telegram_message_id", "bigint", True), uid("brew_plan_id", True), uid("brew_session_id", True)], mutable=False,
      rules=["Оригинал audio временный, удаляется после успешной транскрипции. RawTranscript очищается примерно через 30 дней.",
      "Редактирование старого Telegram-сообщения не повторяет исходную предметную команду; коррекция проходит отдельный путь."])
index("conversation_message", "incoming_message", "bot_key", "chat_id", "telegram_message_id", unique=True,
      where="role = 'User' AND telegram_message_id IS NOT NULL", purpose="Не обрабатывать исходное входящее сообщение дважды")
index("conversation_message", "inbox", "inbox_id", unique=True, where="inbox_id IS NOT NULL", purpose="Один обработанный update — одно пользовательское сообщение")
check("conversation_message", "telegram_tuple", "num_nonnulls(bot_key, chat_id, telegram_message_id) IN (0, 3)")
table(m, "tool_execution", "Ограниченно хранимый трассировочный журнал тулов", [uid("conversation_id", True), uid("message_id", True),
      uid("operation_id", True), text("tool_name"), col("arguments", "jsonb", True), col("result", "jsonb", True),
      enum("status", "Started|Succeeded|Failed"), instant("started_at"), instant("finished_at", True), text("error_code", True), instant("expires_at")],
      rules=["Около 30 дней; редактирование/удаление trace не меняет DomainOperation, склад, actual или аудит. JSON — трасса транспорта, не первичные факты."])
table(m, "notification", "Предметное напоминание, отдельно от отправки сообщения", [enum("kind", "StepDue|MashPh|PlanOverdue|Custom|WaterSalts|BoilGravity|FinalWortGravity|IodineTest"),
      uid("brew_plan_id", True), uid("brew_session_id", True), uid("step_id", True), text("deduplication_key"),
      instant("planned_at"), instant("basis_actual_start_at", True), integer("delay_seconds", True), integer("schedule_generation", minimum=1, default="1"),
      integer("repeat_seconds", True, 1), enum("status", "Pending|Sent|Acknowledged|Failed|Superseded|Cancelled"), instant("acknowledged_at", True)],
      rules=["MashPh привязан к фактическому mash-in; время в пределах 10–20 минут — версионированная политика планировщика, не догадка LLM.",
      "После простоя один логический catch-up batch; состояние шагов не завершается автоматически."])
unique("notification", "logical", "user_id", "deduplication_key", "schedule_generation")
check("notification", "mash_ph_delay", "kind <> 'MashPh' OR (basis_actual_start_at IS NOT NULL AND step_id IS NOT NULL AND delay_seconds IS NOT NULL AND delay_seconds BETWEEN 600 AND 1200)")
table(m, "notification_delivery", "Транспортный outbox: одна отправка, в том числе общая сводка", [uid("identity_id"),
      text("delivery_key"), enum("kind", "Single|CatchUp"), text("body"), enum("status", "Pending|InFlight|Retry|Sent|Failed|Cancelled"),
      instant("not_before"), instant("sent_at", True), col("telegram_message_id", "bigint", True),
      instant("lease_until", True), uid("lease_owner", True), integer("attempts", default="0"), text("error_code", True)])
unique("notification_delivery", "logical", "user_id", "delivery_key")
table(m, "notification_delivery_item", "Напоминания, включённые в конкретную отправку/сводку", [uid("delivery_id"), uid("notification_id"), integer("position")], mutable=False)
unique("notification_delivery_item", "pair", "user_id", "delivery_id", "notification_id")
table(m, "telegram_reply_outbox", "Durable outbox для одного приватного plain-text ответа на исходное User-сообщение Telegram", [
      uid("message_id", note="Исходное User-сообщение в conversation_message; не inbox_id"),
      col("plain_text", "text", False, note="Непустой текст ответа <= 4096 символов в DB; строгая проверка UTF-16 в store", check="btrim(plain_text) <> '' AND char_length(plain_text) <= 4096"),
      enum("status", "Pending|Claimed|Sent|Suppressed"),
      integer("attempts", default="0"),
      uid("lease_token", True),
      instant("lease_until", True),
      col("sent_telegram_message_id", "bigint", True, note="Положительный Telegram message_id подтверждённой отправки")],
      rules=["Одна запись на исходное User-сообщение; маршрут и identity берутся только из conversation_message/conversation/verified inbox, без дублирования в outbox.",
      "DB CHECK гарантирует непустой plain_text <= 4096 символов и согласованность status/attempts/lease_token/lease_until/sent_telegram_message_id без UNKNOWN-ловушек; роль источника, UTF-16, неизменяемость терминальных исходов и fence проверяют store-команды."])
unique("telegram_reply_outbox", "message", "message_id")
TABLES["telegram_reply_outbox"]["columns"].append(uid("receipt_journal_id", True, note="Необязательная ссылка на запись brew.inventory_receipt_journal того же владельца"))
check("telegram_reply_outbox", "timestamps", "updated_at >= created_at")
check("telegram_reply_outbox", "attempts_by_status", "status = 'Pending' OR attempts >= 1")
check("telegram_reply_outbox", "lease_state", "(status = 'Claimed' AND lease_token IS NOT NULL AND lease_token <> '00000000-0000-0000-0000-000000000000'::uuid AND lease_until IS NOT NULL AND lease_until > updated_at) OR (status <> 'Claimed' AND lease_token IS NULL AND lease_until IS NULL)")
check("telegram_reply_outbox", "sent_message_id", "(status = 'Sent' AND sent_telegram_message_id IS NOT NULL AND sent_telegram_message_id > 0) OR (status <> 'Sent' AND sent_telegram_message_id IS NULL)")
table(m, "ai_quota_reservation", "Атомарное дневное резервирование и расчёт квоты для попыток вызова модели и транскрибации", [
      col("correlation_id", "uuid", False, note="Непустой UUID для трассировки; не уникален", check="correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid"),
      col("usage_day", "date", False, note="UTC календарный день резервирования"),
      enum("resource", "Tokens|AudioSeconds", note="Тип расходуемого ресурса"),
      col("reserved_units", "integer", False, note="Зарезервированные единицы > 0", check="reserved_units > 0"),
      col("charged_units", "bigint", True, note="NULL пока попытка не завершена; иначе фактически списанные единицы >= 0 (могут превышать резерв)", check="charged_units IS NULL OR charged_units >= 0")],
      rules=["Одна строка на попытку (attempt id); без контента и внешних идентификаторов платформ.",
      "Списание выполняется один раз на исходном usage_day даже после полуночи; неизвестный/упавший вызов остаётся учтённым по reserved_units."])
check("ai_quota_reservation", "value_id", "id <> '00000000-0000-0000-0000-000000000000'::uuid")
check("ai_quota_reservation", "value_user_id", "user_id <> '00000000-0000-0000-0000-000000000000'::uuid")
check("ai_quota_reservation", "timestamps", "updated_at >= created_at")
table(m, "inventory_receipt_journal", "Долговечный журнал выполнения и доставки прихода склада с fencing token", [
      col("bot_key", "text", False, note="Непустой обрезанный ключ бота", check="btrim(bot_key) <> '' AND bot_key = btrim(bot_key)"),
      col("chat_key", "text", False, note="Непустой обрезанный ключ чата", check="btrim(chat_key) <> '' AND chat_key = btrim(chat_key)"),
      col("thread_key", "text", True, note="Необязательный обрезанный ключ треда (access fence, не идентичность сообщения)", check="thread_key IS NULL OR (btrim(thread_key) <> '' AND thread_key = btrim(thread_key))"),
      col("primary_update_id", "bigint", False, note="Первичный положительный Telegram update_id", check="primary_update_id > 0"),
      col("telegram_message_id", "bigint", False, note="Положительный Telegram message_id", check="telegram_message_id > 0"),
      col("correlation_id", "uuid", False, note="Непустой UUID корреляции", check="correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid"),
      col("arguments_json", "jsonb", False, note="Типизированный ограниченный снимок InventoryReceiptArguments (decimal как строка, без raw inbound/model)", check="(jsonb_typeof(arguments_json) = 'object' AND octet_length(arguments_json::text) <= 16384 AND arguments_json ?& ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn'] AND (arguments_json - ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn']) = '{}'::jsonb AND jsonb_typeof(arguments_json -> 'originalName') = 'string' AND btrim(arguments_json ->> 'originalName') <> '' AND jsonb_typeof(arguments_json -> 'amount') = 'string' AND (arguments_json ->> 'amount') ~ '^-?[0-9]+(\\.[0-9]+)?$' AND jsonb_typeof(arguments_json -> 'unit') = 'string' AND btrim(arguments_json ->> 'unit') <> '' AND (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'null' OR (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'string' AND (arguments_json ->> 'canonicalIngredientId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(arguments_json ->> 'canonicalIngredientId') <> '00000000-0000-0000-0000-000000000000')) AND (jsonb_typeof(arguments_json -> 'ingredientKind') = 'null' OR (jsonb_typeof(arguments_json -> 'ingredientKind') = 'string' AND btrim(arguments_json ->> 'ingredientKind') <> '')) AND (jsonb_typeof(arguments_json -> 'purchasedOn') = 'null' OR (jsonb_typeof(arguments_json -> 'purchasedOn') = 'string' AND (arguments_json ->> 'purchasedOn') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'))) IS TRUE"),
      col("idempotency_key", "text", False, note="Глобально уникальный нормализованный серверный ключ (1..256 UTF-8 байт)", check="btrim(idempotency_key) <> '' AND idempotency_key = btrim(idempotency_key) AND octet_length(idempotency_key) BETWEEN 1 AND 256"),
      enum("execution_state", "Prepared|Executing|CommitOutcomeUnknown|Succeeded|Failed", note="Состояние выполнения команды прихода"),
      enum("delivery_state", "NotReady|Pending|Delivering|Failed|Delivered", note="Состояние доставки подтверждения"),
      instant("lease_until", True, note="UTC срок аренды; только при Executing или Delivering"),
      col("receipt_result_json", "jsonb", True, note="Типизированный снимок RecordInventoryReceiptResult; только при Succeeded", check="receipt_result_json IS NULL OR ((jsonb_typeof(receipt_result_json) = 'object' AND octet_length(receipt_result_json::text) <= 16384 AND receipt_result_json ?& ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed'] AND (receipt_result_json - ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed']) = '{}'::jsonb AND jsonb_typeof(receipt_result_json -> 'operationId') = 'string' AND (receipt_result_json ->> 'operationId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'operationId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryItemId') = 'string' AND (receipt_result_json ->> 'inventoryItemId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryItemId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryTransactionId') = 'string' AND (receipt_result_json ->> 'inventoryTransactionId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryTransactionId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'receivedAmount') = 'string' AND (receipt_result_json ->> 'receivedAmount') ~ '^-?[0-9]+(\\.[0-9]+)?$' AND jsonb_typeof(receipt_result_json -> 'unit') = 'string' AND btrim(receipt_result_json ->> 'unit') <> '' AND jsonb_typeof(receipt_result_json -> 'committedAt') = 'string' AND (receipt_result_json ->> 'committedAt') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})$' AND jsonb_typeof(receipt_result_json -> 'wasReplayed') = 'boolean') IS TRUE)"),
      col("command_error_json", "jsonb", True, note="Типизированный снимок CommandError; только при Failed", check="command_error_json IS NULL OR ((jsonb_typeof(command_error_json) = 'object' AND octet_length(command_error_json::text) <= 4096 AND command_error_json ?& ARRAY['kind', 'field'] AND (command_error_json - ARRAY['kind', 'field']) = '{}'::jsonb AND jsonb_typeof(command_error_json -> 'kind') = 'string' AND (command_error_json ->> 'kind') IN ('AuthenticationRequired', 'PermissionDenied', 'InvalidRequest', 'InvalidData', 'NotFound', 'Conflict') AND (jsonb_typeof(command_error_json -> 'field') = 'null' OR (jsonb_typeof(command_error_json -> 'field') = 'string' AND btrim(command_error_json ->> 'field') <> ''))) IS TRUE)"),
      col("delivery_failure_code", "varchar(40)", True, note="Безопасный код отказа доставки (delivery_failed|delivery_exception)", check="delivery_failure_code IS NULL OR delivery_failure_code IN ('delivery_failed', 'delivery_exception')")],
      rules=["Неизменяемая идентичность и аргументы первого победителя; thread_key является access fence, а не частью уникальности сообщения.",
      "DB CHECK защищает матрицу состояний, lease, payload JSONB и коды отказа с явным IS TRUE против PostgreSQL UNKNOWN; fencing token — монотонный concurrency_version."])
unique("inventory_receipt_journal", "bot_id", "bot_key", "id")
unique("inventory_receipt_journal", "bot_chat_message", "bot_key", "chat_key", "telegram_message_id")
unique("inventory_receipt_journal", "idempotency_key", "idempotency_key")
unique("inventory_receipt_journal", "bot_primary_update", "bot_key", "primary_update_id")
check("inventory_receipt_journal", "value_id", "id <> '00000000-0000-0000-0000-000000000000'::uuid")
check("inventory_receipt_journal", "value_user_id", "user_id <> '00000000-0000-0000-0000-000000000000'::uuid")
check("inventory_receipt_journal", "timestamps", "updated_at >= created_at")
check("inventory_receipt_journal", "state_matrix", "((execution_state = 'Prepared' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Executing' AND delivery_state = 'NotReady' AND lease_until IS NOT NULL AND lease_until > updated_at AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'CommitOutcomeUnknown' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Failed' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NOT NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Succeeded' AND receipt_result_json IS NOT NULL AND command_error_json IS NULL AND ((delivery_state = 'Pending' AND lease_until IS NULL AND delivery_failure_code IS NULL) OR (delivery_state = 'Delivering' AND lease_until IS NOT NULL AND lease_until > updated_at AND delivery_failure_code IS NULL) OR (delivery_state = 'Failed' AND lease_until IS NULL AND delivery_failure_code IS NOT NULL) OR (delivery_state = 'Delivered' AND lease_until IS NULL AND delivery_failure_code IS NULL)))) IS TRUE")
table(m, "inventory_receipt_journal_update", "Сопоставление каждого Telegram update_id (включая первичный) записи журнала того же бота", [
      col("bot_key", "text", False, note="Непустой обрезанный ключ бота", check="btrim(bot_key) <> '' AND bot_key = btrim(bot_key)"),
      col("update_id", "bigint", False, note="Положительный Telegram update_id", check="update_id > 0"),
      col("journal_id", "uuid", False, note="Непустой UUID записи журнала", check="journal_id <> '00000000-0000-0000-0000-000000000000'::uuid")],
      owned=False, mutable=False,
      rules=["Композитный FK (bot_key, journal_id) гарантирует привязку алиаса только к записи того же бота."])
TABLES["inventory_receipt_journal_update"]["columns"] = [c for c in TABLES["inventory_receipt_journal_update"]["columns"] if c["name"] != "id"]
TABLES["inventory_receipt_journal_update"]["pk"] = ["bot_key", "update_id"]
fk("inventory_receipt_journal_update", ["bot_key", "journal_id"], "inventory_receipt_journal", ["bot_key", "id"], suffix="journal")

# Generic stores are designed now; parsers and shopping are later delivery work.
m = "08-stores"
later = "Позже: магазины/покупки"
table(m, "store", "Абстрактный магазин; парсер выбирается кодом", [text("key"), text("name"), text("base_url"),
      col("default_currency", "char(3)", check="default_currency ~ '^[A-Z]{3}$'"), text("region", True), boolean("is_active", "true")], owned=False, archived=True, phase=later)
unique("store", "key", "key")
table(m, "store_offer", "Конкретная упаковка магазина, без глобального Product/Manufacturer", [uid("store_id"), uid("canonical_ingredient_id", True),
      text("source_key", True), text("original_name"), text("url"), *amount("package_"), *properties(),
      *[num(k, minimum=0, sql_type="numeric(18,4)") for k in ["regular_price", "current_price", "price_whole", "price_milled"]],
      col("currency", "char(3)", check="currency ~ '^[A-Z]{3}$'"), boolean("in_stock"),
      enum("mapping_status", "Mapped|NeedsReview|Unmapped"), boolean("mapping_confirmed", "false"), instant("last_seen_at", True),
      instant("last_successful_update_at", True), instant("missing_since", True)], owned=False, archived=True, phase=later,
      rules=["Подтверждённая mapping не меняется парсером; Names не уникальны. Unmapped/NeedsReview не участвуют в рекомендациях.",
      "URL может изменяться у той же записи; исчезновение страницы и InStock=false различаются. Нормализованная цена/кг только производная."])
index("store_offer", "source_key", "store_id", "source_key", where="source_key IS NOT NULL", unique=True, purpose="Стабильная идентичность предложения внутри магазина")
index("store_offer", "active_url", "store_id", "url", where="archived_at IS NULL", unique=True, purpose="Не дублировать активную страницу")
check("store_offer", "mapping", "(mapping_status <> 'Mapped' OR canonical_ingredient_id IS NOT NULL) AND (mapping_status <> 'Unmapped' OR canonical_ingredient_id IS NULL) AND (NOT mapping_confirmed OR mapping_status = 'Mapped')")
table(m, "store_offer_history", "История только существенных изменений цены/наличия", [uid("store_offer_id"), instant("observed_at"),
      *[num(k, minimum=0, sql_type="numeric(18,4)") for k in ["regular_price", "current_price", "price_whole", "price_milled"]],
      col("currency", "char(3)", check="currency ~ '^[A-Z]{3}$'"), boolean("in_stock")], owned=False, mutable=False, phase=later)
table(m, "store_delivery_rule", "Простой диапазон subtotal и цена доставки; не движок зон", [uid("store_id"),
      num("subtotal_from", False, 0, sql_type="numeric(18,4)"), num("subtotal_to", minimum=0, sql_type="numeric(18,4)"),
      num("delivery_price", False, 0, sql_type="numeric(18,4)"), col("currency", "char(3)", check="currency ~ '^[A-Z]{3}$'"), boolean("is_active", "true")], owned=False, phase=later,
      rules=["Диапазоны внутри store/currency не пересекаются; проверяет административный сервис под блокировкой магазина."])
check("store_delivery_rule", "range", "subtotal_to IS NULL OR subtotal_to > subtotal_from")
table(m, "shopping_list", "Список и история покупки без отдельной модели Order", [uid("brew_plan_id", True), enum("status", "Draft|Open|Completed|Cancelled"),
      instant("completed_at", True), text("notes", True)], archived=True, phase=later)
table(m, "shopping_list_item", "Нужно купить и выбранный вариант упаковки; факт покупки — InventoryItem/valuation", [uid("shopping_list_id"), uid("canonical_ingredient_id", True),
      text("original_name"), *amount("required_"), uid("store_offer_id", True), integer("planned_package_count", True, 1),
      enum("grain_state", "Whole|Milled", True), enum("status", "Planned|Purchased|Unavailable|Skipped"),
      num("selected_package_amount", minimum=0), enum("selected_package_unit", "g|ml|each", True),
      num("selected_package_price", minimum=0, sql_type="numeric(18,4)"), col("selected_currency", "char(3)", True, check="selected_currency ~ '^[A-Z]{3}$'"),
      instant("purchased_at", True), text("notes", True)], phase=later,
      rules=["Фактическая покупка создаёт целые InventoryItem с initial_amount и valuation. Actual purchased amount — сумма пакетов, а не RequiredAmount."])

# Knowledge attribution first, chunk retrieval/sharing/files later.
m = "09-knowledge-sharing"
table(m, "knowledge_document", "Глобальный источник: справочник, книга, документ", [text("key"), text("title"),
      enum("kind", "MarkdownGuide|Book|Article|Manufacturer|Other"), uid("current_version_id", True), boolean("is_active", "true")], owned=False)
unique("knowledge_document", "key", "key")
table(m, "knowledge_document_version", "Неизменяемая редакция и происхождение источника", [uid("document_id"), text("edition"), digest("content_hash"),
      text("title"), text("author", True), text("url", True), text("source_locator", True), text("git_revision", True),
      text("content_text", True), instant("verified_at", True)], owned=False, mutable=False,
      rules=["Для Markdown source_locator — относительный путь, git_revision фиксирует редакцию. Не выдумывать книгу/ссылку.",
      "Отсутствие доступного проверенного содержания не разрешает приписывать источнику ответ."])
unique("knowledge_document_version", "content", "document_id", "content_hash")
check("knowledge_document_version", "content_location", "content_text IS NOT NULL OR source_locator IS NOT NULL OR url IS NOT NULL")
table(m, "knowledge_chunk", "Неизменяемый фрагмент глобального источника; полнотекстовый поиск", [uid("document_version_id"), integer("position"),
      text("text"), text("locator", True), digest("content_hash"), col("search_text", "tsvector", note="GENERATED ALWAYS AS (to_tsvector('simple'::regconfig, text)) STORED")], owned=False, mutable=False, phase="Позже: RAG")
unique("knowledge_chunk", "position", "document_version_id", "position")
table(m, "answer_source", "Происхождение конкретной части ответа", [uid("message_id"), integer("position"),
      enum("kind", "Markdown|Rag|ModelGeneral"), uid("document_version_id", True), uid("chunk_id", True),
      text("locator", True), text("claim_label", True), num("retrieval_score"), instant("expires_at")], mutable=False,
      rules=["Для ModelGeneral ссылки NULL. Markdown требует реальную document-version; Rag — реальный chunk той же версии.",
      "Trace можно очищать примерно через 30 дней; сами источники остаются. Ошибка удаления trace не меняет домен."])
unique("answer_source", "position", "user_id", "message_id", "position")
check("answer_source", "source", "(kind = 'ModelGeneral' AND document_version_id IS NULL AND chunk_id IS NULL) OR (kind = 'Markdown' AND document_version_id IS NOT NULL AND chunk_id IS NULL) OR (kind = 'Rag' AND document_version_id IS NOT NULL AND chunk_id IS NOT NULL)")
for target in ["recipe", "brew_session"]:
    fields = [uid(target + "_id"), col("token_digest", "bytea", check="octet_length(token_digest) = 32"), instant("expires_at"), instant("revoked_at", True)]
    if target == "recipe":
        fields += [uid("recipe_version_id")]
    table(m, target + "_share", "Будущий случайный публичный токен с ограниченным сроком", fields, phase="Позже: sharing",
          rules=["Хранится SHA-256 токена; публичный ответ — отдельная allowlist-проекция без внутренних IDs, цен, склада и private notes."])
    unique(target + "_share", "token", "token_digest")
    check(target + "_share", "expiry", "expires_at > created_at")
table(m, "asset", "Метаданные пользовательского файла; файл вне PostgreSQL", [text("storage_key"),
      enum("kind", "Label|Qr|BrewImage|Other"), text("mime_type"), integer("size_bytes", minimum=0, sql_type="bigint"),
      digest("content_hash"), uid("recipe_id", True), uid("brew_session_id", True)], archived=True, phase="Позже: файлы")
unique("asset", "storage", "storage_key")

for t in ["store", "store_offer", "store_offer_history"]:
    TABLES[t]["phase"] = "Первый выпуск: только модель; парсеры позже"
for c in TABLES["knowledge_chunk"]["columns"]:
    if c["name"] == "search_text":
        c["generated"] = "to_tsvector('simple'::regconfig, text)"
        c["note"] = "Хранимая generated-колонка; не вводится клиентом"

# Draft plan edits create immutable revisions, so old calculation inputs remain typed/resolvable.
table("04-recipes-plans", "brew_plan_revision", "Неизменяемый снимок адаптированного плана; новая правка — новая ревизия", [
      uid("brew_plan_id"), uid("source_recipe_version_id"), integer("revision_number", minimum=1), text("name_snapshot"),
      *targets(), uid("beer_style_id", True), uid("calculation_policy_id", True), uid("operation_id")], mutable=False,
      rules=["После вставки не изменяется. Старт замораживает указатель BrewPlan.frozen_revision_id; новая версия Recipe на него не влияет."])
unique("brew_plan_revision", "revision", "user_id", "brew_plan_id", "revision_number")
removed = {c["name"] for c in targets()} | {"beer_style_id", "calculation_policy_id"}
TABLES["brew_plan"]["columns"] = [c for c in TABLES["brew_plan"]["columns"] if c["name"] not in removed]
TABLES["brew_plan"]["checks"] = [c for c in TABLES["brew_plan"]["checks"] if not any(re.search(r"\b" + n + r"\b", c["expression"]) for n in removed)]
TABLES["brew_plan"]["columns"] += [uid("current_revision_id"), uid("frozen_revision_id", True)]
check("brew_plan", "frozen_revision", "(frozen_at IS NULL) = (frozen_revision_id IS NULL) AND (frozen_revision_id IS NULL OR frozen_revision_id = current_revision_id)")
for t in ["brew_plan_ingredient", "brew_plan_step", "brew_plan_equipment", "brew_plan_water", "brew_plan_water_addition"]:
    TABLES[t]["columns"] += [uid("plan_revision_id")]
    TABLES[t]["columns"] = [c for c in TABLES[t]["columns"] if c["name"] not in {"updated_at", "concurrency_version"}]
    TABLES[t]["checks"] = [c for c in TABLES[t]["checks"] if "concurrency_version" not in c["expression"]]
    TABLES[t]["mutable"] = False
    TABLES[t]["rules"].append("Строка принадлежит неизменяемой ревизии плана; правка черновика создаёт новый комплект строк.")
    for u in TABLES[t]["unique"]:
        if "brew_plan_id" in u["columns"]:
            u["columns"].insert(u["columns"].index("brew_plan_id") + 1, "plan_revision_id")
for t in ["inventory_reservation", "brew_session", "brew_session_step", "brew_ingredient_usage", "brew_equipment_use", "brew_calculation"]:
    TABLES[t]["columns"] += [uid("plan_revision_id")]
TABLES["brew_session"]["columns"] += [
    uid("boil_step_id", True, note="Явно выбранный фактический шаг кипячения этой варки; может отсутствовать"),
    uid("mash_in_step_id", True, note="Явно выбранный фактический шаг затирания (mash-in) этой варки; может отсутствовать"),
    uid("mash_out_step_id", True, note="Явно выбранный фактический шаг мэш-аута (78 °C, йодная проба) этой варки; может отсутствовать"),
    uid("gravity_check_step_id", True, note="Явно выбранный фактический шаг окончания охлаждения или перелива для контроля плотности; может отсутствовать"),
]
boil_step_version_col = integer("boil_step_version", True, 1, sql_type="bigint", note="Неизменяемый снимок concurrency_version шага кипячения в ActualResult")
check("brew_calculation", "value_boil_step_version", boil_step_version_col.pop("check"))
boil_step_status_col = enum("boil_step_status", "Pending|Active|Completed|Skipped|Cancelled", True, note="Неизменяемый снимок статуса шага кипячения в ActualResult")
check("brew_calculation", "value_boil_step_status", boil_step_status_col.pop("check"))
TABLES["brew_calculation"]["columns"] += [
    uid("boil_step_id", True, note="Неизменяемый снимок ID выбранного шага кипячения в ActualResult"),
    boil_step_version_col,
    boil_step_status_col,
    instant("boil_started_at", True, note="UTC; timestamptz; неизменяемый снимок фактического начала кипячения"),
    instant("boil_ended_at", True, note="UTC; timestamptz; неизменяемый снимок фактического окончания кипячения"),
]
check("brew_calculation", "boil_step_snapshot",
      "(boil_step_id IS NULL AND boil_step_version IS NULL AND boil_step_status IS NULL AND boil_started_at IS NULL AND boil_ended_at IS NULL) OR (scope = 'ActualResult' AND brew_session_id IS NOT NULL AND boil_step_id IS NOT NULL AND boil_step_version IS NOT NULL AND boil_step_status IS NOT NULL AND (boil_started_at IS NULL OR boil_ended_at IS NULL OR boil_started_at <= boil_ended_at))")
for c in TABLES["canonical_ingredient"]["columns"]:
    c.pop("check", None)

# Foreign keys. Composite owner/context anchors are material constraints, not comments.
for t in list(TABLES.values()):
    if t["owned"]:
        fk(t["name"], "user_id", "app_user")

simple = {
    "user_settings": {"default_density_device_id": "measurement_device"},
    "telegram_access": {"changed_by_user_id": "app_user"},
    "domain_operation": {"source_message_id": "conversation_message", "confirmation_source_message_id": "conversation_message", "target_plan_id": "brew_plan", "target_session_id": "brew_session", "candidate_recipe_version_id": "recipe_version", "candidate_measurement_revision_id": "measurement_revision", "candidate_usage_revision_id": "brew_usage_revision"},
    "operation_expectation": {"operation_id": "domain_operation"},
    "operation_stock_line": {"operation_id": "domain_operation", "inventory_item_id": "inventory_item"},
    "operation_plan_impact": {"operation_id": "domain_operation", "reservation_id": "inventory_reservation"},
    "domain_audit": {"operation_id": "domain_operation"},
    "canonical_ingredient": {"parent_id": "canonical_ingredient"},
    "canonical_ingredient_tag": {"canonical_ingredient_id": "canonical_ingredient", "tag_id": "ingredient_tag"},
    "beer_style": {"source_document_version_id": "knowledge_document_version"},
    "ingredient_reference": {"canonical_ingredient_id": "canonical_ingredient", "source_document_version_id": "knowledge_document_version"},
    "calculation_policy": {"source_document_version_id": "knowledge_document_version"},
    "equipment_power": {"equipment_id": "equipment"},
    "equipment_performance": {"equipment_id": "equipment", "decision_operation_id": "domain_operation"},
    "measurement_device": {"equipment_id": "equipment"},
    "water_profile": {"source_document_version_id": "knowledge_document_version"},
    "recipe_version": {"recipe_id": "recipe", "beer_style_id": "beer_style", "calculation_policy_id": "calculation_policy", "proposal_operation_id": "domain_operation"},
    "recipe_ingredient": {"recipe_version_id": "recipe_version", "canonical_ingredient_id": "canonical_ingredient"},
    "recipe_step": {"recipe_version_id": "recipe_version"},
    "brew_plan": {"source_recipe_version_id": "recipe_version"},
    "brew_plan_revision": {"beer_style_id": "beer_style", "calculation_policy_id": "calculation_policy", "operation_id": "domain_operation"},
    "brew_plan_ingredient": {"canonical_ingredient_id": "canonical_ingredient", "unmapped_package_id": "inventory_item", "ingredient_reference_id": "ingredient_reference"},
    "brew_plan_equipment": {"brew_plan_id": "brew_plan", "equipment_id": "equipment"},
    "brew_plan_water": {"brew_plan_id": "brew_plan", "water_profile_id": "water_profile"},
    "inventory_item": {"canonical_ingredient_id": "canonical_ingredient", "shopping_list_item_id": "shopping_list_item"},
    "inventory_valuation": {"inventory_item_id": "inventory_item", "operation_id": "domain_operation"},
    "inventory_transaction": {"inventory_item_id": "inventory_item", "operation_id": "domain_operation"},
    "inventory_reservation": {"canonical_ingredient_id": "canonical_ingredient", "inventory_item_id": "inventory_item"},
    "reservation_event": {"reservation_id": "inventory_reservation", "operation_id": "domain_operation"},
    "inventory_mapping_event": {"inventory_item_id": "inventory_item", "old_canonical_id": "canonical_ingredient", "new_canonical_id": "canonical_ingredient", "operation_id": "domain_operation"},
    "ingredient_stock_policy": {"canonical_ingredient_id": "canonical_ingredient"},
    "brew_session": {"brew_plan_id": "brew_plan"},
    "brew_ingredient_usage": {"inventory_item_id": "inventory_item", "canonical_ingredient_id": "canonical_ingredient"},
    "brew_usage_revision": {"operation_id": "domain_operation", "canonical_at_use_id": "canonical_ingredient", "valuation_id": "inventory_valuation"},
    "calculation_usage_input": {"canonical_at_calculation_id": "canonical_ingredient", "ingredient_reference_id": "ingredient_reference"},
    "usage_ledger_allocation": {"operation_id": "domain_operation"},
    "brew_measurement": {"brew_session_id": "brew_session"},
    "measurement_revision": {"operation_id": "domain_operation", "device_id": "measurement_device"},
    "brew_measurement_selection": {"operation_id": "domain_operation"},
    "brew_calculation": {"brew_plan_id": "brew_plan", "calculation_policy_id": "calculation_policy"},
    "brew_event": {"brew_session_id": "brew_session", "operation_id": "domain_operation"},
    "brew_equipment_use": {"equipment_id": "equipment"},
    "packaging_entry": {"brew_session_id": "brew_session", "operation_id": "domain_operation"},
    "telegram_inbox": {"verified_user_id": "app_user"},
    "conversation": {"identity_id": "user_identity", "active_plan_id": "brew_plan", "active_session_id": "brew_session"},
    "conversation_message": {"conversation_id": "conversation", "inbox_id": "telegram_inbox", "brew_plan_id": "brew_plan", "brew_session_id": "brew_session"},
    "tool_execution": {"conversation_id": "conversation", "message_id": "conversation_message", "operation_id": "domain_operation"},
    "notification": {"brew_plan_id": "brew_plan", "brew_session_id": "brew_session"},
    "notification_delivery": {"identity_id": "user_identity"},
    "notification_delivery_item": {"delivery_id": "notification_delivery", "notification_id": "notification"},
    "telegram_reply_outbox": {"message_id": "conversation_message", "receipt_journal_id": "inventory_receipt_journal"},
    "store_offer": {"store_id": "store", "canonical_ingredient_id": "canonical_ingredient"},
    "store_offer_history": {"store_offer_id": "store_offer"},
    "store_delivery_rule": {"store_id": "store"},
    "shopping_list": {"brew_plan_id": "brew_plan"},
    "shopping_list_item": {"shopping_list_id": "shopping_list", "canonical_ingredient_id": "canonical_ingredient", "store_offer_id": "store_offer"},
    "knowledge_document_version": {"document_id": "knowledge_document"},
    "knowledge_chunk": {"document_version_id": "knowledge_document_version"},
    "answer_source": {"message_id": "conversation_message", "document_version_id": "knowledge_document_version"},
    "recipe_share": {"recipe_id": "recipe"},
    "brew_session_share": {"brew_session_id": "brew_session"},
    "asset": {"recipe_id": "recipe", "brew_session_id": "brew_session"},
}
for t, links in simple.items():
    for key, peer in links.items():
        fk(t, key, peer)

fk("recipe", "copied_from_recipe_id", "recipe", cross_owner=True)
for key, peer in [("existing_usage_id", "brew_ingredient_usage"), ("existing_transaction_id", "inventory_transaction")]:
    fk("operation_stock_line", ["user_id", "inventory_item_id", key], peer, ["user_id", "inventory_item_id", "id"])
fk("recipe", ["user_id", "id", "current_version_id"], "recipe_version", ["user_id", "recipe_id", "id"])
fk("recipe_version", ["user_id", "recipe_id", "parent_version_id"], "recipe_version", ["user_id", "recipe_id", "id"])
fk("inventory_item", ["user_id", "id", "current_valuation_id"], "inventory_valuation", ["user_id", "inventory_item_id", "id"])
fk("inventory_transaction", ["user_id", "inventory_item_id", "correction_of_id"], "inventory_transaction", ["user_id", "inventory_item_id", "id"])
fk("brew_plan_revision", ["user_id", "brew_plan_id", "source_recipe_version_id"], "brew_plan", ["user_id", "id", "source_recipe_version_id"])
fk("brew_plan", ["user_id", "id", "current_revision_id"], "brew_plan_revision", ["user_id", "brew_plan_id", "id"], deferrable=True)
fk("brew_plan", ["user_id", "id", "frozen_revision_id"], "brew_plan_revision", ["user_id", "brew_plan_id", "id"])
for t in ["brew_plan_equipment", "brew_plan_water", "brew_plan_water_addition", "inventory_reservation"]:
    fk(t, ["user_id", "brew_plan_id", "plan_revision_id"], "brew_plan_revision", ["user_id", "brew_plan_id", "id"])
fk("brew_session", ["user_id", "brew_plan_id", "plan_revision_id"], "brew_plan", ["user_id", "id", "frozen_revision_id"])
for t in ["equipment_performance", "brew_plan_equipment"]:
    fk(t, ["user_id", "equipment_id", "power_id"], "equipment_power", ["user_id", "equipment_id", "id"])
for t in ["recipe_step"]:
    for key, peer in [("parent_step_id", t), ("ingredient_id", "recipe_ingredient")]:
        fk(t, ["user_id", "recipe_version_id", key], peer, ["user_id", "recipe_version_id", "id"])
for t in ["brew_plan_ingredient", "brew_plan_step"]:
    fk(t, ["user_id", "brew_plan_id", "plan_revision_id", "source_recipe_version_id"], "brew_plan_revision", ["user_id", "brew_plan_id", "id", "source_recipe_version_id"])
    key, peer = ("source_ingredient_id", "recipe_ingredient") if t.endswith("ingredient") else ("source_step_id", "recipe_step")
    fk(t, ["user_id", "source_recipe_version_id", key], peer, ["user_id", "recipe_version_id", "id"])
for key, peer in [("parent_step_id", "brew_plan_step"), ("ingredient_id", "brew_plan_ingredient")]:
    fk("brew_plan_step", ["user_id", "brew_plan_id", "plan_revision_id", key], peer, ["user_id", "brew_plan_id", "plan_revision_id", "id"])
for key, peer in [("water_group_id", "brew_plan_water"), ("ingredient_id", "brew_plan_ingredient")]:
    fk("brew_plan_water_addition", ["user_id", "brew_plan_id", "plan_revision_id", key], peer, ["user_id", "brew_plan_id", "plan_revision_id", "id"])
fk("inventory_reservation", ["user_id", "brew_plan_id", "plan_revision_id", "plan_ingredient_id"], "brew_plan_ingredient", ["user_id", "brew_plan_id", "plan_revision_id", "id"])
for t in ["brew_session_step", "brew_ingredient_usage", "brew_equipment_use"]:
    fk(t, ["user_id", "brew_plan_id", "plan_revision_id", "brew_session_id"], "brew_session", ["user_id", "brew_plan_id", "plan_revision_id", "id"])
for t, key, peer in [("brew_session_step", "plan_step_id", "brew_plan_step"), ("brew_ingredient_usage", "plan_ingredient_id", "brew_plan_ingredient"), ("brew_equipment_use", "plan_equipment_id", "brew_plan_equipment")]:
    fk(t, ["user_id", "brew_plan_id", "plan_revision_id", key], peer, ["user_id", "brew_plan_id", "plan_revision_id", "id"])
fk("brew_session_step", ["user_id", "brew_session_id", "parent_step_id"], "brew_session_step", ["user_id", "brew_session_id", "id"])
for t, parent, childkey in [("brew_usage_revision", "brew_ingredient_usage", "usage_id"), ("measurement_revision", "brew_measurement", "measurement_id")]:
    fk(t, ["user_id", "brew_session_id", childkey], parent, ["user_id", "brew_session_id", "id"])
    fk(parent, ["user_id", "id", "current_revision_id"], t, ["user_id", childkey, "id"])
for key, peer, targetkey in [("usage_id", "brew_ingredient_usage", "id"), ("transaction_id", "inventory_transaction", "id"), ("reverses_id", "usage_ledger_allocation", "id")]:
    fk("usage_ledger_allocation", ["user_id", "inventory_item_id", key], peer, ["user_id", "inventory_item_id", targetkey])
for t, key, peer in [("measurement_correction", "measurement_revision_id", "measurement_revision"), ("measurement_correction", "original_extract_revision_id", "measurement_revision"),
                     ("measurement_revision", "step_id", "brew_session_step"),
                     ("brew_measurement_selection", "measurement_id", "brew_measurement"), ("brew_event", "step_id", "brew_session_step"),
                     ("brew_event", "usage_id", "brew_ingredient_usage"), ("brew_event", "measurement_id", "brew_measurement"),
                     ("brew_equipment_use", "end_event_id", "brew_event"), ("notification", "step_id", "brew_session_step")]:
    fk(t, ["user_id", "brew_session_id", key], peer, ["user_id", "brew_session_id", "id"])
check("notification", "step_session", "step_id IS NULL OR brew_session_id IS NOT NULL")
fk("notification", ["user_id", "brew_plan_id", "brew_session_id"], "brew_session", ["user_id", "brew_plan_id", "id"])
check("notification", "session_plan", "brew_session_id IS NULL OR brew_plan_id IS NOT NULL")
check("notification", "checkpoint_target", "(kind <> 'WaterSalts' OR (brew_session_id IS NOT NULL AND step_id IS NULL)) AND (kind NOT IN ('BoilGravity', 'FinalWortGravity', 'IodineTest') OR step_id IS NOT NULL)")
fk("brew_calculation", ["user_id", "brew_plan_id", "plan_revision_id"], "brew_plan_revision", ["user_id", "brew_plan_id", "id"])
fk("brew_calculation", ["user_id", "brew_plan_id", "plan_revision_id", "brew_session_id"], "brew_session", ["user_id", "brew_plan_id", "plan_revision_id", "id"])
fk("brew_plan", ["user_id", "id", "current_revision_id", "current_calculation_id"], "brew_calculation", ["user_id", "brew_plan_id", "plan_revision_id", "id"])
fk("brew_session", ["user_id", "id", "current_calculation_id"], "brew_calculation", ["user_id", "brew_session_id", "id"])
fk("brew_session", ["user_id", "id", "boil_step_id"], "brew_session_step", ["user_id", "brew_session_id", "id"])
fk("brew_session", ["user_id", "id", "mash_in_step_id"], "brew_session_step", ["user_id", "brew_session_id", "id"])
fk("brew_session", ["user_id", "id", "mash_out_step_id"], "brew_session_step", ["user_id", "brew_session_id", "id"])
fk("brew_session", ["user_id", "id", "gravity_check_step_id"], "brew_session_step", ["user_id", "brew_session_id", "id"])
fk("brew_calculation", ["user_id", "brew_session_id", "boil_step_id"], "brew_session_step", ["user_id", "brew_session_id", "id"])
for kind, peer in [("usage", "brew_usage_revision"), ("measurement", "measurement_revision")]:
    t = "calculation_" + kind + "_input"
    fk(t, ["user_id", "brew_session_id", "calculation_id"], "brew_calculation", ["user_id", "brew_session_id", "id"])
    fk(t, ["user_id", "brew_session_id", kind + "_revision_id"], peer, ["user_id", "brew_session_id", "id"])
fk("calculation_measurement_input", ["user_id", "measurement_revision_id", "correction_id"], "measurement_correction", ["user_id", "measurement_revision_id", "id"])
fk("knowledge_document", ["id", "current_version_id"], "knowledge_document_version", ["document_id", "id"])
fk("answer_source", ["document_version_id", "chunk_id"], "knowledge_chunk", ["document_version_id", "id"])
fk("recipe_share", ["user_id", "recipe_id", "recipe_version_id"], "recipe_version", ["user_id", "recipe_id", "id"])

# Row-local checks: paired optional values, finite numeric fields, reasonable ranges.
for t in TABLES.values():
    cols = {c["name"]: c for c in t["columns"]}
    for prefix in ["", "required_", "initial_", "package_"]:
        a, u = prefix + "amount", prefix + "unit"
        if a in cols and u in cols:
            check(t["name"], prefix + "count", f"{u} <> 'each' OR {a} = trunc({a})")
    for lo, hi in [("temperature_min_c", "temperature_max_c"), ("ph_min", "ph_max"),
                   ("working_min_ml", "working_max_ml"), ("og_brix_min", "og_brix_max"), ("fg_brix_min", "fg_brix_max"),
                   ("abv_percent_min", "abv_percent_max"), ("ibu_min", "ibu_max"), ("color_ebc_min", "color_ebc_max")]:
        if lo in cols and hi in cols:
            check(t["name"], lo + "_range", f"{lo} IS NULL OR {hi} IS NULL OR {lo} <= {hi}")
    for ion in ["ca", "mg", "na", "cl", "so4", "hco3"]:
        for prefix in ["", "target_"]:
            lo, hi = prefix + ion + "_min_ppm", prefix + ion + "_max_ppm"
            if lo in cols:
                check(t["name"], lo + "_range", f"{lo} IS NULL OR {hi} IS NULL OR {lo} <= {hi}")
    if "target_volume_ml" in cols:
        check(t["name"], "volume_basis", "(target_volume_ml IS NULL) = (target_volume_basis IS NULL)")
    if "efficiency_percent" in cols:
        check(t["name"], "efficiency_basis", "(efficiency_percent IS NULL) = (efficiency_basis IS NULL)")
    if "parent_step_id" in cols:
        check(t["name"], "not_self", "parent_step_id IS NULL OR parent_step_id <> id")
    if "density_g_per_ml" in cols:
        check(t["name"], "density_positive", "density_g_per_ml IS NULL OR density_g_per_ml > 0")
    if "extract_percent" in cols:
        check(t["name"], "extract_basis", "extract_percent IS NULL OR extract_basis IS NOT NULL")
    if "concentration_percent" in cols:
        check(t["name"], "concentration_basis", "concentration_percent IS NULL OR concentration_basis IS NOT NULL")
check("inventory_item", "current_count", "initial_unit <> 'each' OR current_amount = trunc(current_amount)")
check("inventory_item", "initial_positive", "initial_amount > 0")
check("inventory_item", "open_date", "opened_on IS NULL OR package_state = 'Open'")
check("inventory_reservation", "count", "required_unit <> 'each' OR (fulfilled_amount = trunc(fulfilled_amount) AND reserved_amount = trunc(reserved_amount))")
check("recipe", "saved_current", "state <> 'Saved' OR current_version_id IS NOT NULL")
for t, field in [("recipe_ingredient", "amount"), ("brew_plan_ingredient", "amount"), ("inventory_reservation", "required_amount"),
                 ("store_offer", "package_amount"), ("shopping_list_item", "required_amount"), ("packaging_entry", "nominal_volume_ml")]:
    check(t, "positive_quantity", field + " > 0")

# Read/worker indexes. FK-support indexes are filled in only when no existing key covers lookup.
index("canonical_ingredient", "name_prefix", "lower(name) text_pattern_ops", purpose="Точное/префиксное имя; не обещает fuzzy-поиск")
index("canonical_ingredient", "aliases", "aliases", method="gin", purpose="Точное попадание в text[]; insensitive fallback проверяет код")
index("inventory_item", "active_canonical", "user_id", "canonical_ingredient_id", "initial_unit", "id", where="archived_at IS NULL", purpose="Физический остаток по ингредиенту и размерности")
index("inventory_item", "open_choice", "user_id", "canonical_ingredient_id", "best_before", "opened_on", "id", where="archived_at IS NULL AND package_state = 'Open' AND current_amount > 0", purpose="Кандидаты открытых упаковок, включая неизвестную дату открытия; срок на дату операции проверяет код")
index("inventory_transaction", "history", "user_id", "inventory_item_id", "created_at DESC", "id", purpose="История упаковки с устойчивой пагинацией")
index("inventory_reservation", "active_requirement", "user_id", "canonical_ingredient_id", "required_unit", "brew_plan_id", where="status = 'Active'", purpose="Чужие резервы и общая доступность")
index("inventory_reservation", "active_package", "user_id", "inventory_item_id", where="status = 'Active' AND inventory_item_id IS NOT NULL", purpose="Резервы конкретной несопоставленной упаковки")
for t in ["recipe", "brew_plan", "brew_session", "equipment"]:
    keys = ["user_id"] + (["status"] if t in ["brew_plan", "brew_session"] else []) + ["updated_at DESC", "id"]
    index(t, "viewer", *keys, where="archived_at IS NULL", purpose="Изолированные списки viewer")
index("brew_plan", "schedule", "user_id", "scheduled_on DESC", "scheduled_at DESC", "id", where="status IN ('Draft', 'Planned')", purpose="Поздние планы по известной дате; NULL/равные даты уточняет код")
index("brew_calculation", "history", "user_id", "brew_session_id", "scope", "created_at DESC", "id DESC", purpose="История расчётов сессии с устойчивой пагинацией")
index("measurement_revision", "density_date", "user_id", "brew_session_id", "observed_on", "created_at", "id", purpose="Серия дат, несколько показаний в день; только current-ревизии выбирает query")
index("brew_event", "timeline", "user_id", "brew_session_id", "created_at", "id", purpose="Полная история записи событий, без выдуманного occurred_at")
index("brew_equipment_use", "occupied", "user_id", "equipment_id", "started_at", where="ended_at IS NULL", purpose="Предупреждение о занятости; не запрет пересечения")
index("conversation_message", "context", "user_id", "conversation_id", "created_at DESC", "id", purpose="Ограниченная выборка контекста")
index("notification", "owner_due", "user_id", "status", "planned_at", "id", purpose="Предметные просроченные напоминания пользователя")
index("notification", "due", "planned_at", "id", where="status = 'Pending'", purpose="Глобальный планировщик: due-очередь")
index("notification_delivery", "work", "not_before", "id", where="status IN ('Pending', 'Retry', 'InFlight')", purpose="Outbox lease/retry worker")
index("telegram_inbox", "work", "status", "lease_until", "created_at", "id", purpose="Повтор обработки после падения worker")
index("telegram_reply_outbox", "work", "status", "lease_until", "created_at", "id", purpose="Планирование и повтор доставки приватных ответов Telegram")
index("telegram_reply_outbox", "receipt_journal", "receipt_journal_id", where="receipt_journal_id IS NOT NULL", unique=True, purpose="Один durable outbox на одну запись журнала прихода склада")
index("ai_quota_reservation", "usage_day", "user_id", "usage_day", "resource", purpose="Подсчёт дневного использования квоты по владельцу, дню и ресурсу")
index("inventory_receipt_journal_update", "journal", "bot_key", "journal_id", purpose="FK lookup/join: inventory_receipt_journal")
index("domain_operation", "pending", "user_id", "expires_at", "id", where="status = 'AwaitingConfirmation'", purpose="Ожидающие подтверждения и expiration")
index("domain_audit", "entity", "user_id", "entity_kind", "entity_id", "created_at", "id", purpose="История доменной сущности")
index("tool_execution", "retention", "expires_at", "id", purpose="Независимое удаление истёкших трасс")
index("answer_source", "retention", "expires_at", "id", purpose="Удаление trace использования источников")
index("store_offer", "recommend", "store_id", "canonical_ingredient_id", "in_stock", "id", where="archived_at IS NULL AND mapping_status = 'Mapped'", purpose="Допустимые предложения магазина")
index("store_offer", "name", "store_id", "lower(original_name) text_pattern_ops", purpose="Поиск изменившегося URL; имя не является уникальным")
index("store_offer_history", "history", "store_offer_id", "observed_at DESC", "id", purpose="История цены/наличия")
index("knowledge_chunk", "search", "search_text", method="gin", purpose="Полнотекстовый поиск; embedding/index — отдельный последующий дизайн")

for t in TABLES.values():
    for f in t["fks"]:
        keys = f["columns"]
        unique_keys = [t["pk"]] + [u["columns"] for u in t["unique"]]
        covered = any(set(k).issubset(keys) or k[:len(keys)] == keys for k in unique_keys)
        covered |= any(not i["where"] and i["method"] == "btree" and i["keys"][:len(keys)] == keys for i in t["indexes"])
        if not covered:
            index(t["name"], "ref_" + "_".join(keys), *keys, purpose="FK lookup/join: " + f["table"])


def catalog():
    return {"schema": "brew", "status": PERSISTENCE_STATUS, "date": "2026-12-31", "migration": MIGRATION_ID,
            "database_verified": True, "verification": "verification-receipt-ack-2026-12-31.md",
            "modules": MODULES, "tables": list(TABLES.values())}
