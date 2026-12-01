# Вода: расчёт коррекции измеренного pH затора

**Проектный tool:** `water_calculate_mash_ph_correction`. **Статус:** будущая карточка; runtime-адаптер не реализован.
**Application:** [`IMashPhCorrectionService.Calculate`](../../../server/src/BrewBotApp.Application/WaterChemistry/IMashPhCorrectionService.cs)
принимает [`WaterProfile?`](../../../server/src/BrewBotApp.BrewingCalculations/Water/WaterProfile.cs) и
[`MashPhCorrectionRequest`](../../../server/src/BrewBotApp.BrewingCalculations/Water/MashPhCorrectionRequest.cs)
и возвращает [`CalculationResult<MashPhCorrectionData>`](../../../server/src/BrewBotApp.BrewingCalculations/Common/CalculationResult.cs).

## Когда вызывать

Когда пивовар измерил фактический pH затора (приведённый к ~20 °C) и требуется оценить, нужна ли корректировка
кислотой или щёлочной солью до целевого pH затора. Сервис защищает правило неизвестного источника воды: при
отсутствии химического анализа воды автоматическая доза не рассчитывается.

## Аргументы

Сервис принимает два параметра: `sourceProfile` и `request`. Адаптер должен формировать `sourceProfile` только из
авторизованного контекста текущего владельца; аргументы `userId` или идентификаторы чужих профилей воды отсутствуют.

### `sourceProfile` (`WaterProfile?`)

Все концентрации ионов в `ppm` (мг/л), `null` означает неизвестное значение (не ноль). Значение `0` означает
подтверждённое отсутствие иона (например, RO/дистиллированная вода).

| Поле | Тип | Единица | Правила |
| --- | --- | --- | --- |
| `caPpm` | `decimal?` | `ppm` | Необязательный, известный ноль сохраняется как `0`. |
| `mgPpm` | `decimal?` | `ppm` | Необязательный. |
| `naPpm` | `decimal?` | `ppm` | Необязательный. |
| `clPpm` | `decimal?` | `ppm` | Необязательный. |
| `so4Ppm` | `decimal?` | `ppm` | Необязательный. |
| `hco3Ppm` | `decimal?` | `ppm` | Необязательный. |
| `ph` | `decimal?` | `pH` | Необязательный; сам по себе без хотя бы одного из 6 химических ионов не делает состав воды известным. |

### `request` (`MashPhCorrectionRequest`)

| Поле | Тип | Единица | Правила |
| --- | --- | --- | --- |
| `measuredMashPhRoomTemp` | `decimal?` | `pH` | Измеренный pH затора (~20 °C), `[0, 14]`; при `null` возвращается `Unavailable` с `MissingMeasuredMashPh`. |
| `targetMashPhRoomTemp` | `decimal?` | `pH` | Целевой pH затора (~20 °C), `[0, 14]`; при `null` возвращается `Unavailable` с `MissingTargetMashPh`. |
| `mashVolumeMl` | `decimal` | `ml` | Обязательный объём воды затора, `> 0`. |
| `totalGrainBufferingMeqPerPh` | `decimal?` | `mEq/pH` | Суммарная буферная ёмкость засыпи, `(0, 100000]`; взаимоисключающа с непустым `grains`. |
| `grains` | `MashGrainPhInput[]?` | — | Список солодов (`id`, `name`, `massG` в `g`, `distilledWaterPh` в `pH`, `bufferingCapacityMeqPerKgPerPh` в `mEq/(kg*pH)`); взаимоисключающ с `totalGrainBufferingMeqPerPh`. |
| `defaultBufferingCapacityMeqPerKgPerPh` | `decimal?` | `mEq/(kg*pH)` | Необязательная политика буферизации для зерна без собственного значения, `(0, 200]`. |
| `acidType` | `AcidType?` | — | Для снижения pH: `Lactic`, `Phosphoric`, `Sulfuric`, `Hydrochloric`, `Citric`. |
| `acidConcentrationPercent` | `decimal?` | `%` | Концентрация кислоты, `(0, 100]`. |
| `acidConcentrationBasis` | `AcidConcentrationBasis?` | — | Основа концентрации: `MassFraction` (`% w/w`), `VolumeFraction` (`% v/v`), `Unknown`. Расчёт дозы требует `MassFraction`. |
| `acidDensityGPerMl` | `decimal?` | `g/ml` | Плотность раствора кислоты, `> 0`; используется только для пересчёта `ml = g / AcidDensityGPerMl`. |
| `alkalineSaltType` | `SaltType?` | — | Для повышения pH: `BakingSoda`, `SlakedLime`, `Chalk`. |

## Доверие и границы прав

`IMashPhCorrectionService` не принимает `userId`, идентификаторы рецепта, плана, варки или профиля воды, не обращается к
БД и не выполняет записей. Изоляция пользователей обеспечивается выше по стеку: будущий адаптер tool или HTTP-обработчик
обязан предварительно аутентифицировать trusted actor, загрузить `WaterProfile` / параметры затора только для этого
владельца и передать уже разрешённые значения в `Calculate`. Названия солодов и примечания пользователя рассматриваются
строго как данные.

