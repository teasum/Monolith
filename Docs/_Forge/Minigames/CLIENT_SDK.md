# Клиентский 2D SDK, UI и частые ловушки (`_Forge/Minigames`)

Назад к обзору: [README.md](README.md). Пошаговые примеры: [GUIDES.md](GUIDES.md). Серверный API: [SERVER_API.md](SERVER_API.md).

---

## 1. Выбор базового класса и авторегистрация

`ForgeMinigameClientRegistry` (`Content.Client/_Forge/Minigames/Views/ForgeMinigameClientRegistry.cs`) автоматически находит все не-абстрактные наследники `ForgeMinigameClientView` через `IReflectionManager`:

| Базовый класс | Когда использовать | Как связывается с прототипом |
|---|---|---|
| `ForgeMinigameSceneView` + `[ForgeMinigameId("id")]` | 2D-аркады, пазлы, рисование на виртуальном холсте без собственного класса конфига | `CustomMinigameConfig.ViewId` (без учёта регистра) |
| `ForgeMinigameSceneView<TConfig>` | 2D-холст с типизированным `Config` (и опциональным серверным обработчиком) | По типу `TConfig` |
| `ForgeMinigameClientView` + `[ForgeMinigameId("id")]` | Обычные Robust UI `Control` (кнопки, таблицы, списки) без собственного конфига | `CustomMinigameConfig.ViewId` |
| `ForgeMinigameClientView<TConfig>` | Robust UI `Control` / гибрид с типизированным `Config` (пример: `SequenceView.cs`) | По типу `TConfig` |

> Классы view создаются через `IDynamicTypeFactory.CreateInstance(viewType)`, поэтому должны иметь публичный конструктор без параметров.

---

## 2. Жизненный цикл и хуки

### `ForgeMinigameClientView` (`Content.Client/_Forge/Minigames/Views/ForgeMinigameClientView.cs`)

| Метод / свойство | Когда вызывается / значение |
|---|---|
| `Context` | `ForgeMinigameClientContext` (заполняется **перед** `OnStart`, в конструкторе равен `null`!) |
| `RootControl` | Корневой `Control`, который вставляется в окно/оверлей |
| `OnStart(ForgeMinigameClientContext context)` | Старт сессии, после привязки `Context` |
| `RequestInitialFocus()` | После добавления в дерево UI (в `SceneView` вызывает `Canvas.RequestFocusIfCaptured()`) |
| `OnFrameUpdate(float dt)` | Каждый кадр, когда сессия не завершена и не на паузе (`dt <= 0.05s`) |
| `OnServerSnapshot(ForgeMinigameStateSnapshot snapshot)` | При получении начального и каждого последующего снимка в `ServerAuthoritative` (в том числе у зрителей) |
| `OnPauseChanged(bool paused)` | При переключении паузы |
| `OnEnded(ForgeMinigameEndNetworkEvent args)` | При завершении сессии (победа, поражение, отмена, таймаут, отклонение) |
| `OnDispose()` | При закрытии или замене сессии |

### `ForgeMinigameSceneView` (`Content.Client/_Forge/Minigames/Views/ForgeMinigameSceneView.cs`)

Наследует `ForgeMinigameClientView` и владеет готовым набором 2D-движка (подсистемы `Particles`, `StateMachine`, `World`, `Drag` инициализируются лениво при первом обращении, чтобы простые QTE-сцены не тратили память и кадры):
- `Canvas` (`ForgeMinigameCanvas`)
- `Rng` (`MinigameRng`, автоматически засеивается `context.Seed` в `OnStart`)
- `Input` (`MinigameInputState`, ссылка на `Canvas.Input`)
- `Particles` (`MinigameParticleSystem`, автоматически обновляется и рисуется поверх сцены)
- `StateMachine` (`MinigameStateMachine`, автоматически вызывает `Update` / `FixedUpdate` / `Draw`)
- `World` (`MinigameWorld`)
- `Drag` (`MinigameDragController`)

Настраиваемые свойства и хуки:

| Член | По умолчанию | Описание |
|---|---|---|
| `DefaultVirtualSize` | `(360, 240)` | Логический размер холста (при чтении `Config` проверяйте `Context == null`!) |
| `UseFixedTimestep` | `false` | Включает фиксированный аккумулятор для `OnSceneFixedUpdate` (до 5 шагов за кадр) |
| `FixedStepSeconds` | `1f / 60f` | Шаг фиксированной симуляции (клампится `>= 1f / 240f`) |
| `AutoPauseOnFocusLoss` | `true` | Автопауза при потере фокуса клавиатуры (если `CaptureKeyboard && AllowPause`) |
| `OnSceneStart()` | — | Инициализация сцены (вызывается из `OnStart` после очистки `Particles`, `StateMachine`, `World`, `Drag`) |
| `OnSceneUpdate(float dt)` | — | Логика кадра (не вызывается на паузе и после `IsEnded`; `Cancel` по `Esc` обрабатывается автоматически) |
| `OnSceneFixedUpdate(float fixedDt)` | — | Детерминированный шаг симуляции при `UseFixedTimestep == true` |
| `OnSceneDraw(MinigameDrawContext draw)` | — | Отрисовка сцены (после неё рисуются `StateMachine.Draw` и `Particles.Draw`) |

