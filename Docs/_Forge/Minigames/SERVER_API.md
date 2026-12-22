# Серверный API, протокол и тестирование (`_Forge/Minigames`)

Назад к обзору: [README.md](README.md). Пошаговые рецепты: [GUIDES.md](GUIDES.md). YAML-справочник: [YAML_REFERENCE.md](YAML_REFERENCE.md).

---

## 1. `ServerForgeMinigameSystem`

Файл: `Content.Server/_Forge/Minigames/ServerForgeMinigameSystem.cs` (+ `ServerForgeMinigameSystem.Interrupts.cs`).

### Публичные методы

| Метод | Описание |
|---|---|
| `bool TryStart(ForgeMinigameStartArgs args, out ForgeMinigameSessionId sessionId)` | Запускает сессию для `args.User` (подробный конвейер ниже) |
| `bool TryJoinSpectator(ForgeMinigameSessionId sessionId, EntityUid spectator)` | Подключает зрителя к активной сессии при `AllowSpectators == true`, сразу отправляя `ForgeMinigameStartNetworkEvent` с `isSpectator: true` и текущим снимком |
| `bool CancelSession(EntityUid user, ForgeMinigameCancelReason reason = PlayerClosed)` | Отменяет активную сессию игрока |
| `bool CancelSession(ForgeMinigameSessionId sessionId, ForgeMinigameCancelReason reason = PlayerClosed)` | Отменяет сессию по ID |
| `bool HasActiveMinigame(EntityUid user)` | Проверяет наличие `ActiveForgeMinigameComponent` с ненулевой `Session` |
| `bool TryGetActiveSession(EntityUid user, out ForgeMinigameSession? session)` | Возвращает текущую активную сессию игрока |
| `IEnumerable<ForgeMinigameSession> GetHostSessions(EntityUid host)` | Перечисляет все незавершённые сессии на данном `Host` |
| `void EmitProgress(ForgeMinigameSession session, int stageIndex, int stageCount, float stageQuality, ForgeMinigamePayload? payload = null)` | Публикует `ForgeMinigameProgressEvent` (используется и сервером, и приёмом сетевого прогресса) |

### Конвейер `TryStart`

1. Проверка CVar `forge.minigames.enabled`.
2. Проверка `!TerminatingOrDeleted(args.User)` и наличия `ICommonSession`.
3. Поиск `ForgeMinigamePrototype` по `args.PrototypeId`.
4. Проверка существующей активной сессии по `args.DuplicatePolicy` (`Reject` или `CancelExisting` с `CancelReason.Replaced`).
5. Клонирование `args.InterruptsOverride ?? prototype.Interrupts`, вычисление `timeLimit` и рассылка `ForgeMinigameModifyEvent` (`User` → `Target` → `Used` → `Host`). При `Cancelled` показывается `CancelPopup` и возвращается `false`.
6. Если `modify.AutoPass == true`, сразу вызывается `RaiseResultEvents` с `Outcome = Succeeded`, `Quality = AutoPassQuality` и возвращается `true` без создания UI/сессии.
7. Выбор `config = args.ConfigOverride ?? prototype.Config` и поиск обработчика в `ForgeMinigameServerRegistry` (fallback — `DefaultForgeMinigameServerHandler`).
8. Снимок начальных координат пользователя, дистанции до `Target`, активной руки и предмета (если `NeedHand == true`; если рук нет — возвращается `false`).
9. Для `ServerAuthoritative`: вызов `handler.CreateAuthoritativeInstance(session)` (при `null` запуск отменяется) и снятие `initialSnapshot`.
10. Добавление `ActiveForgeMinigameComponent` на `args.User`, сохранение сессии и отправка `ForgeMinigameStartNetworkEvent`.

### Повтор (`Repeat`) и перезапуск (`Restart`)

