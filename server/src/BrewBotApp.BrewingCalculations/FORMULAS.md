# BrewingCalculations — Справочник формул, констант и эталонов

Все расчёты выполняются детерминированно, без побочных эффектов и глобального состояния, в канонических метрических единицах (`g`, `ml`, `°C`, `EBC`, `IBU`, `°Brix`, `°Plato`, `SG`, `ppm`, `s`, `W`, `bar`, `psi`, `vol`) с возвратом результатов в `decimal`.

## Сводный реестр версионированных формул (50 шт.)

| Блок | `FormulaKey` | `FormulaVersion` | Первоисточник / назначение |
|---|---|---:|---|
| 1 | `brix_to_sg_lincoln` | `1.0.0` | Lincoln / Brewer's Friend (ASBC 20°C/20°C), °Brix → SG |
| 1 | `plato_to_sg_lincoln` | `1.0.0` | Lincoln / Brewer's Friend (ASBC 20°C/20°C), °Plato → SG |
| 1 | `sg_to_plato_asbc` | `1.0.0` | ASBC Methods of Analysis (Beer-4), SG → °Plato |
| 1 | `sg_to_brix_poly` | `1.0.0` | Brewer's Friend / Sean Terrill (2011), SG → °Brix |
| 1 | `hydrometer_temp_lyons` | `1.0.0` | Christopher Lyons (1995), температурная поправка ареометра |
| 1 | `refractometer_wcf` | `1.0.0` | Sean Terrill (2011), Wort Correction Factor (до брожения) |
| 1 | `refractometer_terrill_cubic` | `1.0.0` | Sean Terrill (2011), кубическая поправка при наличии алкоголя |
| 1 | `refractometer_novotny_linear` | `1.0.0` | Petr Novotný (2017), линейная поправка при наличии алкоголя |
| 2 | `volume_balance_forward` | `1.0.0` | Palmer / BeerSmith, прямой объёмный баланс варки |
| 2 | `volume_balance_reverse` | `1.0.0` | Palmer / BeerSmith, обратный расчёт воды от целевой точки |
| 2 | `mash_displacement_palmer` | `1.0.0` | John Palmer / Green Bay Rackers (`0.67 ml/g`), объём затора |
| 2 | `equipment_constraints_check` | `1.0.0` | Проверка границ рабочего объёма котла, заторника и ферментера |
| 2 | `heating_time_thermodynamic` | `1.0.0` | Термодинамика $Q = m c_p \Delta T$ с поправкой $c_p$ сусла по °Plato |
| 2 | `heating_time_historical_rate` | `1.0.0` | Оценка времени нагрева по исторической скорости оборудования (°C/s) |
| 2 | `equipment_performance_moving_average` | `1.0.0` | Скользящее среднее скорости нагрева (°C/s) и выкипания (ml/h) по последним $N$ замерам |
| 3 | `og_metric_extract` | `1.0.0` | ASBC / Kunze, материальный баланс экстракта в °Plato |
| 3 | `batch_volume_for_target_og` | `1.0.0` | ASBC / Kunze, пересчёт достижимого объёма под целевой OG |
| 3 | `tinseth_ibu` | `1.0.0` | Glenn Tinseth (1997), горечь IBU и утилизация хмеля при кипячении |
| 3 | `rager_ibu` | `1.0.0` | Jackie Rager (1990), горечь IBU с утилизацией $\tanh$ и поправкой $GA$ |
| 3 | `recipe_scaling_volume_efficiency_ibu` | `1.0.0` | Комплексное масштабирование рецепта по объёму, эффективности и IBU |
| 3 | `tinseth_malowicki_whirlpool_ibu` | `1.0.0` | Tinseth (1997) + Malowicki (2005) Arrhenius ($E_a/R = 9773\text{ K}$), вирпул IBU |
| 3 | `morey_color_ebc` | `1.0.0` | Dan Morey (1998), цвет MCU → SRM → EBC (`1 SRM = 1.97 EBC`) |
| 3 | `yeast_attenuation_fg_prediction` | `1.0.0` | Прогноз конечной плотности по видимой аттенюации дрожжей |
| 3 | `asbc_balling_abv` | `1.0.0` | Balling (1843) / ASBC Beer-6, реальный экстракт, аттенюация, ABW/ABV |
| 3 | `asbc_beer33_calories` | `1.0.0` | ASBC Beer-33, калорийность (`kcal/100ml`, `kcal/500ml`) и углеводы |
| 3 | `hop_substitution_ibu_preserving` | `1.0.0` | Glenn Tinseth (1997), пересчёт массы хмеля с сохранением IBU |
| 3 | `fermentable_substitution_extract_preserving` | `1.0.0` | Сохранение массы экстракта при замене солода/сахаров |
| 3 | `garetz_hop_aging` | `1.0.0` | Mark Garetz (1994), распад альфа-кислот при хранении хмеля |
| 4 | `water_salt_stoichiometry` | `1.0.0` | Стехиометрия IUPAC, вклад 8 пивоваренных солей (ppm) |
| 4 | `water_acid_alkalinity` | `2.0.0` | Эквиваленты при pH 5.4 с явной массовой долей (% w/w) и переданной плотностью (g/ml), нейтрализация HCO3 и анионы кислот |
| 4 | `kolbach_residual_alkalinity` | `1.0.0` | Paul Kolbach (1953), щёлочность, RA, жёсткость и SO4:Cl |
| 4 | `water_salt_nnls_solver` | `1.1.0` | Бокс-ограниченный покоординатный спуск ($0 \le m_k \le m_{\max,k}$) + предпочтение Cl/SO4 |
| 4 | `water_profile_style_evaluation` | `1.0.0` | Сравнение профиля воды с целевыми диапазонами и балансом Cl/SO4 |
| 4 | `troester_mph_mash_ph_correction` | `2.0.0` | Обратная модель Troester / MpH для корректировки измеренного pH затора (массовая доля % w/w и переданная плотность для ml) |
| 4 | `troester_mph_mash_ph` | `1.0.0` | Kai Troester (Braukaiser 2012) / MpH, прогноз pH затора при 20 °C |
| 5 | `residual_co2_asbc_poly` | `1.0.0` | ASBC / Brewer's Friend полином остаточного $\text{CO}_2$ от температуры |
| 5 | `priming_sugar_stoichiometry` | `1.0.0` | Стехиометрия карбонизации праймером (`1 vol = 1.977 g/L`) |
| 5 | `speise_kraeusen_braukaiser` | `1.0.0` | Kai Troester (Braukaiser) / Balling, карбонизация шпайзе и кройценом |
| 5 | `forced_carbonation_zahm_nagel` | `1.0.0` | ASBC / Zahm & Nagel (1950), давление карбонизации и шпунтования |
| 6 | `strike_water_palmer` | `1.0.0` | John Palmer (*How to Brew*), температура воды для затирания (strike water) |
| 6 | `step_infusion_palmer` | `1.0.0` | John Palmer (*How to Brew*), объём горячей воды для пауз (step infusion) |
| 6 | `wort_dilution_boiloff_extract_balance` | `1.0.0` | Баланс экстракта при разбавлении, выкипании или добавке DME |
| 7 | `yeast_pitch_rate_white` | `1.0.0` | Chris White & Jamil Zainasheff (*Yeast*, 2010), норма задачи дрожжей |
| 7 | `yeast_viability_exponential` | `1.0.0` | Экспоненциальное падение жизнеспособности жидких дрожжей (`21%/30 дн.`) |
| 7 | `yeast_starter_braukaiser` | `1.0.0` | Kai Troester (Braukaiser 2012), кусочно-линейный рост дрожжей в стартере |
| 8 | `unit_conversion_temperature` | `1.0.0` | SI / NIST конвертация температур (°C ↔ °F ↔ K) |
| 8 | `unit_conversion_volume` | `1.0.0` | NIST Handbook 44 конвертация объёмов (ml ↔ L ↔ fl oz ↔ qt ↔ US gal) |
| 8 | `unit_conversion_mass` | `1.0.0` | Международный фунт/унция (g ↔ kg ↔ oz ↔ lb) |
| 8 | `unit_conversion_pressure` | `1.0.0` | NIST конвертация давления (bar ↔ psi ↔ kPa) |
| 8 | `unit_conversion_color_ebc_srm` | `1.0.0` | Конвертация цветности пива (`EBC = 1.97 * SRM`) |

