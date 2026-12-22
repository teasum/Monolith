using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Interrupt conditions evaluated while a minigame session is running, mirroring <c>DoAfterArgs</c>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class ForgeMinigameInterruptRules
{
    [DataField]
    public bool BreakOnMove = true;

    [DataField]
    public bool BreakOnWeightlessMove = true;

    [DataField]
    public float MovementThreshold = 0.35f;

    [DataField]
    public float? DistanceThreshold;

    [DataField]
    public bool NeedHand;

    [DataField]
    public bool BreakOnDropItem = true;

    [DataField]
    public bool BreakOnHandChange = true;

    [DataField]
    public bool BreakOnDamage;

    [DataField]
    public FixedPoint2 DamageThreshold = 1;

    [DataField]
    public bool RequireCanInteract = true;

    [DataField]
    public bool CancelOnIncapacitated = true;

    public static ForgeMinigameInterruptRules DefaultAction()
    {
        return new ForgeMinigameInterruptRules
        {
            NeedHand = true,
        };
    }

    public static ForgeMinigameInterruptRules DefaultStandalone()
    {
        return new ForgeMinigameInterruptRules
        {
            BreakOnMove = false,
            BreakOnWeightlessMove = false,
            NeedHand = false,
            BreakOnDropItem = false,
            BreakOnHandChange = false,
        };
    }

    public ForgeMinigameInterruptRules Clone()
    {
        return (ForgeMinigameInterruptRules) MemberwiseClone();
    }
}
