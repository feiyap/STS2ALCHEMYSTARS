using AlchemyStars.Cards;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Patching.Models;

namespace AlchemyStars.Patches;

/// <summary>
/// 难以杀死把单次伤害压到层数。大罪穿甲弹和贯穿之星只无视这一次上限，不删除能力。
/// </summary>
public sealed class HardToKillDamageCapBypassPatch : IPatchMethod
{
    public static string PatchId => "alchemy_stars_hard_to_kill_damage_cap_bypass";

    public static string Description => "Let piercing cards ignore Hard to Kill damage cap without removing it";

    public static bool IsCritical => false;

    public static ModPatchTarget[] GetTargets() =>
    [
        new(
            typeof(HardToKillPower),
            nameof(HardToKillPower.ModifyDamageCap),
            [typeof(Creature), typeof(ValueProp), typeof(Creature), typeof(CardModel), typeof(CardPlay)]),
    ];

    public static void Postfix(CardModel? cardSource, ref decimal __result)
    {
        if (cardSource is AlchemyStarsRare3 or AlchemyStarsThunderRare3)
            __result = decimal.MaxValue;
    }
}