---

## Блок 1. Конвертации плотности и поправки измерений

### 1.1 `°Brix` / `°Plato` → `SG`
* **FormulaKey:** `brix_to_sg_lincoln`, `plato_to_sg_lincoln`
* **FormulaVersion:** `1.0.0`
* **Источник:** Lincoln / Brewer's Friend / стандартная аппроксимация таблиц ASBC (20°C/20°C).
* **Формула:**
  $$SG = 1 + \frac{E}{258.6 - \left(\frac{E}{258.2}\right) \cdot 227.1}$$
* **Диапазон применимости:** рекомендуемый $E \in [-2.0, 35.0]$; жёсткая граница $[-5.0, 50.0]$.
* **Эталонные векторы:** $E = 0.00 \implies 1.00000$; $E = 12.00 \implies 1.04838$; $E = 20.00 \implies 1.08298$.

### 1.2 `SG` → `°Plato`
* **FormulaKey:** `sg_to_plato_asbc`
* **FormulaVersion:** `1.0.0`
* **Источник:** ASBC Methods of Analysis (Beer-4).
* **Формула:** $P = -616.868 + 1111.14 \cdot SG - 630.272 \cdot SG^2 + 135.997 \cdot SG^3$ ($SG = 1.0 \implies 0.000\,^\circ\text{P}$).
* **Эталон:** $SG = 1.05000 \implies 12.388\,^\circ\text{P}$.

### 1.3 `SG` → `°Brix`
* **FormulaKey:** `sg_to_brix_poly`
* **FormulaVersion:** `1.0.0`
* **Источник:** Полином Brewer's Friend / Sean Terrill (2011).
* **Формула:** $B = (((182.4601 \cdot SG - 775.6821) \cdot SG + 1262.7794) \cdot SG - 669.5622)$ ($SG = 1.0 \implies 0.000\,^\circ\text{Bx}$).
* **Эталон:** $SG = 1.05000 \implies 12.387\,^\circ\text{Bx}$.

### 1.4 Температурная и калибровочная поправка ареометра
* **FormulaKey:** `hydrometer_temp_lyons`
* **FormulaVersion:** `1.0.0`
* **Источник:** Christopher Lyons (1995).
* **Формула:** $T_s = 1.8 T_{\text{sample,C}} + 32$, $T_c = 1.8 T_{\text{cal,C}} + 32$, $f(T) = 1.00130346 - 0.000134722124 T + 0.00000204052596 T^2 - 0.00000000232820948 T^3$, $SG_{\text{temp}} = SG_{\text{raw}} \cdot f(T_s)/f(T_c)$, плюс аддитивный `CalibrationOffset`.
* **Эталон:** $SG = 1.05000$, $T_s = 30\,^\circ\text{C}$, $T_c = 20\,^\circ\text{C}$ $\implies 1.05260$ ($\Delta = +0.00260$).

### 1.5 Поправка рефрактометра до брожения (`BeforeAlcohol`)
* **FormulaKey:** `refractometer_wcf`
* **FormulaVersion:** `1.0.0`
* **Источник:** Sean Terrill (2011).
* **Формула:** $B_{\text{wort}} = (B_{\text{raw}} + \text{Offset}_{\text{Brix}}) / \text{WCF}$.
* **Эталон:** $B_{\text{raw}} = 13.00$, $\text{WCF} = 1.04 \implies 12.500\,^\circ\text{Bx}$, $SG = 1.05048$.

### 1.6 Поправка рефрактометра при наличии алкоголя (`AlcoholPresent`)
* **FormulaKey:** `refractometer_terrill_cubic`, `refractometer_novotny_linear`
* **FormulaVersion:** `1.0.0`
* **Terrill Cubic (2011):** $FG = 1 - 0.0044993 OB + 0.011774 FB + 0.00027581 OB^2 - 0.0012717 FB^2 - 0.0000072800 OB^3 + 0.000063293 FB^3$. Эталон: $(12.50, 6.00) \implies FG = 1.01117$, $\text{ABV} = 5.23\%$.
* **Novotný Linear (2017):** $FG = 1 - 0.002349 OB + 0.006276 FB$. Эталон: $(12.50, 6.00) \implies FG = 1.00829$.