- **`resultEvent.Repeat = true`** (только при `Outcome == Succeeded`): сразу после `ForgeMinigameEndNetworkEvent` запускается новая сессия с новым `Seed`, сохраняя `Display`, `TimeLimit`, `Interrupts`, `ConfigOverride`, `InitialPayload`, `AllowSpectators`, `DifficultyMultiplier` и обновлённый `HighScore = max(session.HighScore, score)`.
- **`Restart` с клиента** (требует `prototype.AllowRestart == true`): работает как во время активной игры/паузы, так и с экрана итогов (`Succeeded` / `Failed` / `TimedOut`); закрывает старую сессию, переносит актуальный рекорд с `ForgeMinigameHostComponent`, запускает новую сессию и **автоматически переподключает всех зрителей**.

### Rate-limit прогресса

В `OnProgressNetwork` (работает только в режиме `ClientSimulatedValidated` и не на паузе):
- `MaxProgressEventsPerSession = 64`
- `MinProgressIntervalSeconds = 0.08f`
- `msg.StageIndex` не может быть меньше `session.LastProgressStage`.

---

## 2. `ForgeMinigameStartArgs` и `ForgeMinigameSession`

### `ForgeMinigameStartArgs` (`Content.Server/_Forge/Minigames/ForgeMinigameStartArgs.cs`)

Конструктор: `(EntityUid user, ProtoId<ForgeMinigamePrototype> prototypeId, ForgeMinigameResultEvent? resultEvent = null, EntityUid? eventTarget = null, EntityUid? target = null, EntityUid? used = null, EntityUid? host = null)`.

| Поле | Тип | По умолчанию | Назначение |
|---|---|---|---|
| `User` | `EntityUid` | *(обязательно)* | Игрок |
| `PrototypeId` | `ProtoId<ForgeMinigamePrototype>` | *(обязательно)* | ID прототипа `forgeMinigame` |
| `ResultEvent` | `ForgeMinigameResultEvent?` | `null` (`SimpleForgeMinigameResultEvent`) | Типизированное событие результата |
| `EventTarget` | `EntityUid?` | `null` | Целевая сущность для `ResultEvent` и `ProgressEvent` |
| `Broadcast` | `bool` | `false` | Использовать broadcast при рассылке событий |
| `Target` | `EntityUid?` | `null` | Цель действия (участвует в проверках дистанции и `ModifyEvent`) |
| `Used` | `EntityUid?` | `null` | Используемый предмет (участвует в `ModifyEvent` и проверке удаления) |
| `Host` | `EntityUid?` | `null` | Сущность-хост (автомат, картридж); получает `ForgeMinigameEndedEvent` |
| `DisplayOverride` | `ForgeMinigameDisplayMode?` | `null` | Переопределение режима отображения |
| `TimeLimitOverride` | `float?` | `null` | Переопределение `MaxDurationSeconds` |
| `InterruptsOverride` | `ForgeMinigameInterruptRules?` | `null` | Переопределение правил прерывания |
| `ConfigOverride` | `ForgeMinigameConfig?` | `null` | Передача динамически собранного конфига (уходит клиенту в `StartNetworkEvent`) |
| `InitialPayload` | `ForgeMinigamePayload?` | `null` | Произвольные начальные данные для клиента |
| `DuplicatePolicy` | `ForgeMinigameDuplicatePolicy` | `CancelExisting` | `Reject` или `CancelExisting` при повторном запуске |
| `AllowSpectators` | `bool` | `false` | Разрешить зрителей |
| `DifficultyMultiplier` | `float` | `1.0` | Множитель сложности (клампится `>= 0.25`) |
| `HighScore` | `int` | `0` | Текущий рекорд для отображения в HUD |

### `ForgeMinigameSession` (`Content.Server/_Forge/Minigames/ForgeMinigameSession.cs`)

Хранит все зафиксированные параметры запущенной сессии (`Id`, `Prototype`, `Config`, `Seed`, `DifficultyMultiplier`, `Authority`, `Display`, `StartedAt`, `TimeLimitSeconds`, `Interrupts`, `InitialUserCoords`, `InitialTargetDistance`, `InitialHand`, `InitialHeldItem`, `Handler`, `Spectators`, `AuthoritativeInstance`, `PausedAt`, `PausedAccumulated`, `Settled`).

