# Структура контрактов и сценариев Inventory

## Организация каталогов

Подсистема `Inventory` в `BrewBotApp.Application` разделена на явные функциональные и модельные области:

```text
server/src/BrewBotApp.Application/Inventory/
├── IInventoryRepository.cs          # Корневой репозиторный контракт доступа к складским данным
├── Models/
│   ├── Filters/                     # Критерии поиска и фильтрации данных
│   │   ├── InventoryBalanceFilter.cs
│   │   ├── InventoryPackageFilter.cs
│   │   └── InventoryReservationFilter.cs
│   ├── Queries/                     # Входные DTO-запросы для прикладных сценариев
│   │   ├── InventoryCommonQuery.cs
│   │   ├── InventoryDetailedQuery.cs
│   │   └── InventoryPackageQuery.cs
│   └── Results/                     # Выходные DTO-проекции, карточки и страницы результатов
│       ├── InventoryCommonBalance.cs
│       ├── InventoryCommonPage.cs
│       ├── InventoryDetailedPage.cs
│       ├── InventoryIngredientBalance.cs
│       ├── InventoryPackageDetails.cs
│       ├── InventoryPackagePage.cs
│       ├── InventoryPackageSummary.cs
│       ├── InventoryReservationPage.cs
│       └── InventoryReservationSnapshot.cs
├── Packages/                        # Поведение: постраничный список и карточка физических упаковок
│   ├── IInventoryPackageQueries.cs
│   └── InventoryPackageQueries.cs
├── Queries/                         # Поведение: сводные и подробные остатки ингредиентов
│   ├── IInventoryQueries.cs
│   └── InventoryQueries.cs
└── Reservations/                    # Поведение: постраничный список активных резервов
    ├── IInventoryReservationQueries.cs
    └── InventoryReservationQueries.cs
```

Общая ссылка на ингредиент находится вне Inventory:
[Common/Models/Ingredients/IngredientIdentity.cs](../Common/Models/Ingredients/IngredientIdentity.cs).
Её используют складские и другие прикладные сценарии; локальную копию модели создавать не нужно.

## Разделение моделей и обработчиков

1. **Поведение vs Входные модели:**
   - Папки `Packages/`, `Queries/` и `Reservations/` содержат исключительно поведенческие сервисы (`*Queries.cs`) и их интерфейсы (`I*Queries.cs`).
   - Все DTO моделей запросов размещены в `Models/Queries/` (`BrewBotApp.Application.Inventory.Models.Queries`), исключая смешивание входных структур с логикой обработчиков.
2. **Фильтры, Ингредиенты и Результаты:**
   - Общая нейтральная модель идентичности ингредиента `IngredientIdentity` (`BrewBotApp.Application.Common.Models.Ingredients`) и валидатор входных селекторов `IngredientSelectionValidation` (`BrewBotApp.Application.Common.Validation`) вынесены в `Common/` и единообразно используются как во входных фильтрах списков (`Ingredients`), так и во всех выходных DTO-проекциях остатков, упаковок и резервов.
   - Фильтры репозитория и прикладных списков изолированы в `Models/Filters/` (`BrewBotApp.Application.Inventory.Models.Filters`).
   - Все проекции, агрегаты, карточки и страницы пагинации находятся в `Models/Results/` (`BrewBotApp.Application.Inventory.Models.Results`).
3. **Корневой репозиторий:**
   - `IInventoryRepository` сохраняется в корне `Inventory/` (`BrewBotApp.Application.Inventory`) как общий контракт доступа к физическому складу.

## Правило для будущих контрактов

- Новые inventory DTO размещаются в `Models/Filters`, `Models/Queries` или `Models/Results` с соответствующими пространствами имён. Общая идентичность ингредиента переиспользуется из `Common/Models/Ingredients`, а не дублируется внутри Inventory.
- Поведенческие классы и сценарии организуются в тематические папки обработчиков.
- Любое изменение прикладных контрактов требует обязательной синхронизации с каталогом инструментов агента по правилам [docs/agent-tools/README.md](../../../../docs/agent-tools/README.md#обязательная-синхронизация).