---

## Блок 2. Объёмы варки и ограничения оборудования

### 2.1 Водный баланс (прямой и обратный)
* **FormulaKey:** `volume_balance_forward`, `volume_balance_reverse`
* **FormulaVersion:** `1.0.0`
* **Эталон (прямой и обратный round-trip):** $V_{\text{mash}} = 15000$, $V_{\text{sparge}} = 14000$, $m_{\text{grain}} = 5000\text{ g}$, $r_{\text{abs}} = 0.8\text{ ml/g}$, $V_{\text{dead}} = 500$, $t = 60\text{ min}$, $r_{\text{boil}} = 3000\text{ ml/h}$, $s = 4\%$, $V_{\text{ktrub}} = 1000$, $V_{\text{hop}} = 200$, $V_{\text{ftrub}} = 1200$ $\implies$ `PreBoil = 24500`, `PostBoilHot = 21500`, `PostBoil = 20640`, `IntoFermenter = 19440`, `Packaged = 18240 ml`.

### 2.2 Объём затора (вытеснение зерна)
* **FormulaKey:** `mash_displacement_palmer`
* **FormulaVersion:** `1.0.0`
* **Формула:** $V_{\text{mashTotal}} = V_{\text{mashWater}} + 0.67 \cdot m_{\text{grain,g}}$ (при $m_{\text{grain}} > 0$).

### 2.3 Проверка ограничений оборудования
* **FormulaKey:** `equipment_constraints_check`
* **FormulaVersion:** `1.0.0`
* **Проверки:** `MaximumMashTunMl`, `MaximumWorkingMl` / `RecommendedWorkingMl` (`PreBoilMl ?? PostBoilHotMl ?? PostBoilMl`), `MinimumWorkingMl` (`PreBoilMl` и `PostBoilHotMl ?? PostBoilMl`), `MaximumFermentationMl`.

### 2.4 Оценка времени нагрева
* **FormulaKey:** `heating_time_thermodynamic`
* **FormulaVersion:** `1.0.0`
* **Константы:** для воды $c_p = 4.184\text{ J/(g}\cdot^\circ\text{C)}$, $\rho = 1.000\text{ g/ml}$; при переданной плотности сусла $SG > 1.000$ теплоёмкость корректируется по экстрактивности $c_{p,\text{wort}} = 4.184 \cdot (1 - 0.006 \cdot P)$.
* **Эталонные векторы** ($20000\text{ ml}$, $20 \to 100\,^\circ\text{C}$, $2000\text{ W}$, $\eta = 85\%$):
  * Вода (`SG = null`): $Q = 6694.40\text{ kJ}$, $t_{\min} = 3347.20\text{ s}$, $t_{\text{est}} = 3937.88\text{ s}$.
  * Сусло (`SG = 1.050`, $P = 12.388$, $c_p = 3.8730$): $Q = 6506.67\text{ kJ}$, $t_{\min} = 3253.34\text{ s}$, $t_{\text{est}} = 3827.46\text{ s}$.

### 2.5 Оценка времени нагрева по исторической скорости оборудования
* **FormulaKey:** `heating_time_historical_rate`
* **FormulaVersion:** `1.0.0`
* **Формула:** $t_s = (T_{\text{target}} - T_{\text{start}}) / r_{\text{C/s}}$. При одновременной передаче `HeatingPowerWatts` и `HistoricalHeatingRateCPerSecond` возвращается `ConflictingInputs`. `TheoreticalMinimumSeconds` помечается `Unavailable`.
* **Эталон:** $20 \to 100\,^\circ\text{C}$ при $r = 0.025\,^\circ\text{C/s}$ $\implies t = 3200.00\text{ s}$.

### 2.6 Оценка характеристик оборудования по истории варок
* **FormulaKey:** `equipment_performance_moving_average`
* **FormulaVersion:** `1.0.0`
* **Формула:** среднее арифметическое по последним $N$ (`SampleWindowSize`) валидным замерам скорости нагрева (`°C/s`) и выкипания (`ml/h`) без мутации профиля оборудования.
* **Эталон:** последние 3 валидных замера нагрева `[0.022, 0.024, 0.025]` $\implies 0.02367\,^\circ\text{C/s}$.

---

## Блок 3. Экстрактивность, горечь, цвет, алкоголь, калории и замены

### 3.1 Начальная плотность (`OG`) и пересчёт объёма при изменении засыпи
* **FormulaKey:** `og_metric_extract`, `batch_volume_for_target_og`
* **FormulaVersion:** `1.0.0`
* **Эталоны:** $5000\text{ g}$ $80\%$ `AsIs`, $\eta = 75\%$, $20000\text{ ml}$ $\implies 3000.00\text{ g}$, $14.183\,^\circ\text{P}$, $1.05762\text{ SG}$; при снижении до $4000\text{ g}$ и целевом $14.183\,^\circ\text{Bx}$ $\implies 15999.68\text{ ml}$.

### 3.2 Горечь (`IBU`) по Tinseth и вирпул/хоп-стенд по Malowicki
* **FormulaKey:** `tinseth_ibu`, `tinseth_malowicki_whirlpool_ibu`, `rager_ibu`
* **FormulaVersion:** `1.0.0`
* **Кипячение (Tinseth 1997):** $f_G = 1.65 \cdot 0.000125^{(SG_{\text{boil}}-1)}$, $f_T(t) = (1 - e^{-0.04 t})/4.15$, $k_{\text{form}} \in \{1.00, 1.02, 1.10\}$ (`WholeLeaf`, `Plug`, `Pellet`).
* **Вирпул / хоп-стенд (Malowicki 2005 Arrhenius — эквивалентное время кипячения):** при температуре $T_{\text{wp}} \in [40, 100]\,^\circ\text{C}$ ($T_K = T_{\text{wp}} + 273.15$):
  $$f_{\text{temp}}(T_{\text{wp}}) = \exp\left(-9773 \cdot \left(\frac{1}{T_K} - \frac{1}{373.15}\right)\right), \qquad t_{\text{eff}} = t_{\text{boil}} + t_{\text{wp}} \cdot f_{\text{temp}}(T_{\text{wp}})$$
  $$U = f_G \cdot f_T(t_{\text{eff}}) \cdot k_{\text{form}}$$
  Суммирование эквивалентных минут тепловой изомеризации гарантирует, что для комбинированных закладок (`BoilTime > 0` и `WhirlpoolTime > 0`) фактор времени строго ограничен асимптотой Тинсета $1/4.15 \approx 0.2410$. Ниже $40\,^\circ\text{C}$ термическая изомеризация принимается за $0$ с `LowWhirlpoolTemperatureWarning`.
