# Фреймворк миниигр Corvax Forge (`_Forge/Minigames`)

Универсальный API и 2D мини-движок в слое `_Forge` для создания как **action-bound QTE** (перевязка, взлом, сварка, удержание баланса), так и **автономных 2D мини-видеоигр** (игровые автоматы, портативные устройства, картриджи КПК).

Система построена без центральных `switch`-таблиц и ручных фабрик:
- Клиентские view автоматически обнаруживаются через `IReflectionManager.GetAllChildren<ForgeMinigameClientView>()` (`ForgeMinigameClientRegistry`).
- Серверные обработчики автоматически обнаруживаются через `IReflectionManager.GetAllChildren<IForgeMinigameServerHandler>()` (`ForgeMinigameServerRegistry`).
- Любая миниигра в режиме `ClientSimulatedValidated` без собственного серверного обработчика автоматически использует `DefaultForgeMinigameServerHandler`.
- Существующие миниигры можно модифицировать извне (скиллы, трейты, ранения, улучшенные инструменты) через `ForgeMinigameModifyEvent`, не трогая код самой миниигры.

---

## Содержание документации

| Документ | О чём |
|---|---|
| [GUIDES.md](GUIDES.md) | Пошаговые рецепты A–F: от игры за 2 файла и QTE без клиентского кода до `ServerAuthoritative` и 60 Hz replay-античита |
| [YAML_REFERENCE.md](YAML_REFERENCE.md) | Полный справочник `type: forgeMinigame`, `ForgeMinigameInterruptRules`, всех 4 встроенных шаблонов, `AstroDodgeConfig`, `ForgeMinigameHost`, `ForgeMinigameCartridge` и локализации `.ftl` |
| [SERVER_API.md](SERVER_API.md) | `ServerForgeMinigameSystem`, `ForgeMinigameStartArgs`, события жизненного цикла, обработчики, прерывания (включая Wolfmed), сетевой протокол, античит и тестирование |
| [CLIENT_SDK.md](CLIENT_SDK.md) | `ForgeMinigameClientView`, `ForgeMinigameSceneView`, `ForgeMinigameClientContext`, `MinigameDrawContext`, `MinigameInputState`, 2D-хелперы, Shared SDK, UI-хосты и частые ловушки |

---

## Какой путь выбрать?

| Задача | Режим | Что нужно написать |
|---|---|---|
| Action QTE на готовом шаблоне (тайминг, последовательность, траектория, баланс) | `ClientSimulatedValidated` (или `ServerAuthoritative` для `Sequence`) | YAML-прототип + `TryStart(...)` + обработчик результата (**0 строк клиентского кода**) |
| Новая 2D мини-видеоигра без строгого античита | `ClientSimulatedValidated` | Класс `ForgeMinigameSceneView` с `[ForgeMinigameId("...")]` + YAML с `CustomMinigameConfig` (**2 файла**, серверный обработчик не нужен) |
| Своя QTE-механика или аркада с проверкой proof на сервере | `ClientSimulatedValidated` | Shared `ForgeMinigameConfig` + `ForgeMinigameProof` + Client `ForgeMinigameSceneView<TConfig>` + Server `ForgeMinigameServerHandler<TConfig>` |
| Игра со скрытым состоянием (сервер владеет секретом) и зрителями | `ServerAuthoritative` | Shared `ForgeMinigameInput` + `ForgeMinigameStateSnapshot` + Server `IForgeMinigameAuthoritativeInstance` + Client `OnServerSnapshot(...)` |
| Изменить сложность, время, прерывания или сделать `AutoPass` для чужих игр | Любой | Подписка на `ForgeMinigameModifyEvent` с фильтром по `args.Tags` или `args.PrototypeId` |

---

## Архитектура

### Слои и модули