---

## 3. `ForgeMinigameClientContext`

Свойства (read-only): `SessionId`, `Prototype`, `Config`, `Seed`, `DifficultyMultiplier`, `Authority`, `Display`, `IsSpectator`, `CaptureKeyboard`, `TimeLimitSeconds`, `HighScore`, `InitialPayload`, `ElapsedSeconds`, `IsPaused`, `IsEnded`.

Методы:

| Метод | Описание |
|---|---|
| `Complete(outcome, quality, score = 0, proof = null)` | Отправляет `ForgeMinigameFinishNetworkEvent` (игнорируется для зрителей и после завершения) |
| `ReportProgress(stageIndex, stageCount, stageQuality = 1f, payload = null)` | Отправляет `ForgeMinigameProgressNetworkEvent` |
| `SendInput(ForgeMinigameInput input)` | Отправляет ввод в `ServerAuthoritative` сессию |
| `Cancel()` | Отправляет отмену и закрывает локальную сессию |
| `TogglePause()` | Переключает паузу (если `AllowPause` и не зритель) |
| `SetHudScore(int score)` | Обновляет счёт в шапке хост-окна/оверлея |
| `SetHudStatus(string status)` | Обновляет строку статуса в шапке |
| `PlaySound(string path, float volumeDb = -4f)` | Локальный UI-звук через `Filter.Local()` |
| `PlaySound(SoundSpecifier specifier)` | То же по `SoundSpecifier` |

---

## 4. `ForgeMinigameCanvas` и `MinigameDrawContext`

### `ForgeMinigameCanvas` (`Content.Client/_Forge/Minigames/Sdk/ForgeMinigameCanvas.cs`)

- Сохраняет пропорции `VirtualSize` (автоматический letterbox) и пересчитывает координаты мыши в виртуальное пространство.
- Ограничивает `dt` константой `MaxFrameDelta = 0.05f`.
- При `KeyboardFocusExited()` сбрасывает все зажатые клавиши (`Input.ReleaseAll()`) и при `CaptureKeyboard == true` вызывает `OnFocusLost`.

### `MinigameDrawContext` (`Content.Client/_Forge/Minigames/Sdk/MinigameDrawContext.cs`)

Все прямоугольники проходят через `ForgeBox.FromDimensions(...)`, что исключает assertion на инвертированных `UIBox2`. Шрифты (`NotoSans-Regular`, `NotoSans-Bold`, `RobotoMono-Regular`) и текстуры RSI/прототипов кэшируются автоматически; отсутствие `SpriteSystem` (например, в headless) безопасно игнорируется.

| Метод | Описание |
|---|---|
| `ToScreen(Vector2 virtualPos)` / `ToScreenBox(x, y, w, h)` | Перевод из виртуальных координат в экранные |
| `Clear(Color color)` | Заливка виртуальной области (с учётом letterbox) |
| `Rect(x, y, w, h, color, filled = true)` | Прямоугольник |
| `RectOutline(x, y, w, h, color, thickness = 1f)` | Контур заданной толщины |
| `Circle(center, radius, color, filled = true)` | Окружность / круг |
| `Line(a, b, color)` / `Polyline(points, color)` | Отрезок / ломаная линия |
| `ProgressBar(x, y, w, h, ratio, fillColor, backColor, borderColor)` | Полоса прогресса с рамкой |
| `GridLines(grid, origin, cellSize, color)` | Сетка по `MinigameGrid<T>` |
| `DrawTexture(texture, x, y, w, h, modulate = null)` | Произвольная `Texture` |
| `DrawSprite(specifier, center, size, modulate = null)` | Отрисовка `SpriteSpecifier` по центру |
| `DrawRsi(rsiPath, state, center, size, modulate = null)` | Отрисовка `.rsi`-состояния с кэшированием |
| `DrawEntityIcon(prototypeId, center, size, modulate = null)` | Иконка любого прототипа сущности SS14 (например, `"FoodApple"`) |
| `Text(text, virtualPos, fontSize, color, align = Left, bold = false, mono = false)` | Текст с выравниванием `MinigameTextAlign.{Left,Center,Right}` (масштабируемый размер клампится в `[8..64]`) |

