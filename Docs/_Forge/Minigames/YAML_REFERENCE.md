# Справочник YAML и локализации (`_Forge/Minigames`)

Назад к обзору: [README.md](README.md). Пошаговые примеры: [GUIDES.md](GUIDES.md).

Все прототипы размещаются в `Resources/Prototypes/_Forge/Minigames/` с отступом в 2 пробела (`ij_yaml_indent_sequence_value = false`).

---

## 1. Прототип `type: forgeMinigame` (`ForgeMinigamePrototype`)

Определение: `Content.Shared/_Forge/Minigames/Core/ForgeMinigamePrototype.cs` (атрибут `[Prototype]` автоматически задаёт YAML-тип `forgeMinigame`).

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `id` | `string` | *(обязательно)* | Уникальный ID прототипа |
| `title` | `LocId` | `"forge-minigame-default-title"` | Ключ локализации заголовка окна/оверлея и каталога |
| `hint` | `LocId?` | `null` | Краткая подсказка в шапке (например, управление) |
| `authority` | `ForgeMinigameAuthorityMode` | `ClientSimulatedValidated` | `ClientSimulatedValidated` или `ServerAuthoritative` |
| `display` | `ForgeMinigameDisplayMode` | `CompactOverlay` | `CompactOverlay`, `ActionWindow` или `StandaloneWindow` |
| `captureKeyboard` | `bool` | `false` | Если `false`, клавиши движения (`WASD`) остаются свободны — игрок может отойти во время action QTE |
| `allowPause` | `bool` | `false` | Показывает кнопку паузы и разрешает паузу (в том числе при потере фокуса) |
| `allowRestart` | `bool` | `false` | Показывает кнопку перезапуска и разрешает рестарт с новым seed |
| `minDurationSeconds` | `float` | `0.25` | Минимальное время до принятия успешного завершения (`Succeeded`) с учётом `forge.minigames.validation_tolerance_seconds` |
| `maxDurationSeconds` | `float` | `15` | Максимальное активное время (без учёта паузы). `<= 0` отключает таймаут |
| `preferredSize` | `Vector2` | `360, 220` | Предпочитаемый размер рабочей области (`CompactOverlay`: 280–520 × 120–340; окна: 320–960 × 240–720 с +96px под шапку) |
| `tags` | `HashSet<string>` | `[]` | Произвольные теги (`Medical`, `Bandage`, `Hacking`, `Engineering`, `Technical`, `Arcade`) для подписчиков `ForgeMinigameModifyEvent` |
| `interrupts` | `ForgeMinigameInterruptRules` | `new()` | Правила прерывания сессии (см. ниже) |
| `config` | `ForgeMinigameConfig` | *(обязательно)* | Полиморфный конфиг через `!type:<ConfigClass>` |

### Базовые поля `ForgeMinigameConfig`

Наследуются **всеми** конфигами (`TimingBarMinigameConfig`, `SequenceMinigameConfig`, `TracePathMinigameConfig`, `BalanceGaugeMinigameConfig`, `AstroDodgeConfig`, `CustomMinigameConfig` и любыми вашими классами):

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `difficulty` | `float` | `1.0` | Базовый множитель сложности; дополнительно умножается на `ForgeMinigameModifyEvent.DifficultyMultiplier` |
| `maxScore` | `int` | `1000000` | Верхняя граница clamp для счёта в `DefaultForgeMinigameServerHandler` |

### `CustomMinigameConfig`

Для игр с `[ForgeMinigameId("...")]` без собственного класса конфига и без серверного обработчика:

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `viewId` | `string` | *(обязательно)* | Должен совпадать с `[ForgeMinigameId("...")]` (без учёта регистра) |

---

## 2. `ForgeMinigameInterruptRules`

Определение: `Content.Shared/_Forge/Minigames/Core/ForgeMinigameInterruptRules.cs`.

| Поле | Тип | `new()` (YAML) | `DefaultAction()` | `DefaultStandalone()` | Описание |
|---|---|---|---|---|---|
| `breakOnMove` | `bool` | `true` | `true` | `false` | Отменять при смещении игрока или изменении дистанции до `Target` сверх `movementThreshold` |
| `breakOnWeightlessMove` | `bool` | `true` | `true` | `false` | При `false` не прерывать по движению в невесомости |
| `movementThreshold` | `float` | `0.35` | `0.35` | `0.35` | Допустимое смещение (в тайлах) |
| `distanceThreshold` | `float?` | `null` | `null` | `null` | Максимальная дистанция до `Target` (и до `Host`, если задан); при `null` используется стандартный радиус взаимодействия `InRangeUnobstructed` |
| `needHand` | `bool` | `false` | `true` | `false` | Требовать наличие рук и запоминать активную руку и предмет |
| `breakOnDropItem` | `bool` | `true` | `true` | `false` | Отменять, если начальный предмет больше не удерживается (действует только при `needHand: true`) |
| `breakOnHandChange` | `bool` | `true` | `true` | `false` | Отменять при переключении активной руки (действует только при `needHand: true`) |
| `breakOnDamage` | `bool` | `false` | `false` | `false` | Отменять при получении урона (включая Wolfmed `PartDamageAppliedEvent`) |
| `damageThreshold` | `FixedPoint2` | `1` | `1` | `1` | Порог положительного урона для отмены |
| `requireCanInteract` | `bool` | `true` | `true` | `true` | Проверять `ActionBlockerSystem.CanInteract(user, target)` |
| `cancelOnIncapacitated` | `bool` | `true` | `true` | `true` | Отменять при переходе в `Critical` или `Dead` |

