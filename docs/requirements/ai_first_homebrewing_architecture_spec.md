# AI-first Homebrewing Assistant
## Functional and Data Architecture Specification

**Status:** Initial architecture specification  
**Target database:** PostgreSQL  
**Primary interfaces:** Telegram bot + lightweight Web UI  
**Architecture style:** AI-first application over explicit domain/application services  
**Purpose of this document:** Provide enough product, domain, database, AI, parser, and workflow context for an implementation agent (e.g. local Codex) to design and implement the first production-capable version without relying on the original conversation.

---

# 1. Product vision

The application is an AI-first assistant for homebrewers.

The main interaction model is conversational:

- the user asks questions in natural language;
- the assistant retrieves exact user-specific data through application tools/API;
- the assistant can perform domain actions through tools;
- static brewing knowledge is obtained through RAG;
- structured brewing data is stored in PostgreSQL;
- users primarily interact through Telegram text/voice messages;
- a lightweight Web UI is later used for convenient browsing and editing of inventory, recipes, equipment, plans, brew sessions, etc.

Examples:

> How much Magnum do I have left?

The assistant must query inventory and return the actual amount.

> I added 20 g of Magnum.

During an active brew session, the assistant records the actual addition and updates inventory.

> I want to brew 25 L of this recipe with my Easy Brew 40.

The assistant creates/adapts a BrewPlan based on recipe, equipment constraints, inventory, water profile, and target beer style.

> I need 4.5 kg of Pilsner malt. Where is it cheapest to buy?

The assistant uses mapped store offers and delivery rules to optimize the purchase.

---

# 2. Core architectural principles

## 2.1 AI is an interface/orchestrator, not the source of truth

The LLM must never directly manipulate database tables.

The LLM calls domain/application tools such as:

- `get_inventory`
- `create_brew_plan`
- `record_actual_ingredient_addition`
- `record_measurement`
- `adjust_inventory`
- `search_store_offers`
- `calculate_water_adjustment`

Application services enforce:

- validation;
- authorization;
- domain rules;
- transactional consistency;
- idempotency where needed.

The database remains the source of truth.

---

## 2.2 Structured data and RAG are separate

Use relational PostgreSQL data for facts that have defined semantics:

- canonical ingredients;
- inventory;
- store offers;
- prices;
- recipes;
- recipe steps;
- brew plans;
- actual brew sessions;
- measurements;
- equipment;
- water profiles;
- beer styles;
- shopping lists.

Use RAG for unstructured global knowledge:

- articles;
- manufacturer documentation;
- brewing guides;
- technical references;
- explanatory material.

Do not use RAG as a substitute for exact inventory/store/recipe data.

---

## 2.3 Canonicalization is central

Imported recipes and store parsers use inconsistent names.

The application must map them to a global, stable `CanonicalIngredient`.

Examples:

- `Weyermann Pilsner Malt`
- `Pilsner Malt`
- `Пилснер`
- `Pilsener`

may all map to:

`CanonicalIngredient = Pilsner`

The original name must still be retained on the imported/store/inventory record.

There is intentionally **no separate global Product/SKU entity** such as `Weyermann Pilsner Malt`.

A concrete commercial name is only descriptive data on:

- recipe ingredient;
- store offer;
- inventory package.

---

# 3. Global vs user-owned data

## Global application-owned data

These are effectively read-only for normal users.

- CanonicalIngredient
- CanonicalIngredientTag
- CanonicalIngredientTagMap
- BeerStyle
- knowledge/RAG documents
- potentially global unit/reference dictionaries

Canonical data is edited only administratively.

## User-owned data

All user-specific records must be associated with `UserId`.

Examples:

- InventoryItem
- InventoryTransaction
- Recipe
- RecipeVersion
- BrewPlan
- BrewSession
- Equipment
- WaterProfile
- ShoppingList
- Conversation
- Notification
- UserSettings
- generated assets metadata

A team can be represented initially as a separate user/profile. Multi-user organizations are not required in v1.

---

# 4. Units and normalized storage

All persisted domain values should use canonical internal units.

## Preferred base units

- mass: grams
- liquid volume: milliliters
- temperature: Celsius
- time duration: seconds or minutes, consistently
- percentages: numeric percentage values
- ion concentrations: ppm
- color: EBC
- bitterness: IBU
- gravity/extract: Brix is the preferred user-centric normalized representation for this project

The UI can convert dynamically to:

- kg / g
- L / ml
- °F
- imperial units
- SG where appropriate

Do not store duplicate metric and imperial values.

## Measurements are special

Raw measurement values must always be preserved.

Example:

- raw value: `7`
- raw unit: `Brix`
- method: `Refractometer`
- corrected value: nullable
- corrected unit: nullable
- correction method: nullable

The system must not assume that Brix from a refractometer during fermentation is equivalent to a hydrometer/saccharometer reading.

---

# 5. User and authentication model

## User

Suggested fields:

- `Id`
- `DisplayName`
- `Role` — initially all users may simply be `Free`
- `CreatedAt`
- `ArchivedAt`

The application should be ready for future commercial plans/roles and quotas, but v1 does not need subscription logic.

## UserIdentity

A user may have multiple external identities.

Fields:

- `Id`
- `UserId`
- `Provider`
- `ExternalUserId`
- provider-specific metadata as needed
- `CreatedAt`

Supported identity types:

- Email/password
- Google
- Apple
- Telegram

Do **not** use Telegram Chat ID as the internal User ID.

## UserSettings

Suggested fields:

- `UserId`
- `TimeZone`
- `Language`
- display unit preferences
- reminder enabled/disabled
- default reminder repeat interval (initial default: 5 minutes)
- future extensible preferences

All timestamps in the DB are stored in UTC and converted to the user's timezone for presentation.

---

# 6. Canonical ingredient model

## IngredientType

Top-level ingredient type.

Suggested values:

- Malt
- Hop
- Yeast
- WaterAddition
- Adjunct
- FiningOrProcessingAid
- Other

This is stored explicitly.

The type itself is **not** represented as the first `ParentId`.

Example:

`Pilsner`
- Type = `Malt`
- Parent = `Base Malt`

`Base Malt`
- Type = `Malt`
- Parent = null

---

## CanonicalIngredient

Global, mostly immutable.

Suggested fields:

- `Id`
- `Type`
- `ParentId` nullable
- `Name`
- aliases
- `Description` nullable
- `IsActive`
- `CreatedAt`
- `UpdatedAt`

Rules:

- each canonical ingredient has at most one parent;
- hierarchy can be arbitrary depth;
- top canonical nodes inside a type have `ParentId = NULL`;
- normal application users cannot edit canonical data.

Examples:

```text
Type: Malt

Base Malt
├── Pilsner
├── Pale Ale
└── Vienna

Caramel Malt
├── Caramel 20
├── Caramel 50
└── Caramel 100
```

```text
Type: Hop

Bittering Hop
└── Magnum

Aroma Hop
└── Saaz
```