* **Эталоны** ($30\text{ g}$, $12\%$ AA, $SG_{\text{boil}} = 1.050$, $20000\text{ ml}$):
  * Кипячение $60\text{ мин}$: `WholeLeaf = 41.52`, `Plug = 42.35`, `Pellet = 45.67 IBU`.
  * Вирпул `Pellet` $20\text{ мин}$ при $80\,^\circ\text{C}$: $f_{\text{temp}} = 0.2269$, $t_{\text{eff}} = 4.538\text{ мин}$, $U = 0.04632$, `IBU = 8.34`.
  * Комбинированный `WholeLeaf` $60\text{ мин}$ кипячения + $30\text{ мин}$ вирпул при $95\,^\circ\text{C}$: $t_{\text{eff}} = 81.02\text{ мин}$, $f_T = 0.23153 < 0.24096$, $U = 0.24375$, `IBU = 43.88`.
* **Rager (1990, `IbuMethod.Rager`):**
  $$U_{\text{base}}(t_{\text{eff}}) = \frac{18.11 + 13.86 \cdot \tanh\left(\frac{t_{\text{eff}} - 31.32}{18.27}\right)}{100}, \qquad GA = \max\left(0, \frac{SG_{\text{boil}} - 1.050}{0.2}\right), \qquad U = \frac{U_{\text{base}} \cdot k_{\text{form}}}{1 + GA}$$
  Эталоны ($30\text{ g}$, $12\%$ AA, $60\text{ мин}$, $20000\text{ ml}$): $1.050$ `WholeLeaf` $\implies U = 0.30820$, `55.48 IBU`; `Pellet` $\implies 61.02\text{ IBU}$; $1.070$ `WholeLeaf` ($GA = 0.1$) $\implies U = 0.28018$, `50.43 IBU`.

### 3.3 Цвет (`EBC`) по Morey
* **FormulaKey:** `morey_color_ebc`
* **FormulaVersion:** `1.0.0`
* **Формула:** $\text{MCU} = \sum \frac{(m_i/453.59237)(\text{EBC}_i/1.97)}{V/3785.411784}$, $\text{SRM} = 1.4922 \cdot \text{MCU}^{0.6859}$, $\text{EBC} = 1.97 \cdot \text{SRM}$.
* **Эталон:** $5000\text{ g}$ $5.0\text{ EBC}$ на $20000\text{ ml}$ $\implies \text{MCU} = 5.2953$, $\text{SRM} = 4.68$, $\text{EBC} = 9.22$.

### 3.4 Прогноз `FG`, аттенюация, `ABV` и калорийность (ASBC Beer-6 & Beer-33)
* **FormulaKey:** `yeast_attenuation_fg_prediction`, `asbc_balling_abv`, `asbc_beer33_calories`
* **FormulaVersion:** `1.0.0`
* **Калорийность и углеводы (ASBC Beer-33):**
  $$\text{kcal/100 ml} = (6.9 \cdot ABW\% + 4.0 \cdot \max(0, RE - 0.1)) \cdot FG$$
  $$\text{Carbs g/100 ml} = \max(0, RE - 0.1) \cdot FG, \qquad \text{kcal/500 ml} = 5 \cdot (\text{kcal/100 ml})$$
* **Эталон** ($OG = 1.050$, $FG = 1.010$): $AA = 79.33\%$, $RE = 4.337\,^\circ\text{P}$, $RA = 64.99\%$, $ABW = 4.16\%$, $ABV = 5.32\%$, `46.12 kcal/100ml`, `230.6 kcal/500ml`, `4.28 g/100ml`.

### 3.5 Замена хмеля и солода
* **FormulaKey:** `hop_substitution_ibu_preserving`, `fermentable_substitution_extract_preserving`
* **FormulaVersion:** `1.0.0`
* **Эталоны:** Magnum $30\text{ g}$ $12\% \to 14.2\%$ $\implies 25.35\text{ g}$ (`WholeLeaf` $\to$ `Pellet` $\implies 23.05\text{ g}$); солод $5000\text{ g}$ $80\% \to 75\%$ $\implies 5333.33\text{ g}$.

### 3.6 Старение хмеля при хранении
* **FormulaKey:** `garetz_hop_aging`
* **FormulaVersion:** `1.0.0`
* **Источник:** Mark Garetz (1994), *Using Hops*.
* **Формулы:**
  $$TF = 2^{(T_C - 20)/15}, \qquad k_{20} = -\frac{\ln(1 - \text{HSI}/100)}{182.5}, \qquad AA(t) = AA_0 \cdot e^{-k_{20} \cdot TF \cdot SF \cdot t_{\text{days}}}$$
  где $SF$: `LooseOpen = 1.00`, `PolyBarrier = 0.75`, `VacuumMylar = 0.50` (или `CustomStorageFactor`).
* **Эталоны:** Cascade $6.0\%$, $\text{HSI}=50\%$, $182.5\text{ дн.}$ при $20\,^\circ\text{C}$ открыто $\implies 3.00\%$ ($50.0\%$); за $365\text{ дн.}$ при $-10\,^\circ\text{C}$ в вакууме $\implies 5.05\%$ ($84.1\%$); Magnum $12.0\%$, $\text{HSI}=20\%$, $365\text{ дн.}$ при $5\,^\circ\text{C}$ в вакууме $\implies 10.73\%$ ($89.4\%$).