> Обратите внимание: в YAML-конструкторе `new()` поле `needHand` по умолчанию равно **`false`**, тогда как в коде `ForgeMinigameInterruptRules.DefaultAction()` оно равно **`true`**. Если задаёте action QTE только через YAML (без `InterruptsOverride`), явно указывайте `needHand: true`, если нужен контроль предмета в руке.

---

## 3. Встроенные шаблоны и конфиги

### 3.1 `TimingBarMinigameConfig`

Многоэтапный skill-check с движущимся курсором (`Content.Shared/_Forge/Minigames/Templates/TimingBarMinigame.cs`).

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `stages` | `int` | `3` | Число этапов (валидатор клампит в `[1..12]`) |
| `cursorSpeed` | `float` | `1.15` | Базовая скорость курсора |
| `speedStepPerStage` | `float` | `0.18` | Прибавка скорости за каждый этап |
| `oscillate` | `bool` | `true` | `true`: ходит туда-обратно; `false`: зацикливается с 0 до 1 |
| `zoneWidth` | `float` | `0.18` | Ширина зелёной зоны `Good` (в долях полосы `[0..1]`) |
| `perfectZoneWidth` | `float` | `0.05` | Ширина золотой зоны `Perfect` по центру `Good` |
| `maxMisses` | `int` | `1` | Допустимое число промахов (валидатор клампит в `[0..10]`) |

**Масштабирование сложности (`TimingBarMath`):**
- `diff = max(0.25, config.Difficulty * difficultyMultiplier)` для скорости: `speed = max(0.2, (cursorSpeed + speedStepPerStage * stage) * diff)`.
- `diff = max(0.35, config.Difficulty * difficultyMultiplier)` для ширин: `width = clamp(zoneWidth / sqrt(diff), 0.06, 0.6)`, `perfectWidth = clamp(perfectZoneWidth / sqrt(diff), 0.02, width * 0.65)`.

**Очки и качество (`TimingBarServerHandler`):**
- `Good`: +100 очков; `Perfect`: +200 очков.
- При успехе: `quality = clamp01(0.55 + 0.45 * (perfects / stages) - 0.12 * misses)`.
- Метрики: `cleared`, `misses`, `perfects`.

### 3.2 `SequenceMinigameConfig`

Ввод последовательности символов / запоминание (`Content.Shared/_Forge/Minigames/Templates/SequenceMinigame.cs`). Поддерживает **оба** режима: `ClientSimulatedValidated` и `ServerAuthoritative`.

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `length` | `int` | `5` | Базовая длина последовательности |
| `symbolCount` | `int` | `4` | Количество разных кнопок-символов (клампится в `[2..6]`) |
| `mode` | `SequenceMode` | `PromptVisible` | `PromptVisible` (подсказка видна всегда) или `MemoryRecall` (скрывается после показа) |
| `labelStyle` | `SequenceLabelStyle` | `Arrows` | `Arrows` (`↑ → ↓ ← ◆ ●`), `Numeric` (`1..6`), `Symbols` (`α β γ δ Ω Ψ`) |
| `maxMistakes` | `int` | `1` | Допустимое число ошибок (клампится в `[0..10]`) |
| `minStepSeconds` | `float` | `0.08` | Минимальный интервал между шагами в `ClientSimulatedValidated` (допуск `-0.025s`) |
| `flashDuration` | `float` | `0.45` | Время показа одного символа в `MemoryRecall` (общее время показа `max(1.0, flashDuration * length)`) |

**Масштабирование (`SequenceMath`):**
- `diff = max(0.5, config.Difficulty * difficultyMultiplier)`
- `effectiveLength = clamp(Round(length * (0.75 + 0.25 * diff)), 2, 16)`.

**Очки и качество (`SequenceServerHandler`):**
- +100 за каждый верный символ, +150 бонус за прохождение без ошибок.
- При успехе: `quality = clamp01(1 - mistakes * 0.25)`.
- Метрики (в `ClientSimulatedValidated`): `mistakes`, `matched`.

