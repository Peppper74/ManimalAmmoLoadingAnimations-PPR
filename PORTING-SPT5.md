# Port: Manimal's Ammo Loading Animations → SPT 5.0 (IL2CPP / BepInEx 6 / .NET 10)

Исходник: `F:\SPT Mods\ManimalAmmoLoadingAnimations-PPR` (SPT 4.1, Mono, netstandard2.1) — не изменялся.
Порт: `F:\SPT Mods\ManimalAmmoLoadingAnimations-5.0`.

## 1. Что выкинуто и почему

| Убрано | Причина |
|---|---|
| `WTT-ClientCommonLib` + `[CustomParent]` + класс `LoadAmmoBundleItem` | для 5.0 не существует (`lib/netstandard2.1`, собрана против Mono-сборки EFT 4.1). Заменено проверкой `item.StringTemplateId == tpl` |
| `WTT-ServerCommonLib` + `db/CustomItems/*.jsonc` + `db/CustomParents/*.jsonc` | заменено нативным `CustomItemService.CreateItemFromClone(...)` |
| `LoadAmmoAnimClientFika` + `FikaCompatModule` | Fika под 5.0 отсутствует; проект удалён из дерева |
| Кастомный parent-узел (`8a3f72c1...`) | не нужен: клон наследует parent `/5447e0e74bdc2d3c308b4567` (SpecItem), как у ванильного PortableRangeFinder |
| Корутины (`StartCoroutine`) | в IL2CPP нельзя запустить managed `IEnumerator`. Заменены на `Ticker` + `IJob` |
| `Player.Proceed<T>`, `smethod_1/7/8`, `Delegate8` | обфусцированные Mono-имена; заменены на `Player.ItemHandsController.CreateItemHandsController<T>` + `Player.UsableItemController.Setup<T>` |
| Прогрев бандла в начале рейда (`RaidStartBundleWarmPatch`) | заменён на `BundleRetainer.Ensure()` перед спавном: SPT только регистрирует бандл в манифесте, а в память его надо явно занять `Retain`, иначе `CreateItemUsablePrefab` бросает `"<key> is not loaded"` |
| Подмена задержки первого патрона (`method_5`) | в 5.0 это `Method_Private_Task_0`, возвращающий `Il2CppSystem.Threading.Tasks.Task`; подменить managed-таской нельзя. Клип draw (0.867 с) может пересекаться с первым патроном |

## 2. Архитектура после порта

- **Предмет**: серверный клон `PortableRangeFinder` (`61605ddea09d851a0a0c1bbc`) → `UsePrefab.path = manimal/stanags_container.bundle`.
- **Контроллер**: `Player.ItemHandsController.CreateItemHandsController<EFT.ClientUsableItemController>(player, item, usePrefabFactory)` → `Player.UsableItemController.Setup<...>` → `player.SpawnController(...)`. Используются только типы игры — **ни одного инжектированного подкласса и ни одного generic-вызова с кастомным аргументом**.
- **Анимация**: postfix на `Player.UsableItemController.InitializeController(Player, WeaponPrefab)` — находит `Animator` в префабе бандла, играет `OUT TO USE S` (layer 1), ставит `Active=true`.
- **Цикл**: `Ticker` (инжектированный `LoadAmmoAnimTicker`, `ClassInjector`) каждый кадр гоняет задания: старт → ожидание → teardown/смена меша.
- **Бандлы**: `bundles.json` в папке серверного мода; `SPTarkov.Server.Core` сам читает манифест (`BundleLoader.LoadBundlesAsync`, строки `Loading bundles for …`, `Could not find bundle manifest for mod …`).
- **CLA**: три патча совместимости включаются только если в chainloader есть плагин с `continuousloadammo` в GUID.

## 3. Проверено в игре

| Что | Доказательство (LogOutput.log) |
|---|---|
| Клиент и сервер собираются | `Ошибок: 0`; md5 деплоя совпадает с `bin` |
| Предмет регистрируется | `Mod: com.manimal.loadammoanim added item: 69d69c70ed183ba9c882f7f7` + `[LoadAmmoAnim] bundle item … registered` |
| Нет ошибки таксономии | `No C# type for taxonomy node with id 69d69c70…` — 0 вхождений |
| Плагин и патчи | `patch groups failed: 0`, `Registered mono type Manimal.LoadAmmoAnim.LoadAmmoAnimTicker` |
| Бандл занимается | `[bundle] retained 'manimal/stanags_container.bundle' (Retain)` один раз за рейд |
| Предмет создаётся | `[spec] ItemFactory source: Singleton<ItemFactory>` + `[driver] bundle item created` |
| Контроллер и аниматор | `[driver] bundle controller spawned`, `[driver] animator bound, draw clip started` |
| Завершение по факту | `[driver] loading finished (count=N)` / `[driver] mag full (24)` → `ending animation (putAway=True)` |
| Без NRE от мода | `ErrorLog.log` = 0 байт; `[guards] suppressed` ни разу |
| CLA совместимость | `Continuous Load Ammo: Hands change ignored: LoadAmmoAnim swaps the hands controller during loading` |