Метод `ActiveElapsedSeconds(TimeSpan now)` вычитает `PausedAccumulated` и текущую паузу. При снятии сущности с паузы (`EntityUnpausedEvent`) `StartedAt` и `PausedAt` автоматически сдвигаются на `args.PausedTime`.

---

## 3. ECS-события (`Content.Shared/_Forge/Minigames/Events/ForgeMinigameEvents.cs`)

> **Критично:** все 4 события — обычные **классы** (`EntityEventArgs` / `CancellableEntityEventArgs` / `HandledEntityEventArgs`).
> - Directed-подписчики **ОБЯЗАНЫ** иметь сигнатуру `(EntityUid uid, MyComp comp, MyEvent args)` — **БЕЗ `ref`**.
> - Broadcast-подписчики имеют сигнатуру `(MyEvent args)`.

| Событие | Куда рассылается | Ключевые поля |
|---|---|---|
| `ForgeMinigameModifyEvent` | По очереди: `User` → отличный `Target` → отличный `Used` → отличный `Host` (останавливается при `Cancel()`) | `PrototypeId`, `Tags`, `User`, `Target`, `Used`, `Host`, `DifficultyMultiplier`, `TimeLimitSeconds`, `Interrupts`, `AutoPass`, `AutoPassQuality`, `CancelPopup` |
| `ForgeMinigameProgressEvent` | На `EventTarget` (с флагом `Broadcast`), иначе на `User` (broadcast `true`) | `SessionId`, `PrototypeId`, `User`, `Target`, `Used`, `Host`, `StageIndex`, `StageCount`, `StageQuality`, `Payload` |
| `ForgeMinigameResultEvent` (`SimpleForgeMinigameResultEvent`) | Если задан `EventTarget` — на него (с `Broadcast`); иначе если `Broadcast` — глобально; иначе — directed на `User` | `SessionId`, `PrototypeId`, `Outcome`, `CancelReason`, `Quality`, `Score`, `User`, `Target`, `Used`, `Host`, `Repeat`, `Metrics`, `ResultPayload` |
| `ForgeMinigameEndedEvent` | Directed на `Host` (если `Host != null`) | `SessionId`, `PrototypeId`, `User`, `Outcome`, `CancelReason`, `Quality`, `Score`, `IsNewHighScore` (выставляется `ForgeMinigameHostSystem` до отправки `EndNetworkEvent`) |

---

## 4. Обработчики и валидация (`IForgeMinigameServerHandler.cs`)

- `ForgeMinigameServerRegistry` автоматически находит все не-абстрактные классы, реализующие `IForgeMinigameServerHandler` (кроме `DefaultForgeMinigameServerHandler`), и индексирует их по `ConfigType`.
- Рекомендуемый базовый класс — `ForgeMinigameServerHandler<TConfig>`:
  - `protected virtual ForgeMinigameValidationResult Validate(ForgeMinigameSession session, TConfig config, ForgeMinigameFinishNetworkEvent request)` — для `ClientSimulatedValidated`.
  - `protected virtual IForgeMinigameAuthoritativeInstance? CreateInstance(ForgeMinigameSession session, TConfig config)` — для `ServerAuthoritative`.
- `ForgeMinigameValidationResult`:
  - `ForgeMinigameValidationResult.Accept(outcome, quality, score = 0, summaryText = null, metrics = null, resultPayload = null)` — клампит `quality` в `[0..1]` и `score >= 0`.
  - `ForgeMinigameValidationResult.Reject(reason)` — завершает сессию с `Outcome = Rejected`, `CancelReason = ValidationFailed` и логирует причину в `IAdminLogManager` + `Log.Debug`.
- `DefaultForgeMinigameServerHandler.ValidateBasic(config, request)`:
  - требует `ClaimedOutcome` ∈ `{ Succeeded, Failed }`;
  - требует конечное значение `ClaimedQuality` (`float.IsFinite`), клампит в `[0..1]`;
  - клампит `ClaimedScore` в `[0..max(0, config.MaxScore)]`.
