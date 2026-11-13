using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AlchemyStars.Mechanics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using STS2RitsuLib.Patching.Models;

namespace AlchemyStars.Patches;

/// <summary>
/// 原版眩晕没有钩子。心之怪盗团的追击写了眩晕结算，但没有任何地方调用。
/// 接到眩晕指令返回的任务上，调用方 await 时会把自动打出算进同一次结算。
/// </summary>
public sealed class CreatureStunPhantomThievesPatch : IPatchMethod
{
    public static string PatchId => "alchemy_stars_creature_stun_phantom_thieves";

    public static string Description => "Auto-play Phantom Thieves of Hearts when an enemy is stunned";

    public static bool IsCritical => false;

    public static ModPatchTarget[] GetTargets() =>
    [
        new(
            typeof(CreatureCmd),
            nameof(CreatureCmd.Stun),
            [typeof(Creature), typeof(Func<IReadOnlyList<Creature>, Task>), typeof(string)]),
    ];

    public static void Postfix(Creature creature, ref Task __result)
    {
        var inner = __result;
        __result = NotifyPhantomThievesAsync(inner, creature);
    }

    private static async Task NotifyPhantomThievesAsync(Task inner, Creature creature)
    {
        await inner;
        if (creature.CombatState == null || creature.IsDead || creature.Side != CombatSide.Enemy)
            return;

        await AlchemyStarsPhantomThievesTracker.AfterCreatureStunned(
            new BlockingPlayerChoiceContext(),
            creature);
    }
}
