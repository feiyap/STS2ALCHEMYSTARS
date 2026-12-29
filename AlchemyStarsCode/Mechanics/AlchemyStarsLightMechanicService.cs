using System;
using System.Collections.Generic;
using AlchemyStars.Cards;
using AlchemyStars.Characters;
using AlchemyStars.Vfx;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace AlchemyStars.Mechanics;

/// <summary>
/// 协调光能/属性格战斗钩子。
/// </summary>
[RegisterSingleton]
public sealed class AlchemyStarsLightMechanicService : HookedSingletonModel
{
    public AlchemyStarsLightMechanicService() : base(HookType.Combat)
    {
    }

    public override async Task BeforeCombatStart()
    {
        var runState = CurrentRunState;
        if (runState == null)
        {
            await Task.CompletedTask;
            return;
        }

        await CardPlayAttackGroup.FinishAsync();
        AlchemyStarsAttackVfxFactory.ResetCombatState();

        foreach (var player in runState.Players)
        {
            AlchemyStarsRebellionBurningHelper.ResetTurnTracking(player);

            if (!LightMechanic.ShouldEnableMechanic(player))
                continue;

            LightMechanicCombatState.Reset(player);
            LightMechanic.InitializeForCombat(player);
            AlchemyStarsForestState.ResetCombatTracking(player);
        }
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        AlchemyStarsAttackVfxFactory.ResetCombatState();

        foreach (var player in room.CombatState.Players)
        {
            AlchemyStarsForestState.ResetCombatTracking(player);
            AlchemyStarsForestUncommon9.ResetAllThornSealDamageDisplays(player);
        }

        return Task.CompletedTask;
    }

    public override Task AfterCardExhausted(
        PlayerChoiceContext choiceContext,
        CardModel card,
        bool causedByEthereal)
    {
        if (card.Owner != null)
            AlchemyStarsFireRare5.SyncAllBulletDisplays(card.Owner);

        return Task.CompletedTask;
    }

    public override Task AfterFlush(
        PlayerChoiceContext choiceContext,
        Player player,
        IReadOnlyCollection<CardModel> flushedCards,
        IReadOnlyCollection<CardModel> retainedCards)
    {
        if (!LightMechanic.IsMechanicActive(player))
            return Task.CompletedTask;

        var retainCount = retainedCards.Count;
        if (retainCount <= 0)
            return Task.CompletedTask;

        AlchemyStarsForestState.NotifyCardsRetained(player, retainCount);
        AlchemyStarsForestUncommon9.SyncAllThornSealDamageDisplays(player);
        return Task.CompletedTask;
    }

    public override Task BeforeAttack(AttackCommand command) =>
        AlchemyStarsAttackVfxFactory.AttachAttackVfxAsync(command);

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (LightMechanicDamageContext.SuppressOutgoingMultiplier)
            return 1m;

        if (dealer?.Player == null || !LightMechanic.IsMechanicActive(dealer.Player))
            return 1m;

        var element = LightMechanicDamageContext.CurrentElement;
        var state = LightMechanic.GetActiveState(dealer.Player);
        if (state == null)
            return 1m;

        // 无属性伤害仅在虹光时吃增伤；先重算状态，避免缓存标志错误。
        state.UpdateRainbowState();
        if (element == null && !state.RainbowActive)
            return 1m;

        return LightMechanic.GetOutgoingDamageMultiplier(dealer.Player, element);
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
            return;

        foreach (var creature in participants)
        {
            var player = creature.Player;
            if (player == null || creature.IsDead || !LightMechanic.IsMechanicActive(player))
                continue;

            await LightMechanic.ResolveForestTurnEndBlock(player);
        }
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
            return;

        foreach (var creature in participants)
        {
            var player = creature.Player;
            if (player == null || creature.IsDead || !LightMechanic.IsMechanicActive(player))
                continue;

            await LightMechanic.ResolvePlayerTurnEnd(choiceContext, player);
        }
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        AlchemyStarsRebellionBurningHelper.ResetTurnTracking(player);
        AlchemyStarsPhantomThievesTracker.ResetTurn();

        if (!LightMechanic.IsMechanicActive(player))
            return;

        LightMechanic.ResetTurnCounters(player);
        AlchemyStarsForestState.TickTeaPartyCooldown(player);
        await Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 先结束这一次打出的攻击分组并重置本次出牌的 Cut-in 防重状态，再处理后续效果，避免活力被下一段攻击继续吃到。
        await CardPlayAttackGroup.FinishIfMatchAsync(cardPlay);
        AlchemyStarsAttackVfxFactory.NotifyCardPlayFinished(cardPlay.Card);
        await AlchemyStarsRebellionBurningHelper.TryEchoAfterPlay(choiceContext, cardPlay);
    }

    public override Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented)
            return Task.CompletedTask;

        var player = creature.Player;
        if (player == null)
            return CardPlayAttackGroup.FinishIfOwnerDiedAsync(creature);

        if (!LightMechanic.ShouldEnableMechanic(player))
            return CardPlayAttackGroup.FinishIfOwnerDiedAsync(creature);

        LightMechanic.ClearOnDeath(player);
        return CardPlayAttackGroup.FinishIfOwnerDiedAsync(creature);
    }
}
