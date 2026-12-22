using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

[Serializable, NetSerializable]
public enum SequenceMode : byte
{
    /// <summary>The full sequence stays visible and the player inputs it in order.</summary>
    PromptVisible,

    /// <summary>Symbols flash briefly and are hidden before the player repeats them from memory.</summary>
    MemoryRecall,
}

[Serializable, NetSerializable]
public enum SequenceLabelStyle : byte
{
    Arrows,
    Numeric,
    Symbols,
}

/// <summary>
/// Sequence input / memory recall template. Supports both <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/>
/// and <see cref="ForgeMinigameAuthorityMode.ServerAuthoritative"/> modes.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SequenceMinigameConfig : ForgeMinigameConfig
{
    [DataField]
    public int Length = 5;

    [DataField]
    public int SymbolCount = 4;

    [DataField]
    public SequenceMode Mode = SequenceMode.PromptVisible;

    [DataField]
    public SequenceLabelStyle LabelStyle = SequenceLabelStyle.Arrows;

    [DataField]
    public int MaxMistakes = 1;

    [DataField]
    public float MinStepSeconds = 0.08f;

    [DataField]
    public float FlashDuration = 0.45f;
}

[Serializable, NetSerializable]
public readonly record struct SequenceStepSample(int Symbol, float TimeSeconds);

[Serializable, NetSerializable]
public sealed class SequenceProof : ForgeMinigameProof
{
    public List<SequenceStepSample> Steps;

    public SequenceProof(List<SequenceStepSample> steps)
    {
        Steps = steps;
    }
}

[Serializable, NetSerializable]
public sealed class SequenceStepInput : ForgeMinigameInput
{
    public int Symbol;

    public SequenceStepInput(int symbol)
    {
        Symbol = symbol;
    }
}

[Serializable, NetSerializable]
public sealed class SequenceStateSnapshot : ForgeMinigameStateSnapshot
{
    public int[] Sequence;
    public int CurrentIndex;
    public int Mistakes;
    public int MaxMistakes;
    public bool HideSymbols;
    public int SymbolCount;
    public SequenceLabelStyle LabelStyle;
    public bool LastInputCorrect;
    public int InputsReceived;

    public SequenceStateSnapshot(
        int[] sequence,
        int currentIndex,
        int mistakes,
        int maxMistakes,
        bool hideSymbols,
        int symbolCount,
        SequenceLabelStyle labelStyle,
        bool lastInputCorrect,
        int inputsReceived)
    {
        Sequence = sequence;
        CurrentIndex = currentIndex;
        Mistakes = mistakes;
        MaxMistakes = maxMistakes;
        HideSymbols = hideSymbols;
        SymbolCount = symbolCount;
        LabelStyle = labelStyle;
        LastInputCorrect = lastInputCorrect;
        InputsReceived = inputsReceived;
    }
}

public static class SequenceMath
{
    public static int EffectiveLength(SequenceMinigameConfig config, float difficultyMultiplier)
    {
        var diff = MathF.Max(0.5f, config.Difficulty * difficultyMultiplier);
        return Math.Clamp((int) MathF.Round(config.Length * (0.75f + 0.25f * diff)), 2, 16);
    }

    public static int EffectiveSymbolCount(SequenceMinigameConfig config)
    {
        return Math.Clamp(config.SymbolCount, 2, 6);
    }

    public static int EffectiveMaxMistakes(SequenceMinigameConfig config)
    {
        return Math.Clamp(config.MaxMistakes, 0, 10);
    }

    public static float MemoryRevealDuration(SequenceMinigameConfig config, int sequenceLength)
    {
        return MathF.Max(1.0f, MathF.Max(0.15f, config.FlashDuration) * sequenceLength);
    }

    public static float ComputeQuality(int mistakes)
    {
        return MinigameMath.Clamp01(1f - mistakes * 0.25f);
    }

    public static int ComputeScore(int matched, int mistakes, bool succeeded)
    {
        return matched * 100 + (succeeded && mistakes == 0 ? 150 : 0);
    }

    public static int[] GenerateSequence(int seed, SequenceMinigameConfig config, float difficultyMultiplier)
    {
        var len = EffectiveLength(config, difficultyMultiplier);
        var symbols = EffectiveSymbolCount(config);
        var rng = new MinigameRng(seed ^ 0x51C39E);
        var seq = new int[len];

        for (var i = 0; i < len; i++)
        {
            seq[i] = rng.NextInt(0, symbols);
        }

        return seq;
    }

    public static string GetSymbolLabel(SequenceLabelStyle style, int symbol)
    {
        return style switch
        {
            SequenceLabelStyle.Arrows => symbol switch
            {
                0 => "↑",
                1 => "→",
                2 => "↓",
                3 => "←",
                4 => "◆",
                _ => "●",
            },
            SequenceLabelStyle.Numeric => (symbol + 1).ToString(),
            _ => symbol switch
            {
                0 => "α",
                1 => "β",
                2 => "γ",
                3 => "δ",
                4 => "Ω",
                _ => "Ψ",
            },
        };
    }
}
