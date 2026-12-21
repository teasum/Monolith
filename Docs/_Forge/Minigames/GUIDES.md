# Пошаговые руководства (`_Forge/Minigames`)

Назад к обзору: [README.md](README.md). Полные таблицы параметров см. в [YAML_REFERENCE.md](YAML_REFERENCE.md), [SERVER_API.md](SERVER_API.md) и [CLIENT_SDK.md](CLIENT_SDK.md).

---

## Сценарий A: Новая 2D мини-видеоигра без серверного кода

Подходит для аркад, пазлов и картриджей КПК, где не требуется строгий серверный replay-античит. Нужны всего **два новых файла** (C# view + YAML) и строки локализации. Серверный обработчик не нужен — автоматически подхватится `DefaultForgeMinigameServerHandler`.

### Шаг 1. Создайте view в `Content.Client/_Forge/Minigames/`

Унаследуйтесь от `ForgeMinigameSceneView` и пометьте класс атрибутом `[ForgeMinigameId("...")]`. Реестр `ForgeMinigameClientRegistry` найдёт его автоматически.

```csharp
using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames.Views;

[ForgeMinigameId("target_clicker")]
public sealed class TargetClickerView : ForgeMinigameSceneView
{
    private Vector2 _targetPos;
    private float _targetRadius = 16f;
    private int _score;
    private int _hits;
    private bool _finished;

    protected override Vector2 DefaultVirtualSize => new(360f, 240f);

    protected override void OnSceneStart()
    {
        _score = 0;
        _hits = 0;
        _finished = false;
        MoveTarget();
        Context.SetHudScore(0);
    }

    protected override void OnSceneUpdate(float dt)
    {
        if (_finished)
            return;

        if (Input.PrimaryMouseJustPressed &&
            Vector2.Distance(Input.PointerPosition, _targetPos) <= _targetRadius)
        {
            _hits++;
            _score += 100;
            Particles.EmitBurst(_targetPos, 14, Color.FromHex("#5CC8FF"));
            Particles.AddShake(2.5f, 0.12f);
            Context.PlaySound("/Audio/Effects/kaching.ogg", -10f);
            Context.SetHudScore(_score);

            if (_hits >= 10)
            {
                _finished = true;
                Context.Complete(ForgeMinigameOutcome.Succeeded, quality: 1f, score: _score);
                return;
            }

            MoveTarget();
        }
    }

    protected override void OnSceneDraw(MinigameDrawContext draw)
    {
        draw.Clear(Color.FromHex("#10141C"));
        draw.Circle(_targetPos, _targetRadius, Color.FromHex("#E05656"));
        draw.Circle(_targetPos, _targetRadius * 0.45f, Color.White);
        draw.Text($"Hits: {_hits}/10", new Vector2(8f, 8f), 12f, Color.White);
    }

    private void MoveTarget()
    {
        var pad = _targetRadius + 10f;
        _targetPos = new Vector2(
            Rng.NextFloat(pad, DefaultVirtualSize.X - pad),
            Rng.NextFloat(pad + 18f, DefaultVirtualSize.Y - pad));
    }
}
```

### Шаг 2. Добавьте YAML-прототип в `Resources/Prototypes/_Forge/Minigames/`

```yaml
- type: forgeMinigame
  id: ForgeTargetClicker
  title: forge-minigame-target-clicker-title
  hint: forge-minigame-target-clicker-hint
  authority: ClientSimulatedValidated
  display: StandaloneWindow
  captureKeyboard: true
  allowPause: true
  allowRestart: true
  minDurationSeconds: 1.0
  maxDurationSeconds: 30
  preferredSize: 420, 300
  tags:
  - Arcade
  config: !type:CustomMinigameConfig
    viewId: target_clicker
    maxScore: 1000
```

> `viewId` сопоставляется без учёта регистра (`StringComparer.OrdinalIgnoreCase`).

### Шаг 3. Добавьте локализацию

В `Resources/Locale/ru-RU/_Forge/Minigames/minigames.ftl`:
```ftl
forge-minigame-target-clicker-title = Тир
forge-minigame-target-clicker-hint = Кликайте по мишеням
```

В `Resources/Locale/en-US/_Forge/Minigames/minigames.ftl`:
```ftl
forge-minigame-target-clicker-title = Target Clicker
forge-minigame-target-clicker-hint = Click the targets
```

### Шаг 4. Прикрепите игру к автомату или картриджу КПК (опционально)

```yaml
# Игровой автомат (1 игра -> запускается сразу; 2+ -> открывается каталог с рекордами)
- type: entity
  id: ArcadeTargetClicker
  parent: ArcadeBase
  name: target clicker arcade
  components:
  - type: ForgeMinigameHost
    games:
    - ForgeTargetClicker
    requirePower: true
    allowSpectators: true

# Картридж КПК
- type: entity
  id: TargetClickerCartridge
  parent: NFBasePDACartridge
  name: target clicker cartridge
  components:
  - type: UIFragment
    ui: !type:ForgeMinigameCartridgeUi
  - type: Cartridge
    programName: forge-minigame-target-clicker-title
    icon:
      sprite: Structures/Machines/arcade.rsi
      state: screen_invaders
  - type: ForgeMinigameCartridge
    minigame: ForgeTargetClicker
  - type: ForgeMinigameHost
    games:
    - ForgeTargetClicker
    requirePower: false
    allowSpectators: false
    openOnActivate: false
```

Быстрый тест в игре: `forgeminigame ForgeTargetClicker`.

---

## Сценарий B: Action QTE на встроенном шаблоне (0 клиентского кода)

Подходит для перевязки, взлома, сварки, хирургии, калибровки. Клиентская часть, сериализация proof и серверная валидация уже реализованы для четырёх шаблонов: `TimingBarMinigameConfig`, `SequenceMinigameConfig`, `TracePathMinigameConfig`, `BalanceGaugeMinigameConfig`.

### Шаг 1. Опишите YAML-прототип

```yaml
- type: forgeMinigame
  id: ForgeLockpickDoor
  title: forge-minigame-lockpick-title
  hint: forge-minigame-lockpick-hint
  display: CompactOverlay
  captureKeyboard: false
  maxDurationSeconds: 12
  tags:
  - Hacking
  config: !type:TimingBarMinigameConfig
    stages: 3
    cursorSpeed: 1.3
    zoneWidth: 0.16
    perfectZoneWidth: 0.04
    maxMisses: 1
```

### Шаг 2. Запустите сессию из серверной системы и обработайте события

```csharp
using Content.Server._Forge.Minigames;
using Content.Shared._Forge.Minigames;

public sealed partial class LockpickResultEvent : ForgeMinigameResultEvent
{
    public bool SilentAttempt;
}

public sealed partial class LockpickSystem : EntitySystem
{
    [Dependency] private ServerForgeMinigameSystem _minigames = default!;

    public override void Initialize()
    {
        base.Initialize();
        // NOTE: class events are delivered by value (NO ref).
        SubscribeLocalEvent<DoorComponent, LockpickResultEvent>(OnLockpickResult);
        SubscribeLocalEvent<DoorComponent, ForgeMinigameProgressEvent>(OnLockpickProgress);
    }

    public bool TryStartLockpick(EntityUid user, EntityUid doorUid, EntityUid lockpickUid)
    {
        var interrupts = ForgeMinigameInterruptRules.DefaultAction();
        interrupts.BreakOnDamage = true;

        return _minigames.TryStart(new ForgeMinigameStartArgs(
            user,
            "ForgeLockpickDoor",
            new LockpickResultEvent { SilentAttempt = true },
            eventTarget: doorUid,
            target: doorUid,
            used: lockpickUid)
        {
            InterruptsOverride = interrupts,
        }, out _);
    }

    private void OnLockpickProgress(EntityUid uid, DoorComponent comp, ForgeMinigameProgressEvent args)
    {
        if (args.PrototypeId != "ForgeLockpickDoor")
            return;

        // Intermediate pin feedback (stage 0..StageCount-1).
    }

    private void OnLockpickResult(EntityUid uid, DoorComponent comp, LockpickResultEvent args)
    {
        if (args.Outcome == ForgeMinigameOutcome.Succeeded)
        {
            var isQuiet = args.SilentAttempt && args.Quality >= 0.9f;
            // Open door, apply bonus for high Quality.
            // To chain another round immediately (like DoAfterEvent.Repeat):
            // args.Repeat = true;
        }
    }
}
```

> **Важно про перехват ванильных взаимодействий:** не подписывайтесь на ту же пару `(Component, Event)`, на которую уже подписана upstream-система (в SS14 это вызовет конфликт/дублирование порядка). Например, `ForgeBandageMinigameSystem` в `Content.Server/_Forge/Minigames/Examples/ForgeBandageMinigameSystem.cs` подписывается на `TagComponent` и `ForgeTrainingBandageComponent` с `before: [typeof(HealingSystem)]`, а не на `HealingComponent`.

---

## Сценарий C: Новый переиспользуемый шаблон с серверной валидацией

Если ни один из 4 встроенных шаблонов не подходит и вы хотите использовать механику в нескольких YAML-прототипах с проверкой результата на сервере:

### Шаг 1. Shared: конфиг, proof и детерминированная математика

```csharp
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

[Serializable, NetSerializable]
public sealed partial class DialTuneConfig : ForgeMinigameConfig
{
    [DataField]
    public int Dials = 3;

    [DataField]
    public float Tolerance = 0.08f;
}

[Serializable, NetSerializable]
public sealed class DialTuneProof : ForgeMinigameProof
{
    public List<float> Values;

    public DialTuneProof(List<float> values)
    {
        Values = values;
    }
}

public static class DialTuneMath
{
    public static float[] GetTargets(int seed, int dials)
    {
        var rng = new MinigameRng(seed ^ 0x4D1A7E);
        var res = new float[Math.Clamp(dials, 1, 8)];
        for (var i = 0; i < res.Length; i++)
            res[i] = rng.NextFloat(0.15f, 0.85f);
        return res;
    }
}
```

### Шаг 2. Client: view, привязанное к `TConfig`

Унаследуйтесь от `ForgeMinigameSceneView<DialTuneConfig>` (или от `ForgeMinigameClientView<DialTuneConfig>` для обычных Robust UI `Control`, как в `SequenceView.cs`). Атрибут `[ForgeMinigameId]` здесь **не нужен** — `ForgeMinigameClientRegistry` свяжет view с `DialTuneConfig` автоматически.

```csharp
public sealed class DialTuneView : ForgeMinigameSceneView<DialTuneConfig>
{
    private float[] _targets = Array.Empty<float>();
    private float[] _values = Array.Empty<float>();

    protected override void OnSceneStart()
    {
        _targets = DialTuneMath.GetTargets(Context.Seed, Config.Dials);
        _values = new float[_targets.Length];
    }

    private void Submit()
    {
        Context.Complete(
            ForgeMinigameOutcome.Succeeded,
            quality: 1f,
            score: 300,
            proof: new DialTuneProof(new List<float>(_values)));
    }
}
```

### Шаг 3. Server: обработчик `ForgeMinigameServerHandler<TConfig>`

`ForgeMinigameServerRegistry` найдёт класс автоматически.

```csharp
using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames.Handlers;

public sealed class DialTuneServerHandler : ForgeMinigameServerHandler<DialTuneConfig>
{
    protected override ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        DialTuneConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.Proof is not DialTuneProof proof)
            return ForgeMinigameValidationResult.Reject("Missing DialTuneProof.");

        var targets = DialTuneMath.GetTargets(session.Seed, config.Dials);
        if (proof.Values.Count != targets.Length)
            return ForgeMinigameValidationResult.Reject("Invalid dial count.");

        var totalError = 0f;
        for (var i = 0; i < targets.Length; i++)
        {
            if (!MinigameMath.IsFinite(proof.Values[i]))
                return ForgeMinigameValidationResult.Reject("Non-finite dial value.");

            var err = MathF.Abs(proof.Values[i] - targets[i]);
            if (err > config.Tolerance)
                return ForgeMinigameValidationResult.Accept(ForgeMinigameOutcome.Failed, 0f, 0);

            totalError += err;
        }

        var avgErr = totalError / targets.Length;
        var quality = MinigameMath.Clamp01(1f - avgErr / MathF.Max(1e-4f, config.Tolerance));
        return ForgeMinigameValidationResult.Accept(
            ForgeMinigameOutcome.Succeeded,
            quality,
            (int) MathF.Round(quality * 500f));
    }
}
```

После этого любой YAML-прототип с `config: !type:DialTuneConfig` сразу готов к использованию.

---

## Сценарий D: `ServerAuthoritative` миниигра со скрытым состоянием и зрителями

Подходит, когда клиент **не должен знать секрет** (пароли, скрытые карты, взлом с ограниченным числом попыток) или когда несколько зрителей смотрят живой поток состояния. Эталон в репозитории: `Content.Server/_Forge/Minigames/Handlers/SequenceServerHandler.cs` и `Content.Client/_Forge/Minigames/Views/Templates/SequenceView.cs`.

### Шаг 1. Shared: конфиг, `ForgeMinigameInput` и `ForgeMinigameStateSnapshot`

Все сетевые классы **обязательно не-обобщённые** и помечены `[Serializable, NetSerializable]`.

```csharp
[Serializable, NetSerializable]
public sealed class GuessCodeInput : ForgeMinigameInput
{
    public int Digit;

    public GuessCodeInput(int digit)
    {
        Digit = digit;
    }
}

[Serializable, NetSerializable]
public sealed class GuessCodeSnapshot : ForgeMinigameStateSnapshot
{
    public int AttemptsLeft;
    public int LastHint; // -1 = too low, 0 = match, 1 = too high

    public GuessCodeSnapshot(int attemptsLeft, int lastHint)
    {
        AttemptsLeft = attemptsLeft;
        LastHint = lastHint;
    }
}
```

### Шаг 2. Server: `CreateInstance` и `IForgeMinigameAuthoritativeInstance`

```csharp
public sealed class GuessCodeServerHandler : ForgeMinigameServerHandler<GuessCodeConfig>
{
    protected override IForgeMinigameAuthoritativeInstance? CreateInstance(
        ForgeMinigameSession session,
        GuessCodeConfig config)
    {
        return new GuessCodeInstance(session.Seed, config);
    }
}

public sealed class GuessCodeInstance : IForgeMinigameAuthoritativeInstance
{
    private readonly int _secret;
    private int _attemptsLeft;
    private int _lastHint;

    public bool IsFinished { get; private set; }
    public ForgeMinigameOutcome Outcome { get; private set; }
    public float Quality { get; private set; }
    public int Score { get; private set; }
    public string? SummaryText { get; private set; }

    public GuessCodeInstance(int seed, GuessCodeConfig config)
    {
        var rng = new MinigameRng(seed);
        _secret = rng.NextInt(0, config.MaxNumber);
        _attemptsLeft = config.Attempts;
    }

    public ForgeMinigameStateSnapshot GetSnapshot()
    {
        // Never send _secret in the snapshot until finished (if desired).
        return new GuessCodeSnapshot(_attemptsLeft, _lastHint);
    }

    public void HandleInput(ForgeMinigameInput input)
    {
        if (IsFinished || input is not GuessCodeInput guess)
            return;

        _attemptsLeft--;
        if (guess.Digit == _secret)
        {
            IsFinished = true;
            Outcome = ForgeMinigameOutcome.Succeeded;
            Quality = 1f;
            Score = (_attemptsLeft + 1) * 100;
            return;
        }

        _lastHint = guess.Digit < _secret ? -1 : 1;
        if (_attemptsLeft <= 0)
        {
            IsFinished = true;
            Outcome = ForgeMinigameOutcome.Failed;
        }
    }

    public void Tick(float dt, out bool dirty)
    {
        dirty = false;
    }
}
```

### Шаг 3. Client: отправка ввода и отрисовка снимков (с учётом зрителя)

- Вызывайте `Context.SendInput(new GuessCodeInput(digit))` вместо `Context.Complete(...)`.
- Реагируйте на `OnServerSnapshot(ForgeMinigameStateSnapshot snapshot)` — туда же попадают снимки для зрителей (`Context.IsSpectator == true`).
- Блокируйте интерактивные элементы ввода, когда `Context.IsSpectator` равен `true`.
- В YAML укажите `authority: ServerAuthoritative`. Если клиент попытается прислать `ForgeMinigameFinishNetworkEvent` для такой сессии, сервер автоматически отклонит его (`ForgeMinigameOutcome.Rejected`) и запишет событие через `IAdminLogManager`.

---

## Сценарий E: Детерминированный 60 Hz Replay-античит (паттерн `AstroDodge`)

Позволяет получить плавный локальный геймплей 60 FPS без сетевого лага и при этом **математически доказать** честность набранного счёта на сервере. Эталон:
- `Content.Shared/_Forge/Minigames/Examples/AstroDodge/AstroDodgeMinigame.cs`
- `Content.Server/_Forge/Minigames/Examples/AstroDodgeServerHandler.cs`
- `Content.Client/_Forge/Minigames/Views/Examples/AstroDodgeSceneView.cs`

1. **Вынесите симуляцию в `Content.Shared`:** класс (как `AstroDodgeSim`) использует только `MinigameRng`, `MinigameMath` и константный шаг `FixedDelta = 1f / 60f`. Никаких `IRobustRandom`, `IGameTiming`, `EntityManager` или рендера.
2. **Сжимайте ввод в RLE:** храните битовую маску клавиш и записывайте `(Tick, Bits)` только в тики, когда ввод изменился (в `AstroDodgeSim` стоят жёсткие лимиты `MaxProofFrames = 4096` и `MaxReplayTicks = 60 * 60 * 30`).
3. **На клиенте** включите фиксированный шаг в `ForgeMinigameSceneView<TConfig>`:
   ```csharp
   protected override bool UseFixedTimestep => true;
   protected override float FixedStepSeconds => AstroDodgeSim.FixedDelta;
   ```
   В `OnSceneFixedUpdate(float fixedDt)` снимайте биты ввода, дописывайте смену состояния в лог, вызывайте `_sim.Step(bits)`, синхронизируйте визуальные эффекты по флагам `_sim.LastEvents` (частицы, тряска, звук) и по `_sim.Finished` отправляйте `AstroDodgeProof(frames, _sim.Tick)`.
4. **На сервере** в `AstroDodgeServerHandler.Validate(...)` вызывайте `AstroDodgeSim.Replay(session.Seed, config, session.DifficultyMultiplier, proof, out var sim, out var error)`. Обязательно проверяйте:
   - `FinalTick` и `Frames.Count` в допустимых пределах;
   - строго монотонное возрастание `frame.Tick`;
   - **используйте `sim.Score` и `sim.Won` из серверного реплея**, а не `request.ClaimedScore` / `request.ClaimedOutcome`.

---

## Сценарий F: Вмешательство в чужие миниигры (`ForgeMinigameModifyEvent`)

Любая система (трейты, навыки, опьянение, импланты, улучшенные инструменты) может влиять на запуск миниигр без правок их кода:

```csharp
// Subscription on User, Target, Used or Host entity (event is delivered by value, NO ref).
SubscribeLocalEvent<DrunkComponent, ForgeMinigameModifyEvent>((uid, _, args) =>
{
    if (args.Tags.Contains("Medical"))
    {
        args.DifficultyMultiplier *= 1.35f;
        args.TimeLimitSeconds *= 0.85f;
    }
});

// Auto-pass for a master tool on Used entity:
SubscribeLocalEvent<AutoSurgeonToolComponent, ForgeMinigameModifyEvent>((uid, _, args) =>
{
    if (args.Tags.Contains("Medical") && args.Used == uid)
    {
        args.AutoPass = true;
        args.AutoPassQuality = 0.95f;
    }
});

// Cancel launch with popup:
SubscribeLocalEvent<BrokenHandsComponent, ForgeMinigameModifyEvent>((uid, _, args) =>
{
    if (args.Tags.Contains("Hacking"))
    {
        args.CancelPopup = "Вы не можете удержать отмычку!";
        args.Cancel();
    }
});
```

Порядок рассылки `ForgeMinigameModifyEvent`: `User` → отличный от него `Target` → отличный `Used` → отличный `Host`. Как только любой подписчик вызывает `args.Cancel()`, дальнейшая рассылка останавливается и игроку показывается `CancelPopup` (если не пуст).