The hierarchy is not the only classification system; tags are used in parallel.

---

## Aliases

Requirement: canonical ingredients need multiple names to improve automatic mapping.

Examples:

- Pilsner
- Pilsener
- Pils Malt
- Пилснер

The user initially suggested comma-separated aliases.

**Recommended PostgreSQL implementation:** `text[]` rather than comma-separated text.

Reason:

- avoids escaping/parsing problems;
- supports array operators;
- can be indexed;
- remains simple;
- no need for a separate alias entity in v1.

Do not create user-specific aliases.

Aliases are global application data.

---

# 7. Ingredient tags

Tags are global independent entities and are connected to canonical ingredients many-to-many.

Examples:

For hops:

- Bittering
- Aroma
- DualPurpose
- HighAlpha
- Noble
- CleanBitterness

For malts:

- BaseMalt
- Caramel
- Roasted
- Wheat
- Dark
- Light

## IngredientTag

- `Id`
- `Name`
- optional `Category`
- optional `Description`

## CanonicalIngredientTag

- `CanonicalIngredientId`
- `TagId`

Tags help:

- similarity search;
- ingredient alternatives;
- recommendations;
- inventory substitution;
- AI explanations.

Substitution should first prefer the **same canonical ingredient**.

Example:

`Magnum 12%` may be substituted by `Magnum 14.2%` with appropriate IBU recalculation.

Only if necessary should the assistant suggest a different but similar canonical ingredient, using hierarchy/tags.

For malts, same-canonical substitution is strongly preferred.

---

# 8. Concrete ingredient properties

A concrete recipe/store/inventory record can have properties that are not part of the canonical identity.

Examples:

- manufacturer
- country of origin
- crop year
- alpha acid
- malt color
- malt extract
- acid concentration
- ingredient form
- grain state

These values are nullable because they are frequently unknown.

## Manufacturer

Do **not** create a normalized Manufacturer table in v1.

Use:

`ManufacturerName text NULL`

on relevant records.

If parser/import can determine manufacturer, store it.

---

## Country of origin

Store as nullable column on:

- StoreOffer
- InventoryItem

Potentially recipe source ingredient if imported.

---

## Form

Use a generic nullable string field rather than a hard-coded enum.

Examples:

- Pellet
- Leaf
- Powder
- Liquid
- Dry
- Anhydrous
- Dihydrate
- etc.

Validation may be applied in the application, but the database should remain extensible.

---

## Specialized numeric properties

Properties participating directly in calculations should have typed columns rather than being hidden in JSON.

Examples:

- `AlphaAcidPercent`
- `ColorEbc`
- `ExtractPercent`
- `ConcentrationPercent`
- `CropYear`

All nullable.

Examples:

```text
Magnum inventory package
Canonical = Magnum
ManufacturerName = BarthHaas
CountryOfOrigin = Germany
Form = Pellet
CropYear = 2026
AlphaAcidPercent = 12.4
```

```text
Lactic Acid
Canonical = Lactic Acid
Form = Liquid
ConcentrationPercent = 80
```

```text
Calcium Chloride
Canonical = Calcium Chloride
Form = Dihydrate
```

---

# 9. JSONB usage

PostgreSQL `jsonb` may be used for uncommon optional metadata that:

- is not frequently filtered;
- is not critical to calculations;
- varies by entity subtype.

Examples:

```json
{
  "supplierCode": "ABC-123",
  "storageRecommendation": "frozen"
}
```

Do **not** move core calculation fields into JSONB.

Use ordinary typed columns for:

- amounts;
- alpha acids;
- concentrations;
- EBC;
- dates;
- prices;
- capacities;
- ion levels;
- temperatures;
- statuses.

---

# 10. Inventory

Inventory tracks concrete physical packages/batches owned by a user.

## InventoryItem

Represents one concrete physical package/batch.

Suggested fields:

- `Id`
- `UserId`
- `CanonicalIngredientId`
- `OriginalName` / `Description`
- `ManufacturerName` nullable
- `CountryOfOrigin` nullable
- `Form` nullable
- `InitialAmount`
- `CurrentAmount`
- `PurchasedAt` nullable
- `OpenedAt` nullable
- `BestBefore` nullable
- `StorageLocation` nullable
- `CropYear` nullable
- `AlphaAcidPercent` nullable
- `ColorEbc` nullable
- `ExtractPercent` nullable
- `ConcentrationPercent` nullable
- `GrainState` nullable
- `MilledAt` nullable
- `ArchivedAt` nullable
- metadata JSONB nullable
- timestamps

## GrainState

Relevant for malt/grain.

Suggested values:

- Whole
- Milled

If grain is purchased with milling, it enters inventory as `Milled`.

If without milling, it enters inventory as `Whole`.

If the user owns a grain mill, the brew workflow can include a milling step.

---

## Storage location

Store free-form or user-defined location.

Examples:

- freezer
- refrigerator
- dry cabinet
- box 2

Storage location is informational in v1.

It does **not** affect freshness calculations in v1.

---

## Freshness

The system may use:

- PurchasedAt
- OpenedAt
- BestBefore
- MilledAt

to warn the user about potentially stale/expired ingredients.

Expired items remain in inventory.

They are not automatically deleted.

The assistant must warn before use.

---

# 11. Inventory transactions

Inventory history is needed even though `CurrentAmount` is stored.

## InventoryTransaction

Suggested fields:

- `Id`
- `UserId`
- `InventoryItemId`
- `Type`
- `AmountDelta`
- `Reason`
- `BrewSessionId` nullable
- `ShoppingListItemId` nullable
- `CreatedAt`
- optional operation/idempotency key
- optional notes

Transaction types can include:

- Purchase
- BrewUsage
- ManualAdjustment
- Waste
- Correction
- Return
- Other

When a user says:

> Actually there are 73 g, not 173 g.

The system should:

1. set `CurrentAmount` to 73 g;
2. create a manual adjustment record explaining the difference.

Do not silently rewrite inventory history.

---

# 12. Inventory reservation

Reservations are associated with BrewPlan requirements, not necessarily a concrete inventory package.

Example:

```text
CanonicalIngredient = Magnum
RequiredAmount = 40 g
RequiredAlphaAcid = 12% nullable
BrewPlanId = ...
ExpiresAt = ...
```

A reservation says:

> this future brew needs this amount of this canonical ingredient.

It does not need to bind to one package immediately.

The actual package is selected closer to or during brewing.

If the reservation is cancelled/expired, reserved quantity becomes available again.

If a second plan is created, the system should be able to say:

> You own enough Magnum, but 40 g are reserved for another planned brew.

When ingredients are purchased specifically for a BrewPlan, required amounts may be automatically reserved after they enter inventory.

---

# 13. Household/common ingredients

Items such as:

- normal table sugar;
- salt;
- baking soda;

do not need strict inventory tracking by default.

They may still exist as canonical ingredients and recipe/water additions.

