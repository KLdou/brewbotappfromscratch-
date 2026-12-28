# Phase 2 — проверка MAJOR-08, 09, 12, 13

Источник: ExternalReview/brewbotapp_code_review.md:85,91,119,129 (аудит от 12 декабря,
точный SHA не указан). Сопоставлены код до 1b01f23, история исправлений и 914a77f.
Повторных правок в Application не требуется.

- 5.8. Описанные 50 г воспроизводятся, но требование вернуть 100 г устарело. После
  1b01f23 правило изменено в bc7ae0a. По docs/agent-tools/inventory/package-matching.md:25
  и InventoryPackageMatchEvaluator свободный общий пул равен 50 + 100 − 100 = 50 г.
  Это ограничение применяется и к заменам. Поупаковочное усечение вернуло бы 50 г
  уже зарезервированного общего запаса в свободный остаток.
- 5.9. Раньше запрос зависел от samePackages.Count > 0. После 1b01f23
  InventoryMatchingQueries:134–139 запрашивает активные резервы даже с пустым массивом
  упаковок. Незакреплённый резерв остаётся в SameCanonicalReservedAmount.
- 5.12. В 1b01f23 WaterSaltInventoryClassifier перешёл с полного вычета в каждой
  группе соли на распределение общего резерва по группам одного канонического
  ингредиента. Проверены пропорции, закрепление и превышение запаса.
- 5.13. После 1b01f23 BrewPlanAdaptationQueries:496–536 хранит остаток по паре
  ингредиент/единица и уменьшает его на покрытое количество перед следующей строкой.

Проверено по уже выполненному Release-прогону Application на базе b996407 с правками
56.3 только в Infrastructure (.artifacts/stock56/final3/trx-app/app.trx, 1307/1307):
Over_reserved_package_reduces_unified_canonical_pool_to_50g_in_same_and_substitute_pools,
Unified_pool_accounts_for_unbound_zero_stock_pinned_and_excess_reservations_without_double_counting,
Canonical_reservations_are_reported_even_when_no_same_canonical_packages_exist,
Shared_canonical_across_multiple_salt_types_partitions_canonical_reserve_without_double_counting
(4 варианта), Single_salt_type_bucket_applies_canonical_reservation_once,
PreviewAdaptationAsync_deducts_canonical_stock_pool_sequentially_for_repeated_ingredients.