```mermaid
flowchart TD
    subgraph Shared["Content.Shared/_Forge/Minigames"]
        Proto["Core: ForgeMinigamePrototype, ForgeMinigameConfig, InterruptRules"]
        Events["Events: Modify / Progress / Result / Ended"]
        Net["Network: Non-generic Payload, Input, Snapshot, Proof, NetEvents"]
        Templates["Templates: TimingBar, Sequence, TracePath, BalanceGauge"]
        SdkShared["Sdk: MinigameRng, Math, Cooldown, Tween, Grid"]
        Comps["Components: ForgeMinigameHost, ForgeMinigameCartridge"]
    end

    subgraph Server["Content.Server/_Forge/Minigames"]
        SrvSys["ServerForgeMinigameSystem (Lifecycle + Interrupts)"]
        SrvReg["ForgeMinigameServerRegistry (Auto-discovery)"]
        SrvDef["DefaultForgeMinigameServerHandler"]
        SrvHandlers["Handlers: TimingBar, Sequence, TracePath, BalanceGauge"]
        HostSys["Host: ForgeMinigameHostSystem, ForgeMinigameCartridgeSystem"]
        Cmd["Commands: forgeminigame"]
    end

    subgraph Client["Content.Client/_Forge/Minigames"]
        CliSys["ClientForgeMinigameSystem"]
        CliReg["ForgeMinigameClientRegistry (Auto-discovery)"]
        Views["Views: ClientView, SceneView, Templates, Examples"]
        SdkCli["Sdk: Canvas, DrawContext, Input, World, Drag, StateMachine, Particles"]
        Ui["UI: UIController, CompactOverlay, WindowHost, CatalogWindow, CartridgeUi"]
    end

    Proto --> SrvSys
    Proto --> CliSys
    Net --> SrvSys
    Net --> CliSys
    Templates --> SrvHandlers
    Templates --> Views
    SdkShared --> SdkCli
    SdkShared --> SrvHandlers
    Comps --> HostSys
    HostSys --> SrvSys
    SrvSys --> SrvReg
    SrvReg --> SrvHandlers
    SrvReg --> SrvDef
    CliSys --> CliReg
    CliReg --> Views
    Views --> SdkCli
    CliSys --> Ui
```

### Гибридная модель авторитетности

```mermaid
sequenceDiagram
    participant C as Client (View / SceneView)
    participant S as Server (ServerForgeMinigameSystem)
    participant H as Server Handler / Instance
    participant Sp as Spectator Client

    Note over C,Sp: Режим 1 — ClientSimulatedValidated (QTE, 2D-аркады, Replay)
    S->>C: ForgeMinigameStartNetworkEvent (Seed, ConfigOverride, InitialPayload)
    loop Локальная симуляция (до 60 FPS)
        C->>C: Update / FixedUpdate / Draw (по детерминированному Seed)
        opt Этап или чекпоинт
            C->>S: ForgeMinigameProgressNetworkEvent (rate-limited)
            S->>S: RaiseLocalEvent(ForgeMinigameProgressEvent)
        end
    end
    C->>S: ForgeMinigameFinishNetworkEvent (Outcome, Quality, Score, Proof)
    S->>H: ValidateClientFinish(session, request)
    H-->>S: ForgeMinigameValidationResult (Accept / Reject)
    S->>S: RaiseResultEvents (ResultEvent + EndedEvent on Host)
    S->>C: ForgeMinigameEndNetworkEvent
    S-->>Sp: ForgeMinigameEndNetworkEvent

    Note over C,Sp: Режим 2 — ServerAuthoritative (секреты, строгий античит)
    S->>H: CreateAuthoritativeInstance(session)
    S->>C: ForgeMinigameStartNetworkEvent (InitialSnapshot)
    S-->>Sp: ForgeMinigameStartNetworkEvent (IsSpectator=true, InitialSnapshot)
    loop Игра на сервере
        C->>S: ForgeMinigameInputNetworkEvent (ForgeMinigameInput)
        S->>H: instance.HandleInput(input) / Tick(dt, out dirty)
        S->>C: ForgeMinigameStateNetworkEvent (Snapshot)
        S-->>Sp: ForgeMinigameStateNetworkEvent (Snapshot)
    end
    S->>S: RaiseResultEvents (ResultEvent + EndedEvent on Host)
    S->>C: ForgeMinigameEndNetworkEvent
    S-->>Sp: ForgeMinigameEndNetworkEvent
```

---

## Карта файлов

### `Content.Shared/_Forge/Minigames/`