- `IForgeMinigameAuthoritativeInstance`:
  - `IsFinished`, `Outcome`, `Quality`, `Score`, `SummaryText`;
  - `GetSnapshot()`, `HandleInput(ForgeMinigameInput input)`, `Tick(float dt, out bool dirty)` (при `dirty == true` снимок автоматически рассылается игроку и всем зрителям).

---

## 5. Перечисления (`ForgeMinigameTypes.cs`) и прерывания

### `ForgeMinigameOutcome`

`Succeeded`, `Failed`, `Cancelled`, `TimedOut`, `Rejected`.

### `ForgeMinigameCancelReason`

`None`, `PlayerClosed`, `Moved`, `OutOfRange`, `Damaged`, `HandChanged`, `ItemDropped`, `CannotInteract`, `Incapacitated`, `HostLostPower`, `EntityDeleted`, `Disconnected`, `Replaced`, `TimedOut`, `ValidationFailed`.

### Как проверяются прерывания (`ServerForgeMinigameSystem.Interrupts.cs`)

- **Каждый тик** в `Update`: существование `User` / `Used` / `Host` / `Target`, смещение и дистанция (`BreakOnMove`, `BreakOnWeightlessMove`, `DistanceThreshold`), удержание предмета и активная рука (`NeedHand`, `BreakOnDropItem`, `BreakOnHandChange`), `ActionBlockerSystem.CanInteract`.
- **По событиям**:
  - `DamageChangedEvent` на `ActiveForgeMinigameComponent` (при `InterruptsDoAfters`, `DamageIncreased` и `DamageDelta.GetTotal() >= DamageThreshold`);
  - `PartDamageAppliedEvent` на `BodyPartComponent` — **совместимость с Wolfmed** (так как `WoundDamageProjectionSystem.RefreshBodyDamage` вызывает `SetDamage` с `DamageDelta == null`, из-за чего стандартный `DamageChangedEvent` не срабатывает);
  - `MobStateChangedEvent` (`Critical` / `Dead`);
  - `PlayerDetachedEvent` (`Disconnected`);
  - `EntityUnpausedEvent` (сдвиг `StartedAt` / `PausedAt`);
  - `ComponentShutdown` (`EntityDeleted`).

---

## 6. Сетевой протокол и античит (`ForgeMinigameNetworkEvents.cs`)

RobustToolbox `NetSerializer` **не поддерживает обобщённые (generic) типы**, поэтому все пользовательские данные наследуются от не-обобщённых `[Serializable, NetSerializable]` баз:
- `ForgeMinigamePayload` — произвольные данные на старте, в прогрессе и в результате;
- `ForgeMinigameInput` — ввод клиента в `ServerAuthoritative`;
- `ForgeMinigameStateSnapshot` — снимок состояния сервера в `ServerAuthoritative`;
- `ForgeMinigameProof` — компактное доказательство в `ClientSimulatedValidated`.

Для ссылок на сущности в сетевых пакетах используйте **только `NetEntity`**.

| Направление | Событие | Назначение |
|---|---|---|
| S → C | `ForgeMinigameStartNetworkEvent` | Старт сессии (`SessionId`, `Seed`, `Authority`, `Display`, `ConfigOverride`, `InitialPayload`, `InitialSnapshot`, `IsSpectator`, `HighScore`) |
| S → C | `ForgeMinigameStateNetworkEvent` | Снимок состояния (`SessionId`, `Snapshot`) для игрока и зрителей |
| S → C | `ForgeMinigameEndNetworkEvent` | Итог (`Outcome`, `CancelReason`, `Quality`, `Score`, `IsNewHighScore`, `SummaryText`) |
| S → C | `ForgeMinigameCatalogOpenNetworkEvent` | Открытие каталога игр (`HostNetEntity`, `Title`, `Games`) |
| C → S | `ForgeMinigameInputNetworkEvent` | Ввод для `ServerAuthoritative` |
| C → S | `ForgeMinigameProgressNetworkEvent` | Промежуточный прогресс (rate-limited) |
| C → S | `ForgeMinigameFinishNetworkEvent` | Запрос завершения `ClientSimulatedValidated` с `Proof` |
| C → S | `ForgeMinigameCancelNetworkEvent` | Закрытие/отмена окна |
| C → S | `ForgeMinigamePauseNetworkEvent` | Переключение паузы (если `AllowPause`) |
| C → S | `ForgeMinigameRestartNetworkEvent` | Запрос перезапуска (если `AllowRestart`) |
| C → S | `ForgeMinigameHostLaunchNetworkEvent` | Запуск или просмотр (`Spectate`) игры из каталога |