### 3.7 Комплексное масштабирование рецепта
* **FormulaKey:** `recipe_scaling_volume_efficiency_ibu`
* **FormulaVersion:** `1.0.0`
* **Правила:** затираемые ферментируемые масштабируются на $(V_{\text{target}}/V_{\text{orig}})\cdot(\eta_{\text{orig}}/\eta_{\text{target}})$, прямые добавки/сахара/дрожжи — на $V_{\text{target}}/V_{\text{orig}}$; хмель с известными `AA%`, формой и плотностями кипячения пересчитывается с сохранением IBU $m_{\text{new}} = m_{\text{orig}}\cdot(V_{\text{target}}/V_{\text{orig}})\cdot(U_{\text{orig}}/U_{\text{target}})$, иначе выполняется линейное масштабирование с `HopScalingLinearFallbackWarning`.
* **Эталон:** $20\text{ L} \to 25\text{ L}$, $75\% \to 70\%$: солод $5000\text{ g} \to 6696.43\text{ g}$, сахар $500\text{ g} \to 625.00\text{ g}$, Magnum $30\text{ g}$ ($1.050 \to 1.060$ SG) $\to 41.03\text{ g}$ (`41.52 IBU`).

---

## Блок 4. Химия воды и прогноз pH затора

### 4.1 Вклад солей (стехиометрия IUPAC)
* **FormulaKey:** `water_salt_stoichiometry`
* **FormulaVersion:** `1.0.0`
* **Коэффициенты (`ppm` от $1\text{ g}$ соли на $1000\text{ ml}$):** `Gypsum` (Ca 232.78, SO4 557.94), `CalciumChlorideDihydrate` (Ca 272.62, Cl 482.32), `CalciumChlorideAnhydrous` (Ca 361.13, Cl 638.91), `EpsomSalt` (Mg 98.61, SO4 389.74), `BakingSoda` (Na 273.67, HCO3 726.33), `TableSalt` (Na 393.37, Cl 606.63), `Chalk` (Ca 400.43, HCO3 1219.28 + `ChalkLowSolubilityWarning`), `SlakedLime` (Ca 540.91, HCO3 1647.04).
* **Эталон:** $4\text{ g}$ Gypsum + $2\text{ g}$ $\text{CaCl}_2\cdot 2\text{H}_2\text{O}$ в $20\text{ L}$ RO $\implies \text{Ca} = 73.82$, $\text{SO}_4 = 111.59$, $\text{Cl} = 48.23\text{ ppm}$, $\text{SO}_4:\text{Cl} = 2.31$.

### 4.2 Влияние кислот на щёлочность и анионы
* **FormulaKey:** `water_acid_alkalinity`
* **FormulaVersion:** `2.0.0`
* **Правила входов:** требуются подтверждённая основа концентрации `AcidConcentrationBasis.MassFraction` (`% w/w`) и, при дозировании в объёме (`ml`), явно переданная плотность раствора `DensityGPerMl` (`g/ml`, $> 0$); скрытые полиномы оценки плотности не применяются. Объёмная доля (`VolumeFraction`) без подтверждённого эквивалента `% w/w` не подставляется в массовую формулу. Нулевая доза (`0 g` или `0 ml`) остаётся нулевой без требования концентрации, основы или плотности.
* **Константы** ($1\text{ mEq/L} \equiv 61.017\text{ ppm HCO}_3^- \equiv 50.043\text{ ppm CaCO}_3$, диссоциация при заторном pH $5.4$):
  * `Lactic` ($M = 90.08$, $\alpha_{5.4} = 0.972$).
  * `Phosphoric` ($M = 98.00$, $\alpha_{5.4} = 1.015$).
  * `Sulfuric` ($M = 98.079$, $2.0\text{ eq/mol}$, $\text{SO}_4^{2-}$ $M = 96.0626$).
  * `Hydrochloric` ($M = 36.461$, $1.0\text{ eq/mol}$, $\text{Cl}^-$ $M = 35.453$).
  * `Citric` ($M = 192.124$, $\alpha_{5.4} = 1.901$ по Хендерсону–Хассельбальху при $\text{p}K_a = 3.13, 4.76, 6.40$).
* **Эталоны:**
  * `Citric`: $2.0\text{ g}$ безводной лимонной кислоты ($100\%\text{ w/w}$) в $20000\text{ ml}$ воды ($150\text{ ppm HCO}_3$) $\implies -60.37\text{ ppm HCO}_3 \implies 89.63\text{ ppm HCO}_3$.
  * `Phosphoric`: $1.0\text{ ml}$ ($10\%\text{ w/w}$, $\rho = 1.2\text{ g/ml}$) или $1.2\text{ g}$ ($10\%\text{ w/w}$) в $10000\text{ ml}$ воды ($160\text{ ppm HCO}_3$) $\implies 0.12\text{ g}$ чистой кислоты $\implies 152.42\text{ ppm HCO}_3$.

### 4.3 Остаточная щёлочность (Kolbach 1953), подбор доз солей с лимитами склада и оценка стиля
* **FormulaKey:** `kolbach_residual_alkalinity` (`1.0.0`), `water_salt_nnls_solver` (`1.1.0`), `water_profile_style_evaluation` (`1.0.0`)
* **Складские лимиты и баланс Cl/SO4 (`water_salt_nnls_solver` v1.1.0):** бокс-ограничение $0 \le m_j \le m_{\max,j}$ (`MaxSaltMassesG`, `0` = соль недоступна, `< 0` = ошибка `NegativeMass`), плюс мягкий квадратичный ориентир `ChlorideSulfatePreference` (`Malt`: $r^* = 0.5$, `Balanced`: $r^* = 1.0$, `Hop`: $r^* = 2.0$, вес $w_{\text{pref}} = 15 \ll w_{\text{out}} = 10000$).
* **Оценка профиля воды против стиля (`water_profile_style_evaluation`):** классификация 6 ионов (`BelowMin`, `InRange`, `AboveMax`, `Unknown`, `NoTarget`) и полосы баланса `SO4:Cl` (`Malt <= 0.75`, `Balanced (0.75, 1.35)`, `Hop >= 1.35`).
* **Независимые профили воды:** `MashSourceProfile` и `SpargeSourceProfile` имеют приоритет над общим `SourceProfile` для своей стадии (с предупреждением `StageSourceProfileOverridesDefaultWarning` при отличии от заданного `SourceProfile`).
* **Эталоны:** $\text{Ca} = 70$, $\text{Mg} = 17$, $\text{HCO}_3 = 122.034 \implies \text{Alk} = 100.09$, $RA = 40.09$, $\text{Hardness} = 244.80\text{ ppm as CaCO}_3$; West Coast IPA RO $20\text{ L}$ $\implies 7.21\text{ g}$ Gypsum, $2.12\text{ g}$ $\text{CaCl}_2\cdot 2\text{H}_2\text{O}$, $1.86\text{ g}$ Epsom.