- `Core/ForgeMinigameTypes.cs` — `ForgeMinigameSessionId`, `ForgeMinigameAuthorityMode`, `ForgeMinigameDisplayMode`, `ForgeMinigameOutcome`, `ForgeMinigameCancelReason`, `ForgeMinigameDuplicatePolicy`.
- `Core/ForgeMinigameInterruptRules.cs` — `ForgeMinigameInterruptRules`, пресеты `DefaultAction()` и `DefaultStandalone()`.
- `Core/ForgeMinigamePrototype.cs` — `ForgeMinigamePrototype` (`[Prototype]` → YAML `type: forgeMinigame`), `ForgeMinigameConfig`, `CustomMinigameConfig`.
- `Events/ForgeMinigameEvents.cs` — `ForgeMinigameModifyEvent`, `ForgeMinigameProgressEvent`, `ForgeMinigameResultEvent`, `SimpleForgeMinigameResultEvent`, `ForgeMinigameEndedEvent`.
- `Network/ForgeMinigameNetworkEvents.cs` — не-обобщённые базы `ForgeMinigamePayload`, `ForgeMinigameInput`, `ForgeMinigameStateSnapshot`, `ForgeMinigameProof` и все сетевые события S→C и C→S.
- `Components/ForgeMinigameHostComponent.cs` — хост одной или нескольких игр (аркада, консоль, портатив) и таблица рекордов.
- `Components/ForgeMinigameCartridgeComponent.cs` — компонент картриджа КПК, событие запуска и UI-состояние.
- `Sdk/MinigameRng.cs` — детерминированный PRNG `SplitMix32`.
- `Sdk/MinigameMath.cs` — 2D-математика, пересечения, расстояния до отрезков/полилиний и easing-функции.
- `Sdk/MinigameCooldown.cs` — лёгкий таймер перезарядки.
- `Sdk/MinigameTween.cs` — скалярный твин с подключаемой easing-функцией.
- `Sdk/MinigameGrid.cs` — обобщённая 2D-сетка (`Neighbors4`, `Neighbors8`, `FloodFill`).
- `Templates/TimingBarMinigame.cs` — конфиг, proof и математика `TimingBarMath`.
- `Templates/SequenceMinigame.cs` — конфиг, proof, input, snapshot и `SequenceMath`.
- `Templates/TracePathMinigame.cs` — конфиг, proof и `TracePathMath`.
- `Templates/BalanceGaugeMinigame.cs` — конфиг, proof и `BalanceMath`.
- `Examples/AstroDodge/AstroDodgeMinigame.cs` — `AstroDodgeConfig`, `AstroDodgeProof`, детерминированная 60 Hz симуляция `AstroDodgeSim` и `Replay(...)`.
- `Examples/Bandage/ForgeTrainingBandageComponent.cs` — маркер тренировочного бинта.

### `Content.Server/_Forge/Minigames/`

- `ActiveForgeMinigameComponent.cs` — серверный маркер активной сессии на сущности игрока (снимается через `RemCompDeferred`, чтобы не тратить тики на простаивающих игроков).
- `ForgeMinigameStartArgs.cs` — параметры запуска `TryStart`.
- `ForgeMinigameSession.cs` — живое состояние серверной сессии и `ActiveElapsedSeconds(TimeSpan)`.
- `IForgeMinigameServerHandler.cs` — `ForgeMinigameValidationResult`, `IForgeMinigameAuthoritativeInstance`, `IForgeMinigameServerHandler`, `ForgeMinigameServerHandler<TConfig>`.
- `DefaultForgeMinigameServerHandler.cs` — базовый fallback-валидатор (`ValidateBasic`).
- `ForgeMinigameServerRegistry.cs` — рефлексивный поиск обработчиков по `ConfigType`.
- `ServerForgeMinigameSystem.cs` — публичный API, тик сессий, сетевые обработчики, завершение/повтор/рестарт и отправка событий.
- `ServerForgeMinigameSystem.Interrupts.cs` — покадровая и событийная проверка прерываний (`DamageChangedEvent`, Wolfmed `PartDamageAppliedEvent`, `MobStateChangedEvent`, `PlayerDetachedEvent`, `EntityUnpausedEvent`, `ComponentShutdown`).
- `Handlers/TimingBarServerHandler.cs`, `SequenceServerHandler.cs`, `TracePathServerHandler.cs`, `BalanceGaugeServerHandler.cs` — серверная валидация встроенных шаблонов (в `SequenceServerHandler.cs` также находится `SequenceAuthoritativeInstance`).
- `Host/ForgeMinigameHostSystem.cs` — запуск с хоста, каталог игр, отмена при потере питания, блокировка одного игрока и запись рекордов.
- `Host/ForgeMinigameCartridgeSystem.cs` — интеграция с `CartridgeLoaderSystem`.
- `Commands/ForgeMinigameCommand.cs` — админ-команда `forgeminigame`.
- `Examples/AstroDodgeServerHandler.cs` — серверный replay-валидатор `AstroDodge`.
- `Examples/ForgeBandageMinigameSystem.cs` — пример action-bound миниигры (тренировочный бинт и CVar-управляемый перехват обычной марли).

