using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames.Handlers;

/// <summary>
/// Server handler for <see cref="SequenceMinigameConfig"/> supporting both
/// <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/> and
/// <see cref="ForgeMinigameAuthorityMode.ServerAuthoritative"/> modes.
/// </summary>
public sealed class SequenceServerHandler : ForgeMinigameServerHandler<SequenceMinigameConfig>
{
    protected override ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        SequenceMinigameConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.Proof is not SequenceProof proof)
            return ForgeMinigameValidationResult.Reject("Missing SequenceProof.");

        var expected = SequenceMath.GenerateSequence(session.Seed, config, session.DifficultyMultiplier);
        var maxMistakes = Math.Clamp(config.MaxMistakes, 0, 10);
        var maxEntries = expected.Length + maxMistakes + 1;

        if (proof.Steps.Count > maxEntries)
            return ForgeMinigameValidationResult.Reject("Too many sequence steps submitted.");

        var index = 0;
        var mistakes = 0;
        var lastTime = -config.MinStepSeconds;
        var minStep = MathF.Max(0f, config.MinStepSeconds - 0.025f);

        foreach (var step in proof.Steps)
        {
            if (!MinigameMath.IsFinite(step.TimeSeconds) || step.TimeSeconds < 0f)
                return ForgeMinigameValidationResult.Reject("Invalid sequence timestamp.");

            if (step.TimeSeconds < lastTime - 0.001f)
                return ForgeMinigameValidationResult.Reject("Non-monotonic sequence timestamp.");

            if (index > 0 && step.TimeSeconds - lastTime < minStep)
                return ForgeMinigameValidationResult.Reject("Sequence input faster than allowed minimum.");

            lastTime = step.TimeSeconds;

            if (index < expected.Length && step.Symbol == expected[index])
            {
                index++;
                continue;
            }

            mistakes++;
            if (mistakes > maxMistakes)
            {
                return ForgeMinigameValidationResult.Accept(
                    ForgeMinigameOutcome.Failed,
                    0f,
                    index * 100,
                    null,
                    new Dictionary<string, float> { ["mistakes"] = mistakes, ["matched"] = index });
            }
        }

        var succeeded = index >= expected.Length;
        var quality = succeeded
            ? MinigameMath.Clamp01(1f - mistakes * 0.25f)
            : 0f;

        return ForgeMinigameValidationResult.Accept(
            succeeded ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed,
            quality,
            index * 100 + (succeeded && mistakes == 0 ? 150 : 0),
            null,
            new Dictionary<string, float> { ["mistakes"] = mistakes, ["matched"] = index });
    }

    protected override IForgeMinigameAuthoritativeInstance CreateInstance(
        ForgeMinigameSession session,
        SequenceMinigameConfig config)
    {
        return new SequenceAuthoritativeInstance(session.Seed, config, session.DifficultyMultiplier);
    }
}

public sealed class SequenceAuthoritativeInstance : IForgeMinigameAuthoritativeInstance
{
    private readonly int[] _sequence;
    private readonly int _symbolCount;
    private readonly int _maxMistakes;
    private readonly SequenceMode _mode;
    private readonly SequenceLabelStyle _labelStyle;
    private readonly float _flashDuration;

    private int _index;
    private int _mistakes;
    private int _inputsReceived;
    private bool _lastInputCorrect = true;
    private float _elapsed;
    private bool _revealedExpired;

    public bool IsFinished { get; private set; }
    public ForgeMinigameOutcome Outcome { get; private set; }
    public float Quality { get; private set; }
    public int Score { get; private set; }
    public string? SummaryText { get; private set; }

    public SequenceAuthoritativeInstance(int seed, SequenceMinigameConfig config, float difficultyMultiplier)
    {
        _sequence = SequenceMath.GenerateSequence(seed, config, difficultyMultiplier);
        _symbolCount = SequenceMath.EffectiveSymbolCount(config);
        _maxMistakes = Math.Clamp(config.MaxMistakes, 0, 10);
        _mode = config.Mode;
        _labelStyle = config.LabelStyle;
        _flashDuration = MathF.Max(0.15f, config.FlashDuration);
    }

    public ForgeMinigameStateSnapshot GetSnapshot()
    {
        var hide = _mode == SequenceMode.MemoryRecall && _revealedExpired;
        var visibleSeq = hide ? Array.Empty<int>() : (int[]) _sequence.Clone();
        return new SequenceStateSnapshot(
            visibleSeq,
            _index,
            _mistakes,
            _maxMistakes,
            hide,
            _symbolCount,
            _labelStyle,
            _lastInputCorrect,
            _inputsReceived);
    }

    public void HandleInput(ForgeMinigameInput input)
    {
        if (IsFinished || input is not SequenceStepInput step)
            return;

        if (_mode == SequenceMode.MemoryRecall && !_revealedExpired)
            _revealedExpired = true;

        _inputsReceived++;
        if (step.Symbol >= 0 && step.Symbol < _symbolCount && _index < _sequence.Length && step.Symbol == _sequence[_index])
        {
            _lastInputCorrect = true;
            _index++;
            Score += 100;

            if (_index >= _sequence.Length)
            {
                IsFinished = true;
                Outcome = ForgeMinigameOutcome.Succeeded;
                Quality = MinigameMath.Clamp01(1f - _mistakes * 0.25f);
                if (_mistakes == 0)
                    Score += 150;
            }
        }
        else
        {
            _lastInputCorrect = false;
            _mistakes++;
            if (_mistakes > _maxMistakes)
            {
                IsFinished = true;
                Outcome = ForgeMinigameOutcome.Failed;
                Quality = 0f;
            }
        }
    }

    public void Tick(float dt, out bool dirty)
    {
        dirty = false;
        if (IsFinished || _mode != SequenceMode.MemoryRecall || _revealedExpired)
            return;

        _elapsed += MathF.Max(0f, dt);
        if (_elapsed >= MathF.Max(1.0f, _flashDuration * _sequence.Length))
        {
            _revealedExpired = true;
            dirty = true;
        }
    }
}