### 4.4 Прогноз pH затора (при 20 °C)
* **FormulaKey:** `troester_mph_mash_ph`
* **FormulaVersion:** `1.0.0`
* **Источник:** Kai Troester (Braukaiser 2012) / MpH Water Calculator.
* **Формулы:**
  $$C_{\text{grain}} = \sum_i \frac{m_{i,\text{g}}}{1000} \cdot B_i, \qquad \text{pH}_{\text{DI}} = \frac{\sum_i \frac{m_{i,\text{g}}}{1000} \cdot B_i \cdot \text{pH}_{\text{DI},i}}{C_{\text{grain}}}$$
  $$\Delta\text{pH} = \frac{(RA_{\text{CaCO}_3} / 50.043) \cdot (V_{\text{mash,ml}} / 1000)}{C_{\text{grain}}}, \qquad \text{pH}_{20^\circ\text{C}} = \text{pH}_{\text{DI}} + \Delta\text{pH}$$
  Предупреждение `OutOfRangeMashPhWarning` вне $[5.20, 5.60]$. Отрицательная щёлочность воды при подкислении мягкой/RO-воды допустима для снижения pH затора ниже $\text{pH}_{\text{DI}}$ и не вызывает `ExcessiveAcidNeutralizationWarning`, пока итоговый $\text{pH}_{20^\circ\text{C}} \ge 5.20$.
* **Эталоны:**
  * $5000\text{ g}$ Pilsner ($\text{pH}_{\text{DI}} = 5.75$, $B = 45\text{ mEq/(kg}\cdot\text{pH)}$) в $15000\text{ ml}$ воды ($RA = 40.09$) $\implies C_{\text{grain}} = 225.00\text{ mEq/pH}$, $\Delta\text{pH} = +0.053$, $\text{pH}_{20^\circ\text{C}} = 5.80$.
  * $5000\text{ g}$ Pilsner в $15000\text{ ml}$ RO-воды + $6.0\text{ ml}$ молочной $88\%$ $\implies \Delta\text{pH} = -0.305$, $\text{pH}_{20^\circ\text{C}} = 5.44$ (без предупреждений).

### 4.5 Корректировка измеренного pH затора (обратная модель Troester / MpH)
* **FormulaKey:** `troester_mph_mash_ph_correction`
* **FormulaVersion:** `2.0.0`
* **Формулы:** $\Delta\text{pH} = \text{pH}_{\text{target}} - \text{pH}_{\text{measured}}$, $\Delta\text{mEq} = |\Delta\text{pH}| \cdot C_{\text{grain}}$; для снижения pH перевод $\Delta\text{mEq}$ в массу кислоты требует подтверждённой массовой доли `AcidConcentrationBasis.MassFraction` (`% w/w`), а расчёт объёма $V_{\text{ml}} = m_{\text{g}} / \rho_{\text{supplied}}$ использует только явно переданную плотность `AcidDensityGPerMl` (`Partial` с валидными граммами и недоступными `ml` при отсутствии плотности; обе единицы недоступны при неизвестной или объёмной основе); для повышения — масса `BakingSoda`, `SlakedLime` или `Chalk` (+ `ChalkLowSolubilityWarning`).
* **Эталоны** ($C_{\text{grain}} = 225\text{ mEq/pH}$, $15000\text{ ml}$): $5.80 \to 5.40$ ($90\text{ mEq}$): молочная $88\%\text{ w/w}$ ($\rho = 1.20568\text{ g/ml}$) $\implies 9.48\text{ g} / 7.86\text{ ml}$; лимонная $100\%\text{ w/w}$ $\implies 9.10\text{ g}$; $5.00 \to 5.40$: `BakingSoda` $\implies 7.56\text{ g}$ ($+137.94\text{ ppm Na}$).

---

## Блок 5. Карбонизация (`ICarbonationCalculator`)

### 5.1 Остаточный растворённый $\text{CO}_2$
* **FormulaKey:** `residual_co2_asbc_poly`
* **FormulaVersion:** `1.0.0`
* **Источник:** ASBC / Brewer's Friend ($T_F = 1.8 T_C + 32$).
* **Формула:** $V_{\text{res}} = 3.0378 - 0.050062 \cdot T_F + 0.00026555 \cdot T_F^2$.
* **Эталон:** $20\,^\circ\text{C}$ ($68\,^\circ\text{F}$) $\implies V_{\text{res}} = 0.861\text{ vol}$.

### 5.2 Карбонизация праймером-сахаром
* **FormulaKey:** `priming_sugar_stoichiometry`
* **FormulaVersion:** `1.0.0`
* **Константы:** $1\text{ vol CO}_2 = 1.977\text{ g/L}$ (при STP $0\,^\circ\text{C}, 1\text{ atm}$); выход $\text{CO}_2$ (`g CO2 / g` с учётом ~96% ферментации дрожжами): `Sucrose = 0.494`, `DextroseMonohydrate = 0.426`, `DextroseAnhydrous = 0.469`, `DryMaltExtract = 0.350`, `LiquidMaltExtract = 0.280`, `Honey = 0.390`, либо явный `CustomCo2YieldGPerG`.
* **Формулы:** $m_{\text{CO}_2} = (V_{\text{target}} - V_{\text{res}}) \cdot (V_{\text{beer,ml}}/1000) \cdot 1.977$, $m_{\text{primer}} = m_{\text{CO}_2} / y_{\text{CO}_2}$.
* **Эталоны** ($20000\text{ ml}$, $20\,^\circ\text{C}$, цель $2.50\text{ vol}$, $m_{\text{CO}_2} = 64.79\text{ g}$): `Sucrose = 131.15 g` (`6.56 g/L`), `DextroseMonohydrate = 152.08 g` (`7.60 g/L`), `DryMaltExtract = 185.11 g` (`9.26 g/L`).