### `Content.Client/_Forge/Minigames/`

- `ClientForgeMinigameSystem.cs` — клиентский сетевой мост и жизненный цикл сессии.
- `Sdk/ForgeMinigameCanvas.cs` — `Control`-холст с виртуальными координатами, letterbox-масштабированием, clamp `dt <= 0.05` и опциональным захватом клавиатуры.
- `Sdk/MinigameDrawContext.cs` — безопасный рендер поверх `DrawingHandleScreen` и `ForgeBox`, кэш шрифтов и спрайтов.
- `Sdk/MinigameInputState.cs` — логический ввод `MinigameKey` поверх SS14 `BoundKeyFunction` + координаты мыши в виртуальной системе.
- `Sdk/MinigameWorld.cs` — лёгкий контейнер 2D-акторов с проверкой перекрытий и выбором по точке.
- `Sdk/MinigameDragController.cs` — перетаскивание и snap-to-zone.
- `Sdk/MinigameStateMachine.cs` — конечный автомат фаз сцены.
- `Sdk/MinigameParticleSystem.cs` — пул из 128 частиц без аллокаций и screen shake.
- `Views/ForgeMinigameIdAttribute.cs` — атрибут `[ForgeMinigameId("...")]`.
- `Views/ForgeMinigameClientView.cs` — `ForgeMinigameClientContext`, `ForgeMinigameClientView`, `ForgeMinigameClientView<TConfig>`.
- `Views/ForgeMinigameSceneView.cs` — `ForgeMinigameSceneView`, `ForgeMinigameSceneView<TConfig>`.
- `Views/ForgeMinigameClientRegistry.cs` — рефлексивное обнаружение клиентских view.
- `Views/Templates/TimingBarView.cs`, `SequenceView.cs`, `TracePathView.cs`, `BalanceGaugeView.cs` — встроенные представления шаблонов.
- `Views/Examples/AstroDodgeSceneView.cs` — эталонная 2D-аркада с фиксированным шагом 60 Hz и записью RLE-ввода.
- `UI/ForgeMinigameHosts.cs` — `CompactOverlayHost`, `ForgeMinigameWindowHost`.
- `UI/ForgeMinigameCatalogWindow.cs` — `ForgeMinigameCatalogWindow`.
- `UI/ForgeMinigameUIController.cs` — показ/закрытие хостов и каталога (безопасно пропускает UI в headless-тестах).
- `UI/ForgeMinigameCartridgeUi.cs` — `UIFragment` для КПК.

### Ресурсы и тесты

- `Resources/Prototypes/_Forge/Minigames/minigames.yml` — встроенные прототипы `forgeMinigame`.
- `Resources/Prototypes/_Forge/Minigames/entities.yml` — прототипы сущностей (`ForgeTrainingBandage`, `ArcadeForgeAstroDodge`, `AstroDodgeCartridge`).
- `Resources/Locale/ru-RU/_Forge/Minigames/minigames.ftl` и `Resources/Locale/en-US/_Forge/Minigames/minigames.ftl` — UI/системные строки.
- `Resources/Locale/ru-RU/ss14-ru/prototypes/_Forge/Minigames/entities.ftl` — русские названия и описания сущностей.
- `Content.Tests/_Forge/Minigames/ForgeMinigameSdkTests.cs` — юнит-тесты SDK, математики шаблонов, валидаторов и replay.
- `Content.IntegrationTests/Tests/_Forge/Minigames/ForgeMinigameIntegrationTest.cs` — клиент-серверные интеграционные тесты (оба режима авторитетности, `ForgeMinigameModifyEvent`/`AutoPass`, прерывания, античит, хост, питание, рекорды, тренировочный бинт).

