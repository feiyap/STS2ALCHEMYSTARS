using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AlchemyStars.Cards;
using AlchemyStars.Characters;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace AlchemyStars.Relics.Events;

/// <summary>
/// 星辰纹章：第 2 回合起每回合生成一张本轮还没出现过的旧印。
/// 四种旧印都生成过一次后的下一回合生成祭剑座并沉睡。
/// 打出祭剑座后唤醒，开始下一轮，并让后续旧印永久降费。
/// </summary>
[RegisterRelic(typeof(AlchemyStarsRelicPool))]
public sealed class AlchemyStarsStarCrest : ModRelicTemplate
{
    private enum OldSealKind
    {
        Frost,
        Guard,
        Rhyme,
        Requiem
    }

    private const int SealsBeforeSleep = 4;
    private const int AllSealsMask = 0b1111;

    /// <summary>
    /// 同一进程里按玩家记住本回合是否已经生成过。
    /// 遗物若被再次克隆，实例字段会丢，但本回合不该再出第二张。
    /// </summary>
    private static readonly Dictionary<ulong, int> LastGeneratedTurnByPlayer = new();

    private int _generatedSealMask;
    private bool _asleepThisCombat;
    private int _permanentCostReduction;

    /// <summary>
    /// 本轮已经出现过的旧印。按位记录，避免列表在克隆后丢失再重新抽到同一张。
    /// </summary>
    [SavedProperty]
    public int GeneratedSealMask
    {
        get => _generatedSealMask;
        set
        {
            AssertMutable();
            _generatedSealMask = value;
        }
    }

    /// <summary>
    /// 四种旧印都出现过后，本场战斗沉睡，直到祭剑座被打出。
    /// </summary>
    [SavedProperty]
    public bool AsleepThisCombat
    {
        get => _asleepThisCombat;
        set
        {
            AssertMutable();
            _asleepThisCombat = value;
        }
    }

    /// <summary>
    /// 祭剑座打出后累计的旧印降费。跨战斗保留。
    /// </summary>
    [SavedProperty]
    public int PermanentCostReduction
    {
        get => _permanentCostReduction;
        set
        {
            AssertMutable();
            _permanentCostReduction = value;
        }
    }

    /// <summary>
    /// 打出祭剑座：结束沉睡，并让后续旧印耗能永久 -1。
    /// </summary>
    public void AwakenAfterAltarPlayed()
    {
        AssertMutable();
        GeneratedSealMask = 0;
        AsleepThisCombat = false;
        if (Owner != null)
            LastGeneratedTurnByPlayer.Remove(Owner.NetId);
        PermanentCostReduction++;
        Flash();
        InvokeDisplayAmountChanged();
    }

    public override RelicRarity Rarity => RelicRarity.Event;

    protected override bool IsAllowedInternal(IRunState runState) => false;

    public override bool ShowCounter => true;

    public override int DisplayAmount => AsleepThisCombat ? 0 : SealsBeforeSleep - CountBits(GeneratedSealMask);

    public override RelicAssetProfile AssetProfile => new(
        IconPath: $"{Entry.ResPath}/images/relics/{GetType().Name}.png",
        IconOutlinePath: $"{Entry.ResPath}/images/relics/{GetType().Name}.png",
        BigIconPath: $"{Entry.ResPath}/images/relics/{GetType().Name}.png");

    public override Task BeforeCombatStart()
    {
        GeneratedSealMask = 0;
        AsleepThisCombat = false;
        LastGeneratedTurnByPlayer.Clear();
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || AsleepThisCombat)
            return;

        var turn = player.PlayerCombatState?.TurnNumber ?? 0;
        if (turn < 2)
            return;

        // 同一回合钩子若进来两次，第二次直接停，避免连出两张。
        if (LastGeneratedTurnByPlayer.TryGetValue(player.NetId, out var generatedTurn) && generatedTurn == turn)
            return;

        LastGeneratedTurnByPlayer[player.NetId] = turn;
        AbsorbSealsAlreadyInCombat(player);
        Flash();