---

## 5. Ввод: `MinigameInputState`

Файл: `Content.Client/_Forge/Minigames/Sdk/MinigameInputState.cs`.

Ввод маппится через `BoundKeyFunction` (а не сырые скан-коды), поэтому учитываются пользовательские бинды SS14:

| `MinigameKey` | SS14 `BoundKeyFunction` | Нужен `captureKeyboard: true`? |
|---|---|---|
| `Primary` | `Arcade1`, `TextSubmit` | Нет (всегда активен и помечает событие handled; ЛКМ обрабатывается отдельно через `UIClick` → `PrimaryMouse*`) |
| `Secondary` | `Arcade2` | Нет (ПКМ обрабатывается отдельно через `UIRightClick` → `SecondaryMouse*`) |
| `Tertiary` | `Arcade3` | Нет |
| `Cancel` | `EscapeMenu` | Нет (в `SceneView` сразу вызывает `Context.Cancel()`) |
| `Up` | `ArcadeUp`, `MoveUp` | **Да** |
| `Down` | `ArcadeDown`, `MoveDown` | **Да** |
| `Left` | `ArcadeLeft`, `MoveLeft` | **Да** |
| `Right` | `ArcadeRight`, `MoveRight` | **Да** |

Пауза вызывается кнопкой окна, `Context.TogglePause()` или потерей фокуса.

Методы клавиатуры: `IsDown(key)`, `WasPressed(key)`, `WasReleased(key)`.

Свойства указателя (в виртуальных координатах): `PointerPosition`, `PointerDelta`, `PointerInside`, `PrimaryMouseDown`, `PrimaryMouseJustPressed`, `PrimaryMouseJustReleased`, `SecondaryMouseDown`, `SecondaryMouseJustPressed`.

---

## 6. Встроенные клиентские 2D-хелперы

- **`MinigameWorld` / `MinigameActor`** (`Sdk/MinigameWorld.cs`):
  - `Spawn(tag, position, size = null, radius = 8f, useCircle = true, color = null, lifetime = 0f, userData = null)`
  - `Update(dt)` (обновляет `Age`, удаляет не-живых и просроченных акторов, интегрирует `Velocity`)
  - `QueryOverlap(tagA, tagB)` (поддерживает круг-круг, прямоугольник-прямоугольник, круг-прямоугольник)
  - `PickAt(point, tag = null)`, `Overlaps(a, b)`, `Clear()`.
- **`MinigameDragController`** (`Sdk/MinigameDragController.cs`):
  - Коллекции `Items` (`MinigameDraggable`: `Id`, `Tag`, `Position`, `HomePosition`, `Radius`, `Locked`, `SnappedZone`, `UserData`) и `Zones` (`MinigameDropZone`: `Id`, `Position`, `Radius`, `AcceptedTag`, `Occupied`).
  - `Update(input)` обрабатывает захват, перетаскивание, snap в ближайшую подходящую зону и возврат на `HomePosition` при промахе.
  - Колбэки `OnDroppedOnZone` и `OnReleasedOutside`.
- **`MinigameStateMachine` / `IMinigameState`** (`Sdk/MinigameStateMachine.cs`):
  - `SetState(IMinigameState? next)`, `Update(dt)`, `FixedUpdate(fixedDt)`, `Draw(draw)`, `Clear()`.
  - Интерфейс `IMinigameState`: `OnEnter`, `OnExit`, `OnUpdate`, `OnFixedUpdate`, `OnDraw`.
- **`MinigameParticleSystem`** (`Sdk/MinigameParticleSystem.cs`):
  - Пул на `Capacity = 128` частиц без аллокаций в рантайме.
  - `EmitBurst(position, count, color, speedMin = 24f, speedMax = 96f, lifetime = 0.45f, size = 2.5f)`.
  - `AddShake(intensity, duration)` и `ShakeOffset` (автоматически передаётся в `MinigameDrawContext`).

---

## 7. Общий детерминированный SDK (`Content.Shared/_Forge/Minigames/Sdk/`)

Доступен одинаково и на клиенте, и на сервере (включая валидаторы и replay):

