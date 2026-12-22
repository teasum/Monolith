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
        var maxMistakes = SequenceMath.EffectiveMaxMistakes(config);
        var maxEntries = expected.Length + maxMistakes + 1;

        if (proof.Steps.Count > maxEntries)
            return ForgeMinigameValidationResult.Reject("Too many sequence steps submitted.");

        var index = 0;
        var mistakes = 0;
        var lastTime = -config.MinStepSeconds;
        var minStep = MathF.Max(0f, config.MinStepSeconds - 0.025f);

        for (var i = 0; i < proof.Steps.Count; i++)
        {
            var step = proof.Steps[i];
            if (!float.IsFinite(step.TimeSeconds) || step.TimeSeconds < 0f)
                return ForgeMinigameValidationResult.Reject("Invalid sequence timestamp.");

            if (step.TimeSeconds < lastTime - 0.001f)
                return ForgeMinigameValidationResult.Reject("Non-monotonic sequence timestamp.");

            if (i > 0 && step.TimeSeconds - lastTime < minStep)
                return ForgeMinigameValidationResult.Reject("Sequence input faster than allowed minimum.");

            lastTime = step.TimeSeconds;

            if (index < expected.Length && step.Symbol == expected[index])
            {
                index++;
                continue;
            }

            mistakes++;
            if (mistakes > maxMistakes)
                break;
        }

        var succeeded = mistakes <= maxMistakes && index >= expected.Length;
        var quality = succeeded ? SequenceMath.ComputeQuality(mistakes) : 0f;
        var score = SequenceMath.ComputeScore(index, mistakes, succeeded);

        return ForgeMinigameValidationResult.Accept(
            succeeded ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed,
            quality,
            score,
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
    private readonly float _revealDuration;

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
        _maxMistakes = SequenceMath.EffectiveMaxMistakes(config);
        _mode = config.Mode;
        _labelStyle = config.LabelStyle;
        _revealDuration = SequenceMath.MemoryRevealDuration(config, _sequence.Length);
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
                Quality = SequenceMath.ComputeQuality(_mistakes);
                Score = SequenceMath.ComputeScore(_index, _mistakes, succeeded: true);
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
        if (_elapsed >= _revealDuration)
        {
            _revealedExpired = true;
            dirty = true;
        }
    }
}