The application should be able to treat some ingredient types/items as assumed available rather than forcing the user to manage household stock.

Dextrose should be a normal trackable brewing ingredient.

---

# 14. Store model

## Store

Suggested fields:

- `Id`
- `Name`
- `BaseUrl`
- `DefaultCurrency`
- optional region/country metadata
- delivery rule configuration
- `IsActive`
- timestamps

Each store will generally have its own parser implementation in application code.

No separate `ParserSource` entity is required.

Parser-level catastrophic errors can go to application logs.

---

# 15. StoreOffer

Represents a concrete sellable store offer.

There is no global Product entity.

Suggested fields:

- `Id`
- `StoreId`
- `CanonicalIngredientId` nullable
- `OriginalName`
- `ManufacturerName` nullable
- `CountryOfOrigin` nullable
- `Url`
- `PackageAmount`
- `BasePrice` / `RegularPrice`
- `CurrentPrice`
- `PriceWhole` nullable
- `PriceMilled` nullable
- `Currency` nullable override if needed
- `InStock`
- `MappingStatus`
- `MappingConfirmed`
- `Form` nullable
- concrete properties nullable:
  - AlphaAcidPercent
  - ColorEbc
  - ExtractPercent
  - ConcentrationPercent
  - CropYear
- `LastSeenAt`
- `LastSuccessfulUpdateAt`
- `ArchivedAt`
- timestamps

## MappingStatus

Required statuses:

- Mapped
- NeedsReview
- Unmapped

No `Rejected` status is necessary.

Any unresolved offer should eventually be manually mapped.

Store offers with `NeedsReview` or `Unmapped` must not be used by the assistant for user-facing recommendations or purchase optimization.

---

# 16. Store mapping behavior

Parser tries to map store data to CanonicalIngredient.

If a mapping has been manually confirmed:

- parser must not automatically change the CanonicalIngredientId.

Confirmed mappings should be persistent.

If URL changes:

1. try to find an existing store offer by stable attributes, primarily store + normalized product name;
2. if automatic match confidence is > 95%, update existing offer and URL;
3. otherwise create/update as `NeedsReview`.

If the store page explicitly says the item is out of stock:

- set `InStock = false`;
- this is not a parser warning.

If the item/URL disappears entirely:

- do not immediately mark it invalid;
- after approximately three days of not being found, generate a warning/state requiring attention.

---

# 17. Store offer price history

Keep minimal history.

Create a history record only when any of these changes:

- RegularPrice
- CurrentPrice
- InStock

Suggested table:

## StoreOfferHistory

- `Id`
- `StoreOfferId`
- `ObservedAt`
- `RegularPrice`
- `CurrentPrice`
- `InStock`

Do not create a row for every parser run if nothing changed.

---

# 18. Store packaging and milling

Store price applies to a specific package.

Example:

```text
Pilsner malt
PackageAmount = 1000 g
PriceWhole = 8.50 BYN
PriceMilled = 8.80 BYN
```

If only one variant exists:

- unavailable variant is NULL.

The shopping optimizer compares packages based on actual package price.

It may calculate normalized price/kg on the fly.

Do not store normalized price/kg as source data.

---

# 19. Delivery

Delivery cost affects shopping optimization.

Store delivery rules may depend on total purchase value.

Detailed delivery-rule modeling is intentionally deferred, but the data model must allow the application to calculate:

- item subtotal;
- delivery price;
- total price including delivery;
- pickup alternative if available later.

Shopping recommendations should expose both:

- price without delivery;
- price including delivery.

Currency conversion is informational only.

Store price remains stored in store currency.

An external exchange rate source may be used later to display approximate values in a preferred currency.

---

# 20. Shopping list

## ShoppingList

Suggested fields:

- `Id`
- `UserId`
- `BrewPlanId` nullable
- `Status`
- `CreatedAt`
- `CompletedAt` nullable
- timestamps

## ShoppingListItem

Suggested fields:

- `Id`
- `ShoppingListId`
- `CanonicalIngredientId`
- `RequiredAmount`
- selected `StoreOfferId` nullable
- selected package count nullable
- planned purchase amount nullable
- actual purchased amount nullable
- `Status`
- `PurchasedAt` nullable
- price/currency snapshot fields as needed
- notes

Statuses should support at least:

- Planned
- Purchased
- Unavailable
- Skipped

Only purchased quantities enter inventory.

Example:

Need: 500 g Pilsner  
Store sells: 1 kg package

After purchase:

- entire 1 kg enters inventory;
- only required amount may be reserved to the BrewPlan;
- extra amount remains free inventory.

A ShoppingList can serve as the purchase history for v1.

No separate Purchase/Order entity is required initially.

---

# 21. Recipe ownership and visibility

## Recipe visibility

Use:

- Private
- Unlisted
- Public

A public recipe may be copied by another user.

Copying creates an independent recipe.

Store:

`CopiedFromRecipeId`

Changes to the copy never modify the original.

Changes to the original never modify copies.

---

# 22. Recipe source metadata

A recipe should preserve as much source information as available:

- source URL;
- website/source name;
- author;
- import date;
- source format;
- original raw text/JSON if appropriate;
- internal/public notes.

This supports auditing and future reparsing.

---

# 23. Recipe versioning

Recipes should support versions.

The imported/original recipe is not overwritten by adaptation for brewing equipment.

A changed recipe can create a new version.

Do **not** enforce hard DB rules such as:

> if ingredient proportions differ by less than 10%, it is the same recipe.

Similarity/difference should be computed dynamically.

Relationships such as parent/derived version can be retained.

---

# 24. Recipe

Suggested fields:

- `Id`
- `UserId`
- `Name`
- `Visibility`
- `CopiedFromRecipeId` nullable
- `PrimaryBeerStyleId` nullable
- source metadata
- `InternalNotes`
- `PublicNotes`
- `CurrentVersionId` nullable
- timestamps
- archived flag

---

# 25. RecipeVersion

Suggested fields:

- `Id`
- `RecipeId`
- `VersionNumber`
- target finished volume nullable
- OG/Brix target nullable
- FG/Brix target nullable
- ABV target nullable
- IBU target nullable
- color target nullable
- efficiency/reference data nullable
- metadata
- created timestamp

All target values are optional because imported recipes may be incomplete.

---

# 26. RecipeIngredient

Each imported ingredient row keeps:

- canonical mapping;
- source/original description.

Suggested fields:

- `Id`
- `RecipeVersionId`
- `CanonicalIngredientId` nullable
- `OriginalName`
- `ManufacturerName` nullable
- planned amount
- ingredient-specific expected characteristics nullable
- sequence/order
- stage/category
- notes

If imported mapping is uncertain:

- `CanonicalIngredientId = NULL`
- recipe remains importable;
- ingredient is marked as requiring mapping.

Example:

Recipe may say:

```text
OriginalName = Weyermann Pilsner Malt
CanonicalIngredientId = Pilsner
```