### Встроенные проверки безопасности

- Проверка владельца сессии (`TryGetOwnedSession`: сессия существует, не `Settled`, `found.PlayerSession == args.SenderSession`).
- Попытка прислать `FinishNetworkEvent` в `ServerAuthoritative` сессии мгновенно отклоняется (`Rejected`).
- Проверка `MinDurationSeconds` (для `Succeeded`) и `TimeLimitSeconds` с допуском `forge.minigames.validation_tolerance_seconds`.
- Античит-события логируются через `IAdminLogManager` + `Log.Debug` — **не используйте `Log.Warning` / `Log.Error`** в игровых путях, иначе интеграционные тесты с `NUnit.MapWarningTo=Failed` упадут.

---

## 7. Тестирование

### Юнит-тесты (`Content.Tests/_Forge/Minigames/ForgeMinigameSdkTests.cs`)

Проверяют без подъёма сервера/клиента: детерминизм `MinigameRng`, геометрию `MinigameMath`, `MinigameGrid.FloodFill` / соседей, clamping в `DefaultForgeMinigameServerHandler`, валидаторы всех 4 шаблонов (включая монотонность, скорость и `SequenceAuthoritativeInstance`) и replay-античит `AstroDodgeServerHandler`.

### Интеграционные тесты (`Content.IntegrationTests/Tests/_Forge/Minigames/ForgeMinigameIntegrationTest.cs`)

- **Критическая особенность:** в SS14 `EventBus` блокируется после инициализации сервера, поэтому нельзя вызывать `SubscribeLocalEvent` прямо внутри `[Test]`. Используйте top-level probe-систему (по образцу `ForgeMinigameTestProbeSystem : EntitySystem`), которая подписывается на события в `Initialize()`.
- **Питание автомата в тесте:** `ArcadeForgeAstroDodge` имеет `ApcPowerReceiverComponent`. Чтобы запитать его на тестовой карте без APC, вызывайте:
  ```csharp
  var powerComp = entMan.GetComponent<ApcPowerReceiverComponent>(arcade);
  server.System<PowerReceiverSystem>().SetNeedsPower(arcade, false, powerComp);
  powerComp.Powered = true;
  ```
- Клиентские UI-окна автоматически пропускаются в headless-тестах (`ForgeMinigameUIController.CanShowUi`), но сетевой слой (`ClientForgeMinigameSystem`) продолжает работать полноценно.

### Команды проверки

```powershell
# Юнит-тесты
dotnet test --no-build -c DebugOpt Content.Tests/Content.Tests.csproj --filter "FullyQualifiedName~ForgeMinigameSdkTests" -- NUnit.ConsoleOut=0

# Интеграционные тесты (предупреждения считаются ошибками)
$env:DOTNET_gcServer = 1
dotnet test --no-build -c DebugOpt Content.IntegrationTests/Content.IntegrationTests.csproj -- "NUnit.Where=test =~ 'ForgeMinigameIntegrationTest'" NUnit.AssemblySelectLimit=100000 NUnit.ConsoleOut=0 NUnit.MapWarningTo=Failed

# YAML Linter
dotnet build Content.YAMLLinter/Content.YAMLLinter.csproj -c Release --no-restore /p:WarningsAsErrors= /m
dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj -c Release --no-build
```