| Тип | Ключевые возможности |
|---|---|
| `MinigameRng` | SplitMix32: `State`, `NextUInt()`, `NextFloat()` / `(min, max)`, `NextInt(min, max)`, `Chance(p)`, `Pick(span/list)` |
| `MinigameMath` | `Clamp01`, `Lerp`, `MoveTowards` (`float`/`Vector2`), `SmoothStep`, `EaseOutCubic`, `EaseOutBack`, `RectIntersects`, `CircleIntersects`, `CircleRectIntersects`, `ClosestPointOnSegment`, `DistanceToSegment`, `DistanceToPolyline`, `PointInRect`, `IsFinite(Vector2)` |
| `MinigameGrid<T>` | `Width`, `Height`, индексаторы `[x, y]` и `[Vector2i]`, `InBounds`, `TryGet`, `Clear`, `Fill`, `Neighbors4`, `Neighbors8`, `FloodFill(startX, startY, predicate)`, `CellToPosition`, `TryPositionToCell` |
| `MinigameCooldown` | `Duration`, `Remaining`, `Ready`, `Progress`, `Tick(dt)`, `TryConsume()`, `TickAndConsume(dt)`, `Reset(newDuration?)`, `Clear()` |
| `MinigameTween` | `From`, `To`, `Duration`, `Elapsed`, `Easing`, `Finished`, `NormalizedTime`, `Value`, `Update(dt)`, `Restart(...)` |

---

## 8. UI-хосты и режимы отображения

Управляются `ForgeMinigameUIController` (`Content.Client/_Forge/Minigames/UI/ForgeMinigameUIController.cs`) и `ForgeMinigameHosts.cs`:

- **`CompactOverlay` (`CompactOverlayHost`)**: компактная панель над нижним хотбаром (запас `-108px`, размер клампится в `280–520 × 120–340`), не перекрывает персонажа. При завершении сессии закрывается автоматически (`DisposeActive()`).
- **`ActionWindow` (`ForgeMinigameWindowHost`)**: центрированное `DefaultWindow` без шапки счёта/рекорда. При завершении показывает оверлей-баннер с итогом и кнопкой закрытия.
- **`StandaloneWindow` (`ForgeMinigameWindowHost`)**: полное аркадное окно с заголовком `(Наблюдатель)` для зрителей, счётчиками очков и рекорда, кнопками «Пауза»/«Заново» (если разрешены прототипом) и баннером паузы/итога.
- **`ForgeMinigameCatalogWindow`**: окно выбора игры для `ForgeMinigameHost` с 2+ играми (лучший результат, кнопки «Играть» и «Смотреть»).
- **`ForgeMinigameCartridgeUi`**: `UIFragment` программы КПК (название, лучший рекорд, кнопка запуска в `StandaloneWindow`).
- **Headless-безопасность**: `ForgeMinigameUIController.CanShowUi` проверяет `UIManager.ActiveScreen != null`, поэтому клиентская система работает в интеграционных тестах без UI-окна.

---

## 9. Частые ловушки и правила

1. **Не обращайтесь к `Context` / `Config` в конструкторе view.** Они присваиваются позже внутри `Attach(ctx)`. Инициализируйте всё в `OnStart` / `OnSceneStart`, а в вычисляемых свойствах вроде `DefaultVirtualSize` проверяйте `Context == null` (см. `AstroDodgeSceneView.cs`).
2. **Не пишите `ref` у обработчиков событий миниигр.** `ForgeMinigameModifyEvent`, `ForgeMinigameProgressEvent`, `ForgeMinigameResultEvent` и `ForgeMinigameEndedEvent` — классы, доставляются по значению.
3. **Не дублируйте подписку `(Component, Event)` с upstream-системами.** Подписывайтесь на специфический компонент или `TagComponent` с `before: [typeof(UpstreamSystem)]` (как сделано в `ForgeBandageMinigameSystem.cs`).
4. **Никаких generic `[NetSerializable]` классов.** Наследуйтесь от не-обобщённых `ForgeMinigamePayload`, `ForgeMinigameInput`, `ForgeMinigameStateSnapshot`, `ForgeMinigameProof`.
5. **В сетевых пакетах — только `NetEntity`**, никогда не `EntityUid`.
6. **Не используйте `Log.Warning` / `Log.Error` в нормальных игровых путях и проверках античита.** Логируйте через `IAdminLogManager` + `Log.Debug` (интеграционные тесты запускаются с `NUnit.MapWarningTo=Failed`).
7. **Не используйте `IRobustRandom` в детерминированных симуляциях.** Только `MinigameRng`, инициализированный `Context.Seed`.
8. **Не модифицируйте `HealingSystem.cs` / Wolfmed** для перехвата предметов — используйте отдельный `_Forge` system; урон по частям тела Wolfmed уже поддерживается в `ServerForgeMinigameSystem.Interrupts.cs` через `PartDamageAppliedEvent`.
9. **Храните все файлы (включая `.md`, `.cs`, `.yml`, `.ftl`) в UTF-8 без BOM и с окончаниями строк LF (`\n`).**
