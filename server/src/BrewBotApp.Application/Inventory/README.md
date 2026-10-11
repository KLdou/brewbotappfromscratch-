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
│   ├── Ingredients/                 # Доменные структуры идентификации и ссылок на ингредиенты
│   │   └── InventoryIngredientReference.cs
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
├── Reservations/                    # Поведение: постраничный список активных резервов
│   ├── IInventoryReservationQueries.cs
│   └── InventoryReservationQueries.cs
└── Validation/                      # Валидация входных коллекций и селекторов ингредиентов
    └── InventoryIngredientSelectionValidation.cs
```

## Разделение моделей и обработчиков

1. **Поведение vs Входные модели:**
   - Папки `Packages/`, `Queries/` и `Reservations/` содержат исключительно поведенческие сервисы (`*Queries.cs`) и их интерфейсы (`I*Queries.cs`).
   - Все DTO моделей запросов размещены в `Models/Queries/` (`BrewBotApp.Application.Inventory.Models.Queries`), исключая смешивание входных структур с логикой обработчиков.
2. **Фильтры, Ингредиенты и Результаты:**
   - Модель ссылки на ингредиент `InventoryIngredientReference` изолирована в `Models/Ingredients/` (`BrewBotApp.Application.Inventory.Models.Ingredients`) и единообразно используется как во входных фильтрах списков (`Ingredients`), так и во всех выходных DTO-проекциях остатков, упаковок и резервов.
   - Фильтры репозитория и прикладных списков изолированы в `Models/Filters/` (`BrewBotApp.Application.Inventory.Models.Filters`).
   - Все проекции, агрегаты, карточки и страницы пагинации находятся в `Models/Results/` (`BrewBotApp.Application.Inventory.Models.Results`).
3. **Корневой репозиторий:**
   - `IInventoryRepository` сохраняется в корне `Inventory/` (`BrewBotApp.Application.Inventory`) как общий контракт доступа к физическому складу.

## Правило для будущих контрактов

- Все новые inventory DTO должны следовать этой структуре и размещаться строго в `Models/Filters`, `Models/Ingredients`, `Models/Queries` или `Models/Results` с соответствующими пространствами имён.
- Поведенческие классы и сценарии организуются в тематические папки обработчиков.
- Любое изменение прикладных контрактов требует обязательной синхронизации с каталогом инструментов агента по правилам [docs/agent-tools/README.md](../../../../docs/agent-tools/README.md#обязательная-синхронизация).