        if (GeneratedSealMask == AllSealsMask)
        {
            var altar = CreateAltar(player);
            if (altar != null)
                await CardPileCmd.AddGeneratedCardToCombat(altar, PileType.Hand, player);

            AsleepThisCombat = true;
            InvokeDisplayAmountChanged();
            return;
        }

        var seal = CreateNextOldSeal(player);
        if (seal == null)
            return;

        await CardPileCmd.AddGeneratedCardToCombat(seal, PileType.Hand, player);
        InvokeDisplayAmountChanged();
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (PermanentCostReduction <= 0 || Owner == null || card.Owner != Owner)
            return false;

        if (card is not IAlchemyStarsOldSeal)
            return false;

        modifiedCost = Math.Max(0m, originalCost - PermanentCostReduction);
        return modifiedCost != originalCost;
    }

    /// <summary>
    /// 战斗牌堆里已经有的旧印记进本轮记录。
    /// 遗物克隆不会再带着一份共享列表，避免记录丢失后把已经出现过的旧印再生成一次。
    /// </summary>
    private void AbsorbSealsAlreadyInCombat(Player player)
    {
        var mask = GeneratedSealMask;
        foreach (var kind in Enum.GetValues<OldSealKind>())
        {
            if (IsSealInCombat(player, kind))
                mask |= 1 << (int)kind;
        }

        if (mask != GeneratedSealMask)
            GeneratedSealMask = mask;
    }

    private static bool IsSealInCombat(Player player, OldSealKind kind)
    {
        var piles = new[]
        {
            PileType.Hand,
            PileType.Draw,
            PileType.Discard,
            PileType.Exhaust,
            PileType.Play
        };

        foreach (var pileType in piles)
        {
            foreach (var card in pileType.GetPile(player).Cards)
            {
                if (MatchesKind(card, kind))
                    return true;
            }
        }

        return false;
    }

    private static bool MatchesKind(CardModel card, OldSealKind kind) => kind switch
    {
        OldSealKind.Frost => card is AlchemyStarsOldSealFrost,
        OldSealKind.Guard => card is AlchemyStarsOldSealGuard,
        OldSealKind.Rhyme => card is AlchemyStarsOldSealRhyme,
        _ => card is AlchemyStarsOldSealRequiem
    };

    private CardModel? CreateNextOldSeal(Player player)
    {
        var combatState = player.Creature.CombatState;
        if (combatState == null)
            return null;

        AbsorbSealsAlreadyInCombat(player);
        var available = new List<OldSealKind>(SealsBeforeSleep);
        foreach (var kind in Enum.GetValues<OldSealKind>())
        {
            if ((GeneratedSealMask & (1 << (int)kind)) == 0)
                available.Add(kind);
        }

        if (available.Count == 0)
            return null;

        var rng = player.RunState.Rng.CombatCardGeneration;
        var kindToCreate = available[rng.NextInt(available.Count)];
        // 先记下，再放进手牌。生成过程中若再次进入，不会把同一种旧印抽第二次。
        GeneratedSealMask |= 1 << (int)kindToCreate;

        return kindToCreate switch
        {
            OldSealKind.Frost => combatState.CreateCard<AlchemyStarsOldSealFrost>(player),
            OldSealKind.Guard => combatState.CreateCard<AlchemyStarsOldSealGuard>(player),
            OldSealKind.Rhyme => combatState.CreateCard<AlchemyStarsOldSealRhyme>(player),
            _ => combatState.CreateCard<AlchemyStarsOldSealRequiem>(player)
        };
    }

    private static int CountBits(int mask)
    {
        var count = 0;
        while (mask != 0)
        {
            count += mask & 1;
            mask >>= 1;
        }

        return count;
    }

    private static CardModel? CreateAltar(Player player)
    {
        var combatState = player.Creature.CombatState;
        if (combatState == null)
            return null;

        return combatState.CreateCard<AlchemyStarsOldSealAltar>(player);
    }
}