The recipe does not require Weyermann specifically.

---

# 27. Recipe hop alpha-acid semantics

RecipeIngredient for hops may specify alpha acid.

Two cases:

## AA specified

```text
Canonical = Magnum
AA = 12%
Amount = 20 g
```

If inventory contains Magnum 14.2%, assistant may recalculate the amount to preserve expected bitterness.

## AA not specified

```text
Canonical = Magnum
AA = NULL
Amount = 20 g
```

Interpretation:

> recipe requires Magnum; original recipe does not define an alpha-acid basis.

The assistant should not pretend to perform an exact alpha-based correction without an original reference.

---

# 28. Recipe workflow / steps

The recipe must store the complete technological workflow.

Steps can contain child events/substeps.

Required concepts:

- Action
- Timed step
- Wait/confirmation
- Measurement
- parent/child relationship
- relative timing

Example:

```text
Boil — 60 min
├── T+0    Add Magnum
├── T+45   Add Irish Moss
├── T+50   Add Saaz
└── T+60   Finish boil
```

Recipe steps can reference RecipeIngredient.

Do not duplicate ingredient identity unnecessarily inside step text.

---

# 29. RecipeStep

Suggested fields:

- `Id`
- `RecipeVersionId`
- `ParentStepId` nullable
- `Type`
- `Sequence`
- `Name`
- `Description`
- `RecipeIngredientId` nullable
- `PlannedDuration`
- `RelativeOffset`
- `TargetTemperatureMin` nullable
- `TargetTemperatureMax` nullable
- `TargetPhMin` nullable
- `TargetPhMax` nullable
- expected measurement type nullable
- optional metadata

---

# 30. Heating and mash transitions

Heating from one mash rest to another is not an instantaneous transition.

Example:

- rest at 62°C for 40 min;
- heat to 72°C;
- rest at 72°C for 20 min.

Initial implementation:

- estimate heating duration based on equipment historical heating rate;
- after estimated time, bot asks if target temperature has been reached;
- user confirms;
- user may say: “it reached 72°C one minute ago”;
- actual next step start = now minus one minute.

Future sensor-based conditions can be added later.

---

# 31. Equipment

Equipment belongs to a user.

Do not create fixed brewing-system bundles in v1.

The application selects appropriate equipment dynamically based on:

- equipment type;
- capacities;
- constraints;
- current BrewPlan.

Examples:

- brewing kettle/system;
- fermenter;
- grain mill;
- chiller;
- measuring device;
- temperature controller.

---

# 32. Equipment fields

All specialized equipment parameters should be optional.

Possible fields:

- `Id`
- `UserId`
- `Type`
- `Name`
- `CapacityMl`
- `RecommendedWorkingVolumeMl`
- `MaximumWorkingVolumeMl`
- `MinimumWorkingVolumeMl`
- `MaximumFermentationVolumeMl`
- nominal power
- optional metadata JSONB
- archived flag

Equipment can have multiple known power levels in watts.

Example:

- 1000 W
- 1800 W
- 2500 W

Historical heating behavior may be tracked separately for those wattages.

Do not use Low/Medium/High as the persisted power model.

---

# 33. Equipment performance learning

The application can learn approximate parameters from actual brew history.

Examples:

- heating rate;
- boil-off behavior;
- potentially other timings.

Do **not** silently rewrite user equipment properties after each brew.

Recommended behavior:

- analyze approximately the last five relevant brews;
- calculate a suggested new value;
- ask the user whether to save/update it.

Heating rate can be associated with actual wattage.

Only average behavior is required initially; no detailed temperature-range curve is needed.

---

# 34. Equipment adaptation

Recipe adaptation occurs when creating/viewing a BrewPlan.

The original Recipe/RecipeVersion is never changed.

Example:

```text
Recipe
  ↓
BrewPlan adapted to selected user equipment
```

If the requested volume exceeds known equipment limitations:

- warn the user;
- if a maximum supported volume is known, the assistant may mention it;
- equipment fields are optional, so absence must not block planning.

---

# 35. BrewPlan

BrewPlan represents a future planned brew and contains a frozen adapted plan.

It may include:

- selected recipe/version;
- target batch size;
- adapted ingredient amounts;
- water plan;
- selected equipment;
- planned workflow;
- reservations;
- shopping list requirements.

Once brewing starts, the BrewPlan does not change.

---

# 36. BrewPlan lifecycle

Suggested statuses:

- Draft
- Planned
- Ready
- Started
- Cancelled
- Completed

When a plan is cancelled:

- release inventory reservations;
- purchased ingredients remain inventory;
- already purchased ShoppingList items remain purchased;
- incomplete planned shopping items can be cancelled/skipped according to application logic.

Keep the BrewPlan after a BrewSession starts.

---

# 37. BrewSession

When brewing begins:

```text
Recipe
   ↓
BrewPlan
   ↓
BrewSession
```

`BrewSession` references `BrewPlan`.

At session creation/start, copy/freeze the operational plan required to run the brew:

- adapted ingredients;
- selected equipment;
- water treatment plan;
- workflow steps;
- timers;
- targets.

Subsequent Recipe or BrewPlan changes must not affect the active session.

---

# 38. BrewSession status

At minimum:

- Brewing
- Fermenting
- Packaging
- Completed
- Cancelled

Additional statuses may be added later.

---

# 39. Planned vs actual values

Plan must never be rewritten to hide deviations.

Example:

```text
Planned Pilsner = 5000 g
Actual Pilsner = 4800 g
```

Inventory consumption uses actual amount.

Both planned and actual values remain available for comparison.

This principle applies to:

- ingredients;
- water additions;
- timestamps;
- measurements;
- step duration;
- packaged volume;
- etc.

---

# 40. BrewSession ingredient usage

Actual ingredient use should be stored separately from the plan.

Suggested entity:

## BrewSessionIngredientUsage

Fields:

- `Id`
- `BrewSessionId`
- reference to planned ingredient if applicable
- `CanonicalIngredientId`
- selected `InventoryItemId` nullable
- planned amount nullable
- actual amount
- actual ingredient characteristics snapshot where relevant
- timestamp
- notes

Actual use reduces InventoryItem.CurrentAmount and creates InventoryTransaction.

---

# 41. BrewSession steps

Create actual step instances from the BrewPlan workflow.

Suggested fields:

- `Id`
- `BrewSessionId`
- parent step nullable
- planned start/duration
- estimated start/end
- actual start
- actual end
- first reminder timestamp
- last reminder timestamp
- confirmed timestamp
- status
- data/notes
- recipe/brew plan step reference

Persist enough timestamps to later analyze actual process behavior.

---

# 42. Reminder behavior during brew day

Example:

System estimates heating 62°C → 72°C will take 5 minutes.

After 5 minutes:

> Have you reached 72°C?

If no response:

- default repeat interval: 5 minutes;
- reminders can be disabled by user/session.

If user says:

> Yes, it reached 72°C one minute ago.

Set actual target-reached/start timestamp to:

`Now - 1 minute`

Subsequent timers are based on corrected actual time.

---

# 43. Notifications

Use a generic Notification entity rather than implementing reminders only inside brew steps.

## Notification

Suggested fields:

- `Id`
- `UserId`
- type
- payload/reference
- planned send time
- sent time nullable
- acknowledged time nullable
- status
- retry count
- last error
- timestamps

Statuses:

- Pending
- Sent
- Failed
- Acknowledged

For transient delivery failure:

- retry a small number of times with backoff unless the messaging library already provides reliable retry.

For permanent/unavailable channel:

- mark Failed.

Keep design extensible for future custom notification types.

---

# 44. Fermentation plan

Recipe may include fermentation stages.

Examples:

- Fermentation
- ColdCrash
- Conditioning
- Packaging preparation

Some users may only use one stage.

Each stage may have:

- minimum temperature;
- maximum temperature;
- planned duration.

No separate target temperature is required if target is always interpreted as midpoint of range.

Actual fermentation stages/timestamps belong to BrewSession.

---

# 45. Brew measurements

Measurements are time-series facts associated with a brew.

## MeasurementDevice

Suggested fields:

- `Id`
- `UserId`
- `Name`
- `Type`
- current calibration/correction parameters nullable
- notes
- archived flag

No calibration history is needed in v1.

Device types may include:

- Hydrometer
- Refractometer
- pH meter
- Thermometer
- Other

---

# 46. BrewMeasurement

Suggested fields:

- `Id`
- `BrewSessionId`
- `MeasurementDeviceId` nullable
- `MeasurementType`
- `RawValue`
- `RawUnit`
- `TemperatureC` nullable
- `CorrectedValue` nullable
- `CorrectedUnit` nullable
- `CorrectionMethod` nullable
- `MeasuredAt`
- notes

Examples of MeasurementType:

- Brix
- Gravity
- pH
- Temperature
- Volume
- etc.

Always retain raw measurement.

Computed/corrected values are secondary.

---

# 47. Brix / refractometer rule

Before fermentation, readings from different instruments may approximately represent the same extract scale after device-specific corrections.

After alcohol is present:

- raw refractometer Brix cannot be interpreted directly as true residual sugar/SG;
- correction should consider original extract/gravity and fermentation context.

Therefore:

- raw value;
- method/device;
- corrected value;
- correction formula/method

must remain distinguishable.

---

# 48. Brew volume checkpoints

Only the following four major volumes are required:

- `PreBoilVolumeMl` — wort volume before boiling
- `PostBoilVolumeMl` — wort volume after boiling
- `IntoFermenterVolumeMl` — volume transferred into fermenter
- `PackagedVolumeMl` — final packaged beer volume

Do not model detailed loss categories in v1.

Historical differences between checkpoints may later be used to infer equipment behavior.

---

# 49. Brew results

Store as much useful brew history as practical:

- brew date;
- fermentation start;
- packaging date;
- original gravity/extract;
- final gravity/extract;
- calculated ABV;
- calculated IBU;
- IBU formula;
- final volumes;
- internal notes;
- public notes.

IBU is a **calculated** value unless a laboratory measurement exists.

Store calculation formula/method, e.g.:

- Tinseth
- Rager

Do not represent calculated IBU as experimentally measured fact.

Taste evaluation does not require structured scoring in v1.

Use notes for subjective comparison.

---

# 50. Packaging

Packaging inventory is low priority but schema should allow future support.

Useful eventual data:

- container type;
- nominal volume;
- number filled;
- total packaged volume.

Example:

- 38 × 500 ml bottles
- 6 × 330 ml bottles

Dextrose/sugar used for carbonation is an ingredient addition.

Household table sugar need not be inventory-tracked by default.

---

# 51. Water profiles

## WaterProfile

User-owned reusable source-water profile.

Store ion concentrations:

- Ca
- Mg
- Na
- Cl
- SO4
- HCO3

All in ppm.

Optional:

- pH
- name
- notes

Example:

- RO water
- tap water
- bottled water

For a single water group, do not mix multiple sources in v1.

---

# 52. Mash and sparge water

Mash water and sparge water are separate.

Each can have:

- its own source WaterProfile;
- its own volume;
- its own calculated additions;
- its own resulting ion composition.

A brew does not mix multiple source waters inside one MashWater/SpargeWater group in v1.

---

# 53. Water target profile

BeerStyle provides target ranges, not a single exact ion composition.

Store ranges for:

- Ca
- Mg
- Na
- Cl
- SO4
- HCO3

Also store a qualitative chloride/sulfate balance concept, e.g.:

- malt/full-bodied leaning;
- balanced;
- hop/sulfate leaning.

The water optimizer tries to hit ranges and desired chloride/sulfate emphasis.

---

# 54. Water treatment additions

Treatment chemicals are normal ingredients.

Examples:

- Calcium Chloride
- Gypsum / Calcium Sulfate
- Lactic Acid
- etc.

Concrete form/concentration matters.

Examples:

- CaCl2 anhydrous
- CaCl2 dihydrate
- Lactic Acid 80%

Water treatment plan should use:

- canonical identity;
- concrete inventory characteristics;
- available quantities.

The assistant should optimize with actual stock.

Example:

> You only have X g CaCl2. Using all of it plus more gypsum can approach the target, but the final chloride profile will differ.

pH adjustment must not be conflated with merely adding ions.

Mash pH is a brew measurement and can trigger adjustment recommendations.

For v1, pH-related calculations may use canonical malt properties rather than detailed lot-specific chemistry.

---

# 55. Beer styles

Use a recognized standard.

Recommended canonical base: **BJCP 2021 beer styles**.

Store standard/version explicitly so future standards can coexist.

Suggested fields:

- `Id`
- `Standard`
- `StandardVersion`
- `Code`
- `Name`
- style description metadata
- target ranges:
  - OG
  - FG
  - ABV
  - IBU
  - color
  - optional water profile ranges
  - chloride/sulfate preference

One recipe has one primary BeerStyle.

Similar/alternative styles are calculated dynamically, not stored as many assigned styles.

BeerStyle is structured data and may also be enriched by RAG documents.

---

# 56. Recipe adaptation

Recipe adaptation happens dynamically without modifying RecipeVersion.

Inputs may include:

- desired finished volume;
- equipment;
- inventory;
- ingredient properties;
- target beer style;
- water source;
- user constraints.

Scaling rules:

- malt/fermentables: generally linear baseline scaling;
- dry yeast packages: generally linear/package-based approximation in v1;
- hops: show linear scaling result but preferably recalculate based on desired IBU when source AA data allows;
- water: calculate based on volume, process, equipment and learned behavior;
- salts/acids: recalculate from source/target water profiles.

The plan should warn if exact calculation is impossible due to missing data.

---

# 57. Store/inventory ingredient substitution

Priority:

1. exact canonical ingredient;
2. same canonical from another manufacturer/country/batch;
3. adjust dosage if a meaningful property differs, e.g. hop AA%;
4. only then consider similar canonical ingredient using hierarchy/tags.

Freshness can affect recommendations.

Example:

- if an old opened package is still acceptable and equivalent, assistant may suggest using it first;
- if expired/unsafe, warn explicitly.

---

# 58. Recipe mapping

Imported recipes may be incomplete or poorly named.

Import behavior:

- preserve original ingredient text;
- attempt canonical mapping;
- if uncertain, leave CanonicalIngredientId NULL;
- mark mapping state for review;
- do not block recipe import.

No new CanonicalIngredient is automatically added to the global dictionary in v1.

Canonical creation is administrative/manual.

Automated “candidate canonical” workflow is deferred.

---

# 59. Parser architecture

Store parsers are application-level components behind a common interface.

Example conceptual interface:

```text
IStoreParser
    ParseStoreAsync(...)
    ParseOfferAsync(...)
```

Each store generally has its own implementation.

Parsers write/update:

- Store
- StoreOffer
- StoreOfferHistory
- mapping status
- timestamps

Parser implementations are not per-user.

User-specific aliases are therefore unnecessary.

---

# 60. Store parser safety behavior

A parser should distinguish:

- product explicitly out of stock;
- product missing from parser result;
- page/URL no longer existing;
- parser failed entirely.

Rules:

- explicit out-of-stock → valid store state;
- missing for one run → do not archive immediately;
- missing for ~3 days → surface warning;
- catastrophic parser failure → application/system log.

---

# 61. Shopping optimizer

Inputs:

- BrewPlan requirements;
- free inventory after reservations;
- mapped/in-stock StoreOffers;
- package sizes;
- whole/milled prices;
- user's grain mill availability;
- store currency;
- delivery cost/rules;
- optional pickup in future.

Goal:

minimize practical total purchase cost.

Example:

Need 4.5 kg Pilsner.

Possible result:

- 4 × 1 kg
- 1 × 500 g

rather than a less economical combination.

Optimizer must use actual package prices.

If the user has no grain mill, whole grain may require store milling.

---

# 62. Assets and generated labels

Generated labels/images are not stored as binary blobs in PostgreSQL.

Store files on server/object storage in user-scoped storage.

DB stores metadata:

## Asset

- `Id`
- `UserId`
- path/key
- type
- MIME type
- size
- created timestamp
- associated Recipe/BrewSession nullable

Possible asset types:

- Label
- QR image
- Brew image
- Other

Apply per-user storage quota.

Quota should later be configurable by user role/plan.

---

# 63. Public brew pages and QR

A BrewSession may have a public share link.

Use a random public token/slug.

Do not expose internal database IDs.

Public token:

- has expiration;
- default lifetime approximately one year;
- after expiration, link stops working;
- user can regenerate/renew.

Public page should expose only intended data, e.g.:

- brew name;
- date;
- ingredient composition;
- density/extract values;
- ABV where desired;
- PublicNotes.

Do not expose:

- InternalNotes;
- inventory;
- prices;
- private user metadata.

---

# 64. Brew display name

BrewSession can have custom `Name`.

If no custom name is provided, derive display name from:

`RecipeName + Date`

Example:

`Degobah Dunkel — 2026-10-06`

Do not require a separate human sequence number in v1.

---

# 65. Conversation model

Main real-world chat channel is Telegram.

Text and voice messages are supported.

Voice flow:

1. receive voice;
2. transcribe;
3. store text;
4. temporary raw transcript may be stored;
5. delete original audio after successful transcription.

Raw transcript retention: approximately 30 days.

---

# 66. Conversation context strategy

Do **not** send entire user chat history to the model.

Build context from:

1. recent messages in the current logical conversation;
2. a compact conversation summary;
3. semantically relevant older messages if needed;
4. exact domain data obtained through tools;
5. RAG chunks for knowledge questions.

Example:

> How much Magnum do I have?

Requires inventory tool, not old chat history.

Example:

> No, I meant the Magnum we discussed five minutes ago.

Requires recent conversation messages.

---

# 67. Conversation entities

## Conversation

Logical context/session.

Fields may include:

- `Id`
- `UserId`
- title/type
- optional active BrewPlan/BrewSession context
- summary
- created/updated timestamps

Telegram chat should not necessarily become one infinite Conversation.

The application may create logical contextual sessions inside the same Telegram chat.

If exactly one BrewSession is active, it is the default brewing context.

If several sessions are active, bot asks which brew the message refers to.

---

## ConversationMessage

Suggested fields:

- `Id`
- `ConversationId`
- `UserId`
- direction/role
- type (`Text`, `VoiceTranscript`, etc.)
- text
- `RawTranscript` nullable
- `TelegramMessageId` nullable
- timestamp
- associated BrewPlanId nullable
- associated BrewSessionId nullable
- metadata

Telegram message IDs should be used to prevent duplicate processing.

---

# 68. Telegram identity and deduplication

Store provider-specific Telegram identity separately from User.

Track:

- Telegram external user ID;
- chat ID where relevant;
- Telegram Message ID for received messages.

Incoming message processing must be idempotent.

Duplicate webhook/update delivery must not duplicate domain actions.

---

# 69. User corrections in chat

Example:

> I said 20 g Magnum, actually it was 15.

Do not silently guess what should be changed.

The assistant should identify affected domain objects and ask what to correct if ambiguous:

- inventory;
- BrewSession actual addition;
- recipe;
- plan;
- etc.

Ordinary obvious actions during active brew do not require confirmation.

Destructive/corrective actions should use confirmation where appropriate.

---

# 70. Tool execution logging

Store tool invocations for debugging.

## ToolExecution

Suggested fields:

- `Id`
- `UserId`
- `ConversationId` nullable
- `MessageId` nullable
- `ToolName`
- `ArgumentsJson`
- `ResultJson`
- `Status`
- `Error`
- `StartedAt`
- `FinishedAt`

Retention: approximately 30 days initially.

Especially important for:

- inventory mutations;
- brew events;
- corrections;
- shopping;
- calculations.

---

# 71. AI tool architecture

The main model must not receive every tool definition on every request.

Use dynamic/deferred tool discovery.

Organize tools by domain, for example:

- inventory
- recipes
- brewing
- fermentation
- water
- stores
- shopping
- equipment
- knowledge

The model first determines the relevant domain and only then obtains concrete tool definitions.

This keeps prompt/tool context smaller.

Application services behind tools remain reusable by Telegram, Web UI and other clients.

---

# 72. RAG architecture

Global documents only.

Users do not upload private RAG documents in v1.

Recommended first implementation:

- PostgreSQL
- `pgvector`
- PostgreSQL full-text search
- hybrid ranking

No separate vector database is required initially.

---

# 73. RAG entities

## KnowledgeDocument

Suggested fields:

- `Id`
- `Title`
- `Source`
- `Url`
- `DocumentType`
- `Metadata jsonb`
- timestamps

## KnowledgeChunk

Suggested fields:

- `Id`
- `KnowledgeDocumentId`
- `Text`
- `Embedding vector(...)`
- `Metadata jsonb`

Retrieval should use:

- semantic similarity;
- full-text relevance;
- metadata filters.

Only a small number of top chunks should be sent to the LLM.

---

# 74. RAG usage logging

Save which chunks were used to generate an assistant answer.

Example entity:

## MessageRagChunk

- `MessageId`
- `KnowledgeChunkId`
- relevance score
- rank/order
- timestamp

Retention for debug usage records: approximately 30 days.

Knowledge documents/chunks themselves are persistent.

---

# 75. Conversation summary

ConversationSummary may be stored:

- directly on Conversation; or
- in a separate versioned summary table.

For v1, a field on Conversation is sufficient.

The summary should contain only durable conversational context, not domain facts that should be retrieved from DB.

Never summarize inventory quantities into long-term chat memory as source of truth.

---

# 76. Public recipe and brew security

Visibility rules:

## Recipe
- Private
- Unlisted
- Public

## BrewSession share
- private by default or user-configurable
- optional share token
- token expiration

Access control must be enforced server-side.

Random public token must have sufficient entropy.

Do not derive token from sequential IDs.

---

# 77. Soft deletion / archival

Do not physically delete normal domain records if historical references may exist.

Use:

- `ArchivedAt`
- `IsActive`
- status

for:

- recipes;
- equipment;
- inventory items;
- stores;
- store offers;
- etc.

Historical BrewSessions must continue to resolve referenced information.

Canonical data is administratively controlled rather than user-deletable.

---

# 78. PostgreSQL implementation recommendations

These are recommendations, not mandatory product requirements.

## IDs

A practical approach:

- internal PK: `bigint generated always as identity`
- public/share identifiers: random UUID/token

Alternatively UUID PKs are acceptable if preferred.

Do not expose sequential IDs in public links.

## Numeric types

Use `numeric` with appropriate precision for:

- prices;
- percentages;
- ion concentrations;
- measurements requiring exact decimal persistence.

Do not use floating point where deterministic persisted decimal values matter.

## Time

Use `timestamptz` and store/operate in UTC.

## Soft-delete indexes

Use partial indexes where useful:

```sql
WHERE archived_at IS NULL
```

## JSONB

Use sparingly for extension metadata.

## pgvector

Use extension for RAG embedding vectors.

---

# 79. Important indexes

Initial indexes should include at least:

- all foreign keys used frequently;
- `InventoryItem(UserId, CanonicalIngredientId)` where not archived;
- `InventoryReservation(BrewPlanId, CanonicalIngredientId)`;
- `StoreOffer(StoreId, CanonicalIngredientId, InStock)` for mapped active offers;
- normalized store product name search;
- `StoreOfferHistory(StoreOfferId, ObservedAt DESC)`;
- `Recipe(UserId, ArchivedAt)`;
- `BrewPlan(UserId, Status)`;
- `BrewSession(UserId, Status)`;
- `BrewMeasurement(BrewSessionId, MeasuredAt)`;
- `Notification(UserId, Status, PlannedAt)`;
- unique/provider identity indexes;
- unique Telegram message deduplication index;
- vector index appropriate to pgvector embedding strategy;
- full-text index for KnowledgeChunk content if used.

---

# 80. Idempotency

AI and messaging systems can retry.

Commands that mutate important state should be idempotent where practical.

Examples:

- inventory consume;
- incoming Telegram message;
- confirmed purchase;
- brew ingredient recording.

Use operation IDs / unique keys when the same command could be delivered more than once.

---

# 81. Consistency and transactions

Actions such as:

> I added 20 g Magnum.

may need one DB transaction that:

1. records actual BrewSession usage;
2. selects concrete inventory item(s);
3. decrements inventory;
4. creates InventoryTransaction;
5. records relevant brew event/step update.

Do not rely on LLM to call five separate CRUD operations correctly.

Expose one domain command.

---

# 82. Event/timeline data

A general brew timeline is useful.

This can be represented through actual BrewSession steps and domain events.

If a separate BrewEvent entity is created, it should complement—not replace—the relational domain model.

Do not implement full event sourcing in v1.

---

# 83. Notifications and active brew context

Notification delivery should use user communication identities/preferences.

There is no requirement to permanently store `StartedFromChannel` on BrewSession.

The application can determine a delivery target from active conversation/user identity and notification context.

Future preferred notification-channel settings may be added.

---

# 84. Generated assets quota

File quota should be configurable.

Initial users may all use the same default plan/role.

Future plans may have larger quotas.

Do not hard-code commercial plan logic into domain tables.

Store quota configuration separately/application-side.

---

# 85. Deferred / out-of-scope features

Do **not** over-engineer these in the first implementation:

- normalized Manufacturer entity;
- normalized commercial Product/SKU entity;
- user-specific canonical aliases;
- automatic creation of canonical ingredients;
- detailed delivery-zone engine;
- full purchase/order subsystem;
- liquid yeast viability modeling;
- sensor-driven brew automation;
- calibration history;
- multi-source blending inside one MashWater/SpargeWater group;
- detailed process loss model;
- structured sensory scoring;
- advanced packaging inventory;
- team/multi-user brewery ownership;
- automatic real-time equipment parameter rewriting;
- full event sourcing;
- complex conditional workflow engine;
- separate vector database.

Schema should not block them, but v1 should remain focused.

---

# 86. Suggested high-level entity list

## Identity / user
- User
- UserIdentity
- UserSettings

## Global brewing dictionary
- CanonicalIngredient
- IngredientTag
- CanonicalIngredientTag
- BeerStyle

## Inventory
- InventoryItem
- InventoryTransaction
- InventoryReservation

## Stores
- Store
- StoreOffer
- StoreOfferHistory

## Shopping
- ShoppingList
- ShoppingListItem

## Recipes
- Recipe
- RecipeVersion
- RecipeIngredient
- RecipeStep

## Equipment
- Equipment
- EquipmentPowerProfile / performance records if needed

## Water
- WaterProfile
- BrewPlanMashWater
- BrewPlanSpargeWater
- planned water additions

## Planning
- BrewPlan
- BrewPlanIngredient
- BrewPlanStep
- BrewPlanEquipment
- reservation relationships

## Brewing
- BrewSession
- BrewSessionIngredientUsage
- BrewSessionStep
- BrewMeasurement
- MeasurementDevice
- fermentation actual stages
- packaging/result data

## Communication / AI
- Conversation
- ConversationMessage
- ToolExecution
- Notification

## RAG
- KnowledgeDocument
- KnowledgeChunk
- MessageRagChunk

## Sharing / files
- Asset
- public share token metadata

---

# 87. Key relationships summary