## 4. Что осталось непортированным

- **Fika-синхронизация** — отдельный DLL удалён, Fika под 5.0 нет.
- **Растяжка задержки первого патрона под длину draw-клипа** — в 5.0 пер-патронная пауза это `Method_Private_Task_0`, возвращающая `Il2CppSystem…Task`; подменить managed-таской нельзя.
- **Прогрев бандла на старте рейда** — заменён на ожидание при первой зарядке (до 3 с); первая анимация в рейде может начаться с задержкой.

## 5. Известные риски

- `ClientUsableItemController` может ожидать данные, которых у бандла нет → увидим `[driver] spawn failed` или NRE в `InitializeController`.
- Если `ItemFactory.CreateItem` вернёт `null` для нашего tpl → `[driver] could not create bundle item`.
- `Player.UsableItemController.InitializeController` может не вызываться (если `Setup` его не дергает) → `[driver] bundle prefab has no Animator` не будет, но и анимации не будет; тогда надо цепляться к `Setup`/`Spawn`.
- Гварды PWA/VisualPass — эвристика; при исключении внутри префикса они просто не вмешиваются.

## 6. Сборка и деплой

```bash
cd "F:/SPT Mods/ManimalAmmoLoadingAnimations-PPR/LoadAmmoAnimClient" && dotnet build -c Release
cd "F:/SPT Mods/ManimalAmmoLoadingAnimations-PPR/LoadAmmoAnimServer" && dotnet build -c Release
```

PostBuild копирует:
- клиент → `E:\EscapeFromTarkov\BepInEx\plugins\LoadAmmoAnim\`
- сервер + `bundles.json` + бандл → `E:\EscapeFromTarkov\SPT_Runtime\user\mods\LoadAmmoAnimServer\`

Game должен быть закрыт, иначе `MSB3021` (файл занят).


## 7. Обновление клиента до Unity 6 (1.3.5.1 / 48982)

Клиент переехал с Unity 2022.3 на **Unity 6 (6000.5.7f1)**, а бандл мода собран в 2022.3.43f1.
Что это сломало и что сделано:

| Симптом | Причина | Решение |
|---|---|---|
| Все 17 материалов бандла фиолетовые (`Hidden/InternalErrorShader`) | материалы ссылаются на шейдеры игрового `shaders` бандла по GUID; Unity 6 пересобрала их, ссылки повисли | `MaterialFixer` — подмена шейдера в рантайме + перенос текстуры в `_MainTex` |
| Магазин стал невидимым при подмене на шейдер из рук | у игровых шейдеров другой набор свойств (`_BaseMap`/`_AlbedoArray`), альфа осталась 0 | откат на `Standard` + `ForceOpaque` (`_Color`=white, `_Mode`=0, blend-факторы, снятие `_ALPHATEST_ON`/`_ALPHABLEND_ON`) |
| `Player.ComplexLateUpdate` больше не патчится | метод заинлайнен в `ClientPlayer.ComplexLateUpdate` (предупреждение Il2CppInterop) | гвард оставлен, но работает только для виртуальных вызовов; шторма NRE в новом билде нет |
| `FATAL There is no handler for hash: 0` | анимационные события внутри клипов бандла ссылаются на обработчик, которого нет в новом клиенте | `animator.fireEvents = false` перед проигрыванием |
| `OverrideProperties` обнулял размер предмета | SPT **заменяет** `_props`, а не сливает с клоном | явно заданы `Width/Height = 1`, `StackMaxSize = 1`, `Prefab`, `ItemSound` |

Ремонт материалов разнесён по кадрам (2 материала за кадр через тикер). Синхронный проход по всем
17 материалам сразу после старта анимации подвешивал главный поток, и игровой `LoadMagazineProcess`
завершался на первом патроне: `loading finished (count=1, full=False)` в первой же зарядке.
После перехода на пошаговую обработку первая зарядка проходит нормально.

Полноценное исправление вида магазинов — пересборка бандла в Unity 6 против текущих ассетов клиента
(нужен Unity-проект автора; в репозитории только готовый `.bundle`).

Тот же эффект ждёт любой другой мод с бандлами (оружие, одежда) после перехода клиента на Unity 6.