### 5.3 Карбонизация шпайзе или кройценом
* **FormulaKey:** `speise_kraeusen_braukaiser`
* **FormulaVersion:** `1.0.0`
* **Источник:** Kai Troester (Braukaiser) / стехиометрия Balling ($0.46286\text{ g CO}_2$ на $1\text{ g}$ сброженного реального экстракта).
* **Формулы:**
  $$Y_{\text{CO}_2,\text{g/L}} = 10 \cdot SG_{\text{add}} \cdot 0.8192 \cdot (P_{\text{add}} - P_{\text{FG}}) \cdot 0.46286$$
  $$V_{\text{add,ml}} = \frac{V_{\text{beer,ml}} \cdot (V_{\text{target}} - V_{\text{res}}) \cdot 1.977}{Y_{\text{CO}_2,\text{g/L}} - (V_{\text{target}} - V_{\text{res,add}}) \cdot 1.977}$$
  Для `Speise` $V_{\text{res,add}} = 0$; для `Kraeusen` по умолчанию $V_{\text{res,add}} = V_{\text{res}}$ (можно переопределить).
* **Эталон:** $20000\text{ ml}$, $20\,^\circ\text{C}$, цель $2.50\text{ vol}$, `OG = 1.050`, `FG = 1.010` $\implies Y = 39.12\text{ g/L}$, $V_{\text{speise}} = 1895.4\text{ ml}$, итого $21895.4\text{ ml}$.

### 5.4 Принудительная карбонизация и шпунтование (давление ↔ $\text{CO}_2$)
* **FormulaKey:** `forced_carbonation_zahm_nagel`
* **FormulaVersion:** `1.0.0`
* **Источник:** ASBC / Zahm & Nagel (1950); $1\text{ psi} = 0.0689475729\text{ bar}$.
* **Формула:**
  $$P_{\text{psi,sea}} = -16.6999 - 0.0101059 T_F + 0.00116512 T_F^2 + 0.173354 T_F V + 4.24267 V - 0.0684226 V^2$$
  Компенсация высоты над уровнем моря (барометрическая формула ISA): $\Delta P_{\text{bar}} = 1.01325 \cdot (1 - (1 - 2.25577\cdot 10^{-5} h)^{5.25588})$. Обратный расчёт $V(P, T)$ требует явной температуры `BeerTempC` (без скрытого дефолта) и допускает симметричный диапазон манометрического давления $(-P_{\text{ambient}}, 10\text{ bar}]$ с предупреждением `NegativeCalculatedPressure` при субатмосферном давлении ($< 0\text{ bar}$).
* **Эталоны:**
  * $V = 2.50\text{ vol}$, $h = 0\text{ m}$: $4\,^\circ\text{C} \implies 0.818\text{ bar}$ ($11.86\text{ psi}$); $10\,^\circ\text{C} \implies 1.210\text{ bar}$ ($17.56\text{ psi}$); $20\,^\circ\text{C} \implies 1.906\text{ bar}$ ($27.65\text{ psi}$).
  * Субатмосферный round-trip: $V = 1.00\text{ vol}$ при $0\,^\circ\text{C}$ $\iff -0.421\text{ bar}$ ($-6.11\text{ psi}$).

---

## Блок 6. Инфузионное затирание и корректировка сусла (`IMashAndBoilAdjustmentCalculator`)

### 6.1 Температура воды для затирания (Strike Water)
* **FormulaKey:** `strike_water_palmer`
* **FormulaVersion:** `1.0.0`
* **Источник:** John Palmer, *How to Brew* (метрическое отношение теплоёмкостей солода и воды $c_{p,\text{malt}}/c_{p,\text{water}} = 0.41$).
* **Формула:**
  $$T_{\text{strike}} = T_{\text{mash}} + \frac{0.41 \cdot m_{\text{grain,g}} \cdot (T_{\text{mash}} - T_{\text{grain}}) + M_{\text{tun,g}} \cdot (T_{\text{mash}} - T_{\text{tun}})}{V_{\text{water,ml}}}$$
* **Эталон:** $5000\text{ g}$ @ $20\,^\circ\text{C}$, $15000\text{ ml}$, цель $67\,^\circ\text{C}$ $\implies T_{\text{strike}} = 73.42\,^\circ\text{C}$.

### 6.2 Ступенчатая инфузия (Step Infusion)
* **FormulaKey:** `step_infusion_palmer`
* **FormulaVersion:** `1.0.0`
* **Формула:**
  $$V_{\text{inf,ml}} = \frac{(T_{\text{target}} - T_{\text{cur}}) \cdot (0.41 \cdot m_{\text{grain,g}} + V_{\text{water,ml}} + M_{\text{tun,g}})}{T_{\text{inf}} - T_{\text{target}}}$$
* **Эталон:** $5000\text{ g}$, $12000\text{ ml}$ @ $52\,^\circ\text{C} \to 66\,^\circ\text{C}$ водой $100\,^\circ\text{C}$ $\implies V_{\text{inf}} = 5785.29\text{ ml}$.

### 6.3 Разбавление, выкипание и добавка экстракта (DME)
* **FormulaKey:** `wort_dilution_boiloff_extract_balance`
* **FormulaVersion:** `1.0.0`
* **Формулы:**
  * Масса сусла и экстракта: $M_{\text{cur}} = V_{\text{cur}} \cdot SG_{\text{cur}}$, $E_{\text{cur}} = M_{\text{cur}} \cdot (P_{\text{cur}} / 100)$.
  * Сценарий А (разбавление / выкипание при неизменном $E_{\text{cur}}$): $V_{\text{boilOff}} = E_{\text{cur}} / (SG_{\text{target}} \cdot P_{\text{target}} / 100)$.
  * Сценарий Б (добавка DME/сахара без потери воды, точный массовый баланс):
    $$m_{\text{extract}} = \frac{M_{\text{cur}} \cdot (P_{\text{target}} / 100) - E_{\text{cur}}}{1 - P_{\text{target}} / 100}, \qquad m_{\text{add}} = \frac{m_{\text{extract}}}{\text{yield} / 100}, \qquad V_{\text{afterExtract}} = \frac{M_{\text{cur}} + m_{\text{extract}}}{SG_{\text{target}}}$$
  * В режиме `BoilOffOrAddExtract` оба итоговых объёма возвращаются раздельно (`ResultingVolumeAfterBoilOffMl` и `ResultingVolumeAfterExtractAdditionMl`), а общее `ResultingVolumeMl` помечается `Unavailable` во избежание путаницы.