```text
User
 ├── UserIdentity
 ├── UserSettings
 ├── InventoryItem
 ├── Recipe
 ├── Equipment
 ├── WaterProfile
 ├── BrewPlan
 ├── BrewSession
 ├── ShoppingList
 ├── Conversation
 └── Notification

CanonicalIngredient
 ├── Parent CanonicalIngredient
 ├── many-to-many IngredientTag
 ├── InventoryItem
 ├── StoreOffer
 ├── RecipeIngredient
 ├── BrewPlanIngredient
 └── BrewSessionIngredientUsage

Recipe
 └── RecipeVersion
      ├── RecipeIngredient
      └── RecipeStep

RecipeVersion
   ↓
BrewPlan
   ↓
BrewSession

BrewPlan
 ├── inventory reservations
 ├── shopping requirements
 ├── adapted ingredients
 ├── equipment
 ├── water plan
 └── adapted workflow

BrewSession
 ├── actual ingredients
 ├── actual steps
 ├── measurements
 ├── fermentation
 ├── result
 └── public share
```

---

# 88. Required behavioral examples

## Example A — inventory question

User:

> How much Magnum do I have?

System:

1. resolve canonical Magnum;
2. sum usable inventory packages;
3. account for reservations;
4. return total/free/reserved amount;
5. optionally mention packages with different AA values.

Example:

```text
You have 230 g Magnum total:
- 80 g, AA 12%
- 100 g, AA 14.2%
- 50 g, AA 11.5%

40 g is reserved for BrewPlan X.
Free stock: 190 g.
```

---

## Example B — recipe replacement

Recipe:

- Magnum 20 g
- AA 12%

Inventory:

- Magnum AA 14.2%

System should be able to offer recalculated amount preserving target bitterness.

If recipe has no AA reference, explain that exact AA-based equivalence cannot be derived from recipe data.

---

## Example C — store optimization

Need:

- 4.5 kg Pilsner

Available offers:

- 1 kg package
- 500 g package
- whole/milled price variants

Optimizer considers:

- package combination;
- milling;
- delivery;
- inventory deficit.

After purchase confirmation:

- purchased packages become InventoryItems;
- unpurchased shopping items do not affect inventory.

---

## Example D — brew timer

Step:

- mash rest 62°C for 40 min
- heat to 72°C
- rest 72°C for 20 min

Historical estimate:

- heating takes 5 min.

System asks after 5 min.

User:

> It reached 72 one minute ago.

System:

- saves actual target reached time = now - 1 min;
- starts/restores subsequent 20 min timer from that timestamp.

---

## Example E — correction

User:

> I said I added 20 g Magnum, actually 15.

If context is unambiguous, assistant explains affected entities and requests confirmation if correction is destructive.

On confirmation:

- actual BrewSession usage is corrected;
- inventory adjustment/correction transaction is made;
- plan remains unchanged;
- audit/tool history remains available.

---

# 89. Non-negotiable invariants

1. Recipe adaptation never modifies the original RecipeVersion.
2. BrewPlan is immutable after brewing starts.
3. BrewSession actual data never rewrites the BrewPlan.
4. StoreOffer recommendations require a confirmed/mapped canonical ingredient.
5. CanonicalIngredient is global and not user-editable.
6. Original imported/store names are preserved.
7. Inventory concrete package characteristics are allowed to differ from canonical identity.
8. Raw measurement data is never discarded when corrected values are calculated.
9. Public links never expose internal DB IDs.
10. Inventory changes are auditable through transactions/adjustments.
11. Purchased quantity and required quantity are distinct.
12. AI does not directly perform arbitrary CRUD on tables.
13. RAG does not override structured DB facts.
14. Telegram duplicate delivery must not duplicate domain actions.
15. All user-owned records must be associated with UserId.

---

# 90. Recommended implementation order

## Phase 1 — foundation
1. User / UserIdentity / UserSettings
2. CanonicalIngredient + hierarchy + tags
3. InventoryItem + InventoryTransaction
4. Recipe / RecipeVersion / RecipeIngredient / RecipeStep
5. Equipment
6. WaterProfile
7. BrewPlan + reservations
8. BrewSession + actual steps + actual ingredient usage
9. Measurements
10. Notifications

## Phase 2 — stores and shopping
1. Store
2. StoreOffer
3. mapping workflow
4. price history
5. ShoppingList
6. package optimizer
7. delivery calculation

## Phase 3 — AI integration
1. Telegram transport
2. Conversation + messages
3. voice transcription
4. tool registry
5. deferred/dynamic tool loading
6. ToolExecution logging
7. context summarization

## Phase 4 — RAG
1. KnowledgeDocument
2. KnowledgeChunk + pgvector
3. hybrid retrieval
4. MessageRagChunk tracing

## Phase 5 — sharing and quality-of-life
1. public recipe pages
2. public BrewSession token
3. QR
4. generated labels
5. file quotas
6. Web UI

---

# 91. Deliverables expected from implementation agent

When implementing this specification, first produce:

1. PostgreSQL ER design.
2. Concrete table list with fields and PostgreSQL types.
3. PK/FK definitions.
4. unique constraints.
5. check constraints where useful.
6. indexes and partial indexes.
7. deletion/archive semantics.
8. domain enums/string constants.
9. EF Core/domain entity mapping strategy if using .NET.
10. application service boundaries.
11. tool-facing API contracts.
12. migration plan for initial DB creation.

Before writing large amounts of application code, validate the schema against the behavioral examples and invariants in this document.

---

# 92. Design philosophy

Favor explicit domain concepts over generic JSON and generic CRUD.

Examples:

Good:

```text
RecordActualIngredientAddition
ReserveIngredientForBrewPlan
ConfirmShoppingListPurchase
RecordMashPh
StartBrewSession
```

Avoid:

```text
UpdateTable
SetField
ExecuteSql
GenericPatchEntity
```

The AI layer must operate on meaningful brewing commands.

This protects data integrity and allows the same application services to support:

- Telegram bot;
- Web UI;
- scheduled notifications;
- future mobile clients;
- future external integrations.

---

# 93. Final architecture summary

The application should be built around four layers:

```text
User
  ↓
Telegram / Web
  ↓
AI orchestration + domain tools
  ↓
Application/domain services
  ↓
PostgreSQL
```

Knowledge retrieval is parallel:

```text
AI
 ↓
RAG retrieval
 ↓
PostgreSQL full-text + pgvector
 ↓
global brewing documents
```

Store parsing is parallel:

```text
Store-specific parsers
 ↓
StoreOffer staging/mapping
 ↓
CanonicalIngredient
 ↓
shopping optimizer
```

Brewing lifecycle:

```text
Recipe
 ↓
BrewPlan
 ↓
BrewSession
 ↓
Fermentation / Packaging
 ↓
Completed brew + public/shareable representation
```

The central architectural idea is that the AI is the conversational control layer, while all important brewing state remains explicit, normalized, auditable and independently usable without the LLM.