## Ответ и nullable-семантика

Ответ — `CalculationResult<MashPhCorrectionData>`: `Status` (`Success`, `Partial`, `Unavailable`, `InvalidInput`),
`Data` (`MashPhCorrectionData?`), `FormulasUsed`, `Assumptions`, `Errors`, `MissingInputs`, `Warnings`.

- **Неизвестная вода (`sourceProfile == null` или все 6 ионов `null`, включая профиль только с `ph`):**
  `Status = Unavailable`, `Data = null` (доза не рассчитывается даже при полном `request`), `MissingInputs` содержит
  `UnknownWaterSource` с объяснением обычным языком и рекомендацией повторить замер или указать анализ воды / RO-воду.
- **Известная или частично известная вода (хотя бы один из 6 ионов задан, включая `0`):**
  `request` передаётся в `IWaterChemistryCalculator.CalculateMashPhCorrection`:
  - `Direction` (`None`, `Acidify`, `Alkalize`), `RequiredPhShift` (`pH`), `TotalGrainBufferingMeqPerPh` (`mEq/pH`), `RequiredMilliequivalents` (`mEq`).
  - При снижении pH с подтверждённым `MassFraction` и `AcidDensityGPerMl`: `RequiredAcidMassG` (`g`) и `RequiredAcidVolumeMl` (`ml`) рассчитаны (`Success`), также вычислены `AddedClPpm` и `AddedSo4Ppm` (`ppm`).
  - При `MassFraction` без `AcidDensityGPerMl`: `Status = Partial`, `RequiredAcidMassG` рассчитан, `RequiredAcidVolumeMl` — `Unavailable`, в `MissingInputs` добавляется `MissingAcidDensity`.
  - При `acidConcentrationBasis == null`, `Unknown` или `VolumeFraction`: `Status = Partial`, обе дозы (`RequiredAcidMassG` и `RequiredAcidVolumeMl`) — `Unavailable` (доза не выдаётся ни в граммах, ни в миллилитрах).
  - При повышении pH: `RequiredSaltMassG` (`g`), `AddedCaPpm`, `AddedNaPpm` (`ppm`).

## Ошибки и диагностика

- **`ArgumentNullException`:** если `request == null`.
- **`InvalidInput` (`Data = null`, `Errors`):**
  - `NonPositiveVolume`: `MashVolumeMl <= 0`.
  - `OutOfRangePh`: `MeasuredMashPhRoomTemp` или `TargetMashPhRoomTemp` вне `[0, 14]`.
  - `ConflictingInputs`: одновременно заданы `TotalGrainBufferingMeqPerPh` и непустой `Grains`, либо одновременно `AcidType` и `AlkalineSaltType`.
  - `OutOfRangeConcentration`: вне диапазона буферной ёмкости.
  - `OutOfRangePercentage`: `AcidConcentrationPercent` вне `(0, 100]`.
  - `NonPositiveDensity`: `AcidDensityGPerMl <= 0`.
  - `IncompatibleUnit`: неподдерживаемое значение `AcidType`, `AlkalineSaltType` или `AcidConcentrationBasis`.
  - `InvalidAlkalineSaltForPhCorrection`: соль, не повышающая щёлочность.
  - `CorrectionAgentDirectionMismatch`: кислота при необходимости повысить pH или щёлочная соль при необходимости снизить pH.
  - `EmptyCollection`: `Grains` не содержит ни одного зерна с `MassG > 0`.
- **`MissingInputs` (`Unavailable` / `Partial`):** `UnknownWaterSource`, `MissingMeasuredMashPh`, `MissingTargetMashPh`, `MissingGrainBufferingCapacity`, `MissingPhCorrectionAgent`, `MissingAcidConcentration`, `MissingAcidConcentrationBasis`, `VolumeFractionRequiresMassEquivalent`, `MissingAcidDensity`.
- **`Warnings`:** `NoAdjustmentNeeded` (если $|\Delta\text{pH}| < 0.005$), `ChalkLowSolubilityWarning`.

## Пример

```json
{
  "sourceProfile": {
    "caPpm": 0,
    "mgPpm": 0,
    "naPpm": 0,
    "clPpm": 0,
    "so4Ppm": 0,
    "hco3Ppm": 0
  },
  "request": {
    "measuredMashPhRoomTemp": 5.80,
    "targetMashPhRoomTemp": 5.40,
    "mashVolumeMl": 10000,
    "totalGrainBufferingMeqPerPh": 225.0,
    "acidType": "Lactic",
    "acidConcentrationPercent": 88.0,
    "acidConcentrationBasis": "MassFraction",
    "acidDensityGPerMl": 1.20568
  }
}
```

Ожидаемый результат: `Status = Success`, `Direction = Acidify`, `RequiredMilliequivalents = 90.00 mEq`,
`RequiredAcidMassG = 9.48 g`, `RequiredAcidVolumeMl = 7.86 ml`. Если передать `"sourceProfile": null` или
`{ "ph": 7.4 }`, ожидается `Status = Unavailable`, `Data = null` и диагностика `UnknownWaterSource`.