### 3.3 `TracePathMinigameConfig`

Проведение курсора по коридору и контрольным точкам (`Content.Shared/_Forge/Minigames/Templates/TracePathMinigame.cs`).

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `pattern` | `TracePathPattern` | `BandageWrap` | `BandageWrap` (спираль), `LinearCut` (волна), `ZigZagSuture` (зигзаг), `Custom` |
| `theme` | `TracePathTheme` | `Neutral` | Визуальная тема: `Neutral`, `MedicalArm`, `Welding` |
| `loops` | `int` | `3` | Число витков/сегментов (`BandageWrap`: `[2..6]`, `LinearCut`: `loops * 3` в `[6..18]`, `ZigZagSuture`: `loops * 2` в `[4..12]`) |
| `corridorRadius` | `float` | `0.085` | Полуширина допустимого коридора в нормализованных координатах `[0..1]` |
| `checkpoints` | `int` | `5` | Количество контрольных точек вдоль пути (клампится в `[2..16]`) |
| `minCoverage` | `float` | `0.72` | Минимальная доля сэмплов внутри коридора (валидатор клампит в `[0.2..0.98]`) |
| `customWaypoints` | `List<Vector2>` | `[]` | Точки `[0..1] × [0..1]` (используются при `pattern: Custom` и минимум 2 точках) |

**Масштабирование и валидация (`TracePathMath`, `TracePathServerHandler`):**
- `diff = max(0.4, config.Difficulty * difficultyMultiplier)`
- `effectiveCorridorRadius = clamp(corridorRadius / sqrt(diff), 0.03, 0.2)`.
- Радиус захвата контрольной точки: `corridor * 1.45`.
- Лимит сэмплов: `MaxProofSamples = 512`; лимит скорости курсора: `MaxNormalizedSpeed = 8.5`.
- При успехе: `quality = clamp01(0.5 * coverage + 0.5 * clamp01(1 - avgError / (corridor * 1.6)))`, `score = Round(quality * 1000 * checkpointsRatio)`.
- Метрики: `coverage`, `checkpoints`, `checkpointsTotal`, `avgError`.

### 3.4 `BalanceGaugeMinigameConfig`

Удержание индикатора внутри дрейфующей зоны (рыбалка, анестезия, бурение, стабилизация реактора) (`Content.Shared/_Forge/Minigames/Templates/BalanceGaugeMinigame.cs`).

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `holdAcceleration` | `float` | `2.6` | Ускорение вверх при удержании `Space` / ЛКМ |
| `gravity` | `float` | `2.0` | Ускорение вниз при отпускании |
| `maxVelocity` | `float` | `1.6` | Ограничение скорости маркера |
| `targetZoneHeight` | `float` | `0.28` | Высота целевой зоны (в `[0..1]`) |
| `targetDriftSpeed` | `float` | `0.85` | Скорость дрейфа зоны |
| `chargeRate` | `float` | `0.34` | Скорость заполнения шкалы внутри зоны (в секунду) |
| `drainRate` | `float` | `0.22` | Скорость спада шкалы вне зоны (в секунду) |
| `startCharge` | `float` | `0.25` | Начальный заряд |
| `targetCharge` | `float` | `1.0` | Целевой заряд (валидатор принимает успех при `>= targetCharge * 0.94`) |

**Масштабирование (`BalanceMath`, `BalanceGaugeServerHandler`):**
- `diff = max(0.4, config.Difficulty * difficultyMultiplier)`
- `effectiveZoneHeight = clamp(targetZoneHeight / sqrt(diff), 0.12, 0.55)`
- `speed = targetDriftSpeed * sqrt(diff)`
- Лимит сэмплов: `MaxProofSamples = 512`; лимит скорости маркера: `max(1.0, maxVelocity * 1.8)`.
- При успехе: `quality = clamp01(0.45 + 0.55 * insideRatio)`, `score = Round(quality * 1000)`.
- Метрики: `charge`, `insideRatio`.

### 3.5 `AstroDodgeConfig`

Эталонный конфиг 2D-аркады (`Content.Shared/_Forge/Minigames/Examples/AstroDodge/AstroDodgeMinigame.cs`).

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `virtualWidth` | `int` | `360` | Виртуальная ширина поля |
| `virtualHeight` | `int` | `240` | Виртуальная высота поля |
| `startingLives` | `int` | `3` | Стартовые жизни (клампится в `[1..9]`) |
| `targetScore` | `int` | `0` | Целевой счёт для победы; `0` = бесконечный режим на рекорд |
| `asteroidInterval` | `float` | `0.72` | Базовый интервал спавна астероидов (сек.) |
| `orbInterval` | `float` | `2.4` | Базовый интервал спавна энерго-сфер (+50 очков) |