---

## Встроенные примеры

### Прототипы `forgeMinigame` (`Resources/Prototypes/_Forge/Minigames/minigames.yml`)

| ID | Шаблон / конфиг | Режим авторитетности | Display | Теги | Назначение |
|---|---|---|---|---|---|
| `ForgeMinigameBandage` | `TracePathMinigameConfig` (`BandageWrap`, `MedicalArm`) | `ClientSimulatedValidated` | `CompactOverlay` | `Medical`, `Bandage` | Перевязка (тренировочный бинт и марля при включённом CVar) |
| `ForgeMinigameTimingDemo` | `TimingBarMinigameConfig` (3 этапа) | `ClientSimulatedValidated` | `CompactOverlay` | `Technical` | Демонстрация skill-check полосы |
| `ForgeMinigameSequenceServerDemo` | `SequenceMinigameConfig` (4 стрелки) | `ServerAuthoritative` | `ActionWindow` | `Hacking` | Демонстрация серверного ввода последовательности |
| `ForgeMinigameBalanceDemo` | `BalanceGaugeMinigameConfig` | `ClientSimulatedValidated` | `CompactOverlay` | `Engineering` | Демонстрация удержания маркера в зоне |
| `ForgeMinigameAstroDodge` | `AstroDodgeConfig` (360×240, endless) | `ClientSimulatedValidated` | `StandaloneWindow` | `Arcade` | Эталонная 2D-аркада с 60 Hz replay |

### Сущности (`Resources/Prototypes/_Forge/Minigames/entities.yml`)

| ID сущности | Родитель | Описание |
|---|---|---|
| `ForgeTrainingBandage` | `Gauze1` | Тренировочный бинт с `ForgeTrainingBandage` — всегда запускает `ForgeMinigameBandage`, в том числе на здоровых целях |
| `ArcadeForgeAstroDodge` | `ArcadeBase` | Мульти-автомат с `ForgeMinigameHost` (каталог из `ForgeMinigameAstroDodge`, `ForgeMinigameTimingDemo`, `ForgeMinigameBalanceDemo`), питанием, зрителями и рекордами |
| `AstroDodgeCartridge` | `NFBasePDACartridge` | Картридж КПК с `ForgeMinigameCartridge`, `UIFragment` (`ForgeMinigameCartridgeUi`) и локальным `ForgeMinigameHost` для рекордов |

---

## CVar (`Content.Shared/_Forge/CCVars.Forge.cs`)

| CVar | Константа (`ForgeCCVars`) | Тип | По умолчанию | Флаги | Описание |
|---|---|---|---|---|---|
| `forge.minigames.enabled` | `MinigamesEnabled` | `bool` | `true` | `SERVER \| REPLICATED` | Глобальное включение фреймворка. При `false` метод `TryStart` всегда возвращает `false` |
| `forge.minigames.bandage_enabled` | `MinigamesBandageEnabled` | `bool` | `false` | `SERVER \| REPLICATED` | Перехват обычной марли (`Gauze`) миниигрой перевязки вместо стандартного `DoAfter` (тренировочный бинт работает всегда) |
| `forge.minigames.validation_tolerance_seconds` | `MinigamesValidationToleranceSeconds` | `float` | `0.6` | `SERVERONLY` | Допуск по сетевой задержке (в секундах) при проверке `MinDurationSeconds` и `TimeLimitSeconds` (минимум `0.1f`) |

---

## Отладочная команда

```text
forgeminigame <prototypeId> [player]
```

- Требует флаг прав `AdminFlags.Debug` (`Content.Server/_Forge/Minigames/Commands/ForgeMinigameCommand.cs`).
- Поддерживает автодополнение для `prototypeId` (из `ForgeMinigamePrototype`) и имён подключённых игроков.
- Если `player` не указан, запускается для `shell.Player?.AttachedEntity`.
- Запускается с `InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone()`, чтобы можно было тестировать любые прототипы без предмета в руках и стоя на месте.