* **Эталоны:**
  * Разбавление $20000\text{ ml}$ $1.060 \to 1.050\text{ SG}$ $\implies +4026.80\text{ ml}$ воды ($V = 24026.80\text{ ml}$).
  * Концентрирование $20000\text{ ml}$ $1.045 \to 1.055\text{ SG}$: выкипание $3655.17\text{ ml}$ (`ResultingVolumeAfterBoilOffMl = 16344.83 ml`) ИЛИ добавка $604.23\text{ g}$ DME $95\%$ (`ResultingVolumeAfterExtractAdditionMl = 20354.52 ml`).
  * Прямое упаривание $24000\text{ ml}$ $1.045\text{ SG} - 4000\text{ ml}$ $\implies 1.05396\text{ SG}$ ($13.321\,^\circ\text{P}$).

---

## Блок 7. Задача дрожжей и стартер (`IYeastPitchingCalculator`)

### 7.1 Норма задачи дрожжей
* **FormulaKey:** `yeast_pitch_rate_white`
* **FormulaVersion:** `1.0.0`
* **Источник:** Chris White & Jamil Zainasheff, *Yeast* (2010).
* **Формула:** $\text{Cells}_B = r \cdot V_{\text{ml}} \cdot P / 1000$, где пресеты $r$ (`M cells / ml / °P`): `AleStandard = 0.75`, `HybridOrStrongAle = 1.00`, `LagerStandard = 1.50`, `HighGravityLager = 2.00` (либо явный `PitchRateMillionCellsPerMlPerPlato`).
* **Эталоны** ($20000\text{ ml}$, $1.050\text{ SG} = 12.388\,^\circ\text{P}$): `AleStandard = 185.81 B`, `LagerStandard = 371.63 B`.

### 7.2 Жизнеспособность жидких дрожжей по возрасту
* **FormulaKey:** `yeast_viability_exponential`
* **FormulaVersion:** `1.0.0`
* **Формула:** $\text{Viability}\% = 100 \cdot 0.79^{(t_{\text{days}} / 30)}$ (предупреждение `VeryLowYeastViabilityWarning` ниже $20\%$).
* **Эталоны:** $30\text{ дн.} \implies 79.00\%$; $60\text{ дн.} \implies 62.41\%$; $90\text{ дн.} \implies 49.30\%$.

### 7.3 Рост клеток в стартере (Braukaiser 2012)
* **FormulaKey:** `yeast_starter_braukaiser`
* **FormulaVersion:** `1.0.0`
* **Источник:** Kai Troester (Braukaiser, 2012).
* **Формулы:** $m_{\text{ext}} = V_{\text{starter,ml}} \cdot SG \cdot (P / 100)$, $x = \text{Cells}_{0,B} / m_{\text{ext}}$:
  $$y_{\text{stir}}(x) = \begin{cases} 1.4, & x < 1.4 \\ 2.33 - 0.67 x, & 1.4 \le x < 3.5 \\ 0, & x \ge 3.5 \end{cases}$$
  Множитель аэрации: `StirPlate = 1.00`, `IntermittentShaking = 0.65`, `NoAgitation = 0.40`.
  $$\Delta\text{Cells}_B = m_{\text{ext}} \cdot y_{\text{stir}}(x) \cdot k_{\text{aer}}, \qquad \text{Cells}_{\text{final},B} = \text{Cells}_{0,B} + \Delta\text{Cells}_B$$
* **Эталоны** ($100\text{ B}$ клеток, $1.036\text{ SG}$, `StirPlate`):
  * $2000\text{ ml}$ $\implies 186.99\text{ g}$ экстракта, $+261.78\text{ B}$, итог $361.78\text{ B}$ ($3.62\times$).
  * $500\text{ ml}$ $\implies 46.75\text{ g}$ экстракта, $+41.92\text{ B}$, итог $141.92\text{ B}$ ($1.42\times$).

---

## Блок 8. Конвертация отображаемых единиц (`IUnitConversionCalculator`)

### 8.1 Температура, объём, масса, давление и цвет
* **FormulaKey:** `unit_conversion_temperature`, `unit_conversion_volume`, `unit_conversion_mass`, `unit_conversion_pressure`, `unit_conversion_color_ebc_srm`
* **FormulaVersion:** `1.0.0`
* **Точные константы (SI / NIST Handbook 44 / ASBC):**
  * Температура: ${^\circ\text{F}} = 1.8\cdot{^\circ\text{C}} + 32$, $\text{K} = {^\circ\text{C}} + 273.15$ (валидация $\ge -273.15\,^\circ\text{C}$).
  * Объём: $1\text{ L} = 1000\text{ ml}$, $1\text{ US gal} = 3785.411784\text{ ml}$, $1\text{ US qt} = 946.352946\text{ ml}$, $1\text{ US fl oz} = 29.5735295625\text{ ml}$.
  * Масса: $1\text{ kg} = 1000\text{ g}$, $1\text{ lb} = 453.59237\text{ g}$, $1\text{ oz} = 28.349523125\text{ g}$.
  * Давление: $1\text{ psi} = 0.0689475729\text{ bar}$, $1\text{ bar} = 100\text{ kPa}$ (валидация $\ge -1.01325\text{ bar}$).
  * Цвет: $\text{EBC} = 1.97 \cdot \text{SRM}$, $\text{SRM} = \text{EBC} / 1.97$.
* **Эталонные векторы:** $100\,^\circ\text{C} = 212.00\,^\circ\text{F} = 373.15\text{ K}$; $5\text{ US gal} = 18927.06\text{ ml}$; $10\text{ lb} = 4535.92\text{ g}$; $12\text{ psi} = 0.8274\text{ bar} = 82.74\text{ kPa}$; $19.70\text{ EBC} = 10.00\text{ SRM}$.
