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
            BreakOnMove = true,
            BreakOnWeightlessMove = true,
            MovementThreshold = 0.35f,
            NeedHand = true,
            BreakOnDropItem = true,
            BreakOnHandChange = true,
            BreakOnDamage = false,
            DamageThreshold = 1,
            RequireCanInteract = true,
            CancelOnIncapacitated = true,
        };
    }

    public static ForgeMinigameInterruptRules DefaultStandalone()
    {
        return new ForgeMinigameInterruptRules
        {
            BreakOnMove = false,
            BreakOnWeightlessMove = false,
            MovementThreshold = 0.35f,
            NeedHand = false,
            BreakOnDropItem = false,
            BreakOnHandChange = false,
            BreakOnDamage = false,
            DamageThreshold = 1,
            RequireCanInteract = true,
            CancelOnIncapacitated = true,
        };
    }

    public ForgeMinigameInterruptRules Clone()
    {
        return new ForgeMinigameInterruptRules
        {
            BreakOnMove = BreakOnMove,
            BreakOnWeightlessMove = BreakOnWeightlessMove,
            MovementThreshold = MovementThreshold,
            DistanceThreshold = DistanceThreshold,
            NeedHand = NeedHand,
            BreakOnDropItem = BreakOnDropItem,
            BreakOnHandChange = BreakOnHandChange,
            BreakOnDamage = BreakOnDamage,
            DamageThreshold = DamageThreshold,
            RequireCanInteract = RequireCanInteract,
            CancelOnIncapacitated = CancelOnIncapacitated,
        };
    }
}
