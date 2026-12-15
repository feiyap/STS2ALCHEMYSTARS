using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace AlchemyStars.Powers;

/// <summary>
/// 易位王影：本回合为所有队友承担未格挡伤害（先消耗自身格挡），且持有者无法打出攻击牌。自身回合开始时移除。
/// </summary>
[RegisterPower]
public sealed class AlchemyStarsDisplacementKingShadowPower : AlchemyStarsPowerBase
{
    private bool _applyOwnerBlockToRedirectedDamage;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override bool ShouldPlay(CardModel card, AutoPlayType _)
    {
        if (card.Owner.Creature != Owner)
            return true;

        return card.Type != CardType.Attack;
    }

    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        Flash();
        await PowerCmd.Remove(this);
    }

    public override Creature ModifyUnblockedDamageTarget(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer)
    {
        if (amount <= 0m || Owner.IsDead || target == Owner || dealer == Owner)
            return target;

        if (!target.IsPlayer || target.Side != Owner.Side)
            return target;

        _applyOwnerBlockToRedirectedDamage = true;
        Flash();
        return Owner;
    }

    public override decimal ModifyHpLostAfterOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (!_applyOwnerBlockToRedirectedDamage)
            return amount;

        if (timing == DamagePreviewTiming.None)
            _applyOwnerBlockToRedirectedDamage = false;

        if (target != Owner || amount <= 0m)
            return amount;

        var blocked = Owner.DamageBlockInternal(amount, props, dryRun: timing != DamagePreviewTiming.None);
        return Math.Max(amount - blocked, 0m);
    }
}