---

## 4. Компоненты хостинга и картриджей

### `ForgeMinigameHost` (`ForgeMinigameHostComponent`)

Вешается на игровой автомат, консоль, терминал или портативное устройство (`Content.Shared/_Forge/Minigames/Components/ForgeMinigameHostComponent.cs`).

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `games` | `List<ProtoId<ForgeMinigamePrototype>>` | *(обязательно)* | 1 игра → запускается сразу; 2+ игр → открывается каталог `ForgeMinigameCatalogWindow` |
| `requirePower` | `bool` | `true` | Проверяет `ApcPowerReceiverComponent.Powered` и отменяет активные сессии с `HostLostPower` при обесточивании |
| `allowSpectators` | `bool` | `true` | Разрешает присоединяться зрителями (кнопка «Смотреть» в каталоге) |
| `singlePlayerLock` | `bool` | `false` | Если кто-то уже играет, второй игрок не начинает новую сессию (автоматически подключается зрителем при `allowSpectators: true`) |
| `openOnActivate` | `bool` | `true` | Открывать при `ActivateInWorldEvent` (только `Complex`) |
| `openOnUseInHand` | `bool` | `false` | Открывать при `UseInHandEvent` (для портативных игр) |
| `maxHighScores` | `int` | `5` | Длина таблицы рекордов на каждую игру (клампится в `[1..20]`) |
| `catalogTitle` | `LocId` | `"forge-minigame-catalog-title"` | Заголовок окна каталога |
| `winSound` | `SoundSpecifier` | `/Audio/Effects/kaching.ogg` | Звук победы или нового рекорда (`PlayPvs`) |
| `loseSound` | `SoundSpecifier` | `/Audio/Machines/buzz-two.ogg` | Звук поражения (`PlayPvs`) |

> Хост всегда запускает игры с `DisplayOverride = StandaloneWindow` и `InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone()`, передавая `HighScore` лучшего результата.

### `ForgeMinigameCartridge` (`ForgeMinigameCartridgeComponent`)

Вешается на картридж КПК (`Content.Shared/_Forge/Minigames/Components/ForgeMinigameCartridgeComponent.cs`).

| Поле | Тип | Описание |
|---|---|---|
| `minigame` | `ProtoId<ForgeMinigamePrototype>` | *(обязательно)* Запускаемый прототип миниигры |

Сопутствующие компоненты на сущности картриджа:
- `UIFragment` с `ui: !type:ForgeMinigameCartridgeUi`;
- `Cartridge` с `programName` и `icon`;
- опционально `ForgeMinigameHost` (`games: [<id>]`, `requirePower: false`, `allowSpectators: false`, `openOnActivate: false`) — нужен для сохранения локального рекорда картриджа и отображения его в окне программы КПК.

### `ForgeTrainingBandage` (`ForgeTrainingBandageComponent`)

| Поле | Тип | По умолчанию | Описание |
|---|---|---|---|
| `minigame` | `ProtoId<ForgeMinigamePrototype>` | `"ForgeMinigameBandage"` | Прототип миниигры при использовании тренировочного бинта |

---

## 5. Локализация (`.ftl`)

1. UI-строки, заголовки, подсказки и popups добавляются **в оба файла** с идентичными плейсхолдерами `{$var}`:
   - `Resources/Locale/ru-RU/_Forge/Minigames/minigames.ftl`
   - `Resources/Locale/en-US/_Forge/Minigames/minigames.ftl`
2. Названия и описания новых сущностей (`name` / `description` в YAML на английском) переводятся в `Resources/Locale/ru-RU/ss14-ru/prototypes/_Forge/Minigames/entities.ftl` (`ent-<Id>`, `.desc`, `.suffix`).

### Системные ключи HUD и UI (уже определены в `minigames.ftl`)

- Заголовки: `forge-minigame-default-title`, `forge-minigame-catalog-title`, `forge-minigame-window-title-spectator` (`{$title}`).
- HUD и кнопки: `forge-minigame-hud-score` (`{$score}`), `forge-minigame-hud-highscore` (`{$score}`), `forge-minigame-new-highscore`, `forge-minigame-paused`, `forge-minigame-btn-{play,spectate,pause,resume,restart,close}`.
- Результаты: `forge-minigame-result-succeeded` (`{$quality}`), `forge-minigame-result-{failed,timeout,cancelled,rejected}`.
- Хост и каталог: `forge-minigame-host-play-verb`, `forge-minigame-catalog-best` (`{$score}`, `{$player}`).
- Команда: `forge-minigame-cmd-{desc,help,unknown,player-not-found,no-entity,started,failed}`.
