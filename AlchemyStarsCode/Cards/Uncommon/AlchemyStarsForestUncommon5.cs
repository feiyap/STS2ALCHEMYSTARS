using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using AlchemyStars.Characters;
using AlchemyStars.Keywords;
using AlchemyStars.Mechanics;
using AlchemyStars.Vfx;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;
using STS2RitsuLib.Scaffolding.Content;

namespace AlchemyStars.Cards;

/// <summary>
/// 樱华刹那·绯：X 费军团长；按森格数量 × 3/4 造成 X 次森属性伤害。
/// </summary>
[RegisterCard(typeof(AlchemyStarsCardPool))]
public sealed class AlchemyStarsForestUncommon5 : ModCardTemplate
{
    private const int BaseEnergyCost = 0;
    private const CardType CardKind = CardType.Attack;
    private const CardRarity CardRarityValue = CardRarity.Uncommon;
    private const TargetType CardTarget = TargetType.AnyEnemy;
    private const bool ShowInCardLibrary = true;
    private const decimal DamagePerCell = 3m;
    private const decimal DamagePerCellUpgradeBy = 1m;
    private const float TwoHitSlashIntervalSeconds = 0.24f;
    private const float FirstSlashGrayPauseSeconds = 0.42f;
    private const float GrayscaleTransitionSeconds = 0.34f;
    private const float PreFinisherPauseSeconds = 0.38f;
    private const float FinisherBulletTimeHoldSeconds = 0.34f;
    private const float FinisherSlowBwFadeSeconds = 1.05f;

    // 精心错开的全屏斜斩角度表（避开纯水平 0°，把严格水平横斩留给终结最后一刀）
    private static readonly float[] RapidSlashAngles = [-44f, 36f, -64f, 52f, -20f, 128f, -72f, 24f];

    protected override bool HasEnergyCostX => true;

    public override CardAssetProfile AssetProfile => new(
        PortraitPath: $"{Entry.ResPath}/images/cards/{GetType().Name}.png");

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(DamagePerCell, ValueProp.Move),
        AlchemyStarsKeywordText.InlineTitleVar("LegionCommander", AlchemyStarsKeywordIds.LegionCommander),
        AlchemyStarsKeywordText.InlineTitleVar("ForestTitle", AlchemyStarsKeywordIds.Forest)
    ];

    protected override HashSet<CardTag> CanonicalTags => [AlchemyStarsCardTags.LegionCommander];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        ModKeywordRegistry.GetCardKeyword(AlchemyStarsKeywordIds.Forest),
        ModKeywordRegistry.GetCardKeyword(AlchemyStarsKeywordIds.LegionCommander),
        CardKeyword.Retain
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromKeyword(ModKeywordRegistry.GetCardKeyword(AlchemyStarsKeywordIds.Forest)),
        
        
        HoverTipFactory.FromKeyword(CardKeyword.Retain)
    ];

    public AlchemyStarsForestUncommon5()
        : base(BaseEnergyCost, CardKind, CardRarityValue, CardTarget, ShowInCardLibrary)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);

        await AlchemyStarsCardHelpers.TryApplyLegionCommanderStat<DexterityPower>(
            choiceContext, Owner, this);

        var x = ResolveEnergyXValue();
        if (x <= 0)
            return;

        var cellCount = LightMechanic.CountEffectiveForestCellsForDamage(Owner);
        var damage = cellCount * DynamicVars.Damage.BaseValue;
        var target = cardPlay.Target;

        // 先完整播完原版眼神 Cut-in 与角色语音，再正式进入「枯山水」全屏居合斩屏演出
        await AlchemyStarsAttackVfxFactory.PlayCardShowcaseNowAsync(this, Owner.Creature);

        var stage = AlchemyStarsKaresansuiVfxNode.CreateInCombatRoom();
        var handedOffSlowFade = false;
        try
        {
            if (x <= 2)
            {
                // 仅 1 刀或 2 刀：不转灰、不转黑白、无子弹时间，直接砍出 1～2 次彩色全屏斩屏并残留刀痕
                for (var i = 0; i < x; i++)
                {
                    if (target.IsDead)
                    {
                        target = PickRandomEnemy();
                        if (target == null)
                            break;
                    }

                    var slashAngle = i == 0 ? -28f : 26f;
                    BindKaresansuiHit(stage, slashAngle, isGrayPhase: false, isFinalHorizontal: false);

                    // 第 0 条：仅第 1 刀挥手，后续刀不重复挥手
                    await LightMechanic.DealElementalAttackDamage(
                        choiceContext,
                        Owner,
                        this,
                        target,
                        damage,
                        LightElement.Forest,
                        cardPlay,
                        playAttackerAnim: i == 0);

                    if (i + 1 < x && HasLivingEnemy())
                        await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(TwoHitSlashIntervalSeconds);
                }

                // 稍作驻留让玩家看清屏幕上的 1～2 道刀痕后再淡出
                if (stage != null)
                {
                    await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(0.24f);
                    await stage.FadeOutAndDestroyAsync(0.26f);
                }

                return;
            }

            // === X >= 3：完整版《绯夜氏》「枯山水」全屏居合连斩 ===
            var rapidInterval = x >= 8 ? 0.065f : x >= 5 ? 0.085f : 0.105f;
            var executedFinisher = false;

            for (var i = 0; i < x; i++)
            {
                if (target.IsDead)
                {
                    target = PickRandomEnemy();
                    if (target == null)
                        break;
                }

                var isFirst = i == 0;
                var isLast = i == x - 1;
                var isSecondToLast = i == x - 2;

                if (isFirst)
                {
                    // 1) 第 1 刀：空裔唯一一次挥手 + 彩色斜向全屏斩屏残留刀痕
                    BindKaresansuiHit(stage, angleDeg: -28f, isGrayPhase: false, isFinalHorizontal: false);
                    await LightMechanic.DealElementalAttackDamage(
                        choiceContext,
                        Owner,
                        this,
                        target,
                        damage,
                        LightElement.Forest,
                        cardPlay,
                        playAttackerAnim: true);

                    // 2) 第 1 刀后暂停一小段时间，屏幕平滑转为枯山水灰阶
                    if (HasLivingEnemy())
                    {
                        stage?.TransitionToGrayscale(GrayscaleTransitionSeconds);
                        await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(FirstSlashGrayPauseSeconds);
                    }
                    else
                    {
                        break;
                    }
                }
                else if (!isLast)
                {
                    // 3) 迅速砍出中间第 2 刀 ～ 倒数第 2 刀，每刀全屏斜斩并在灰阶屏幕上残留刀痕
                    var angle = RapidSlashAngles[(i - 1) % RapidSlashAngles.Length] + (float)GD.RandRange(-4.0, 4.0);
                    BindKaresansuiHit(stage, angle, isGrayPhase: true, isFinalHorizontal: false);
                    await LightMechanic.DealElementalAttackDamage(
                        choiceContext,
                        Owner,
                        this,
                        target,
                        damage,
                        LightElement.Forest,
                        cardPlay,
                        playAttackerAnim: false);

                    if (!HasLivingEnemy())
                        break;

                    if (isSecondToLast)
                    {
                        // 4a) 倒数第 2 刀结束后再次暂停聚气，准备黑白横向绝命终结一刀
                        stage?.DeepenPreFinisherTension();
                        await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(PreFinisherPauseSeconds);
                    }
                    else
                    {
                        await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(rapidInterval);
                    }
                }
                else
                {
                    // 4b) 最后一刀：旧刀痕立刻淡出 + 本刀横向斩出后迅速淡出 + 瞬切黑白 + 子弹时间缓滞 + 沿横斩方向飘起满屏樱花
                    executedFinisher = true;
                    BindKaresansuiHit(stage, angleDeg: 0f, isGrayPhase: true, isFinalHorizontal: true);
                    await LightMechanic.DealElementalAttackDamage(
                        choiceContext,
                        Owner,
                        this,
                        target,
                        damage,
                        LightElement.Forest,
                        cardPlay,
                        playAttackerAnim: false);

                    // 等待干脆利落的子弹时间落地，随即转入非阻塞黑白屏缓慢淡出 + 满屏樱吹雪余韵
                    await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(FinisherBulletTimeHoldSeconds);
                }
            }

            // 5) 收尾：若走完终结一刀，保留黑白屏缓慢优雅淡回彩色并让满屏樱花飘完；否则快速收尾
            if (stage != null)
            {
                if (executedFinisher)
                {
                    stage.BeginSlowMonochromeFadeOut(FinisherSlowBwFadeSeconds);
                    handedOffSlowFade = true;
                }
                else
                {
                    await AlchemyStarsAttackVfxFactory.WaitRealSecondsAsync(0.14f);
                    await stage.FadeOutAndDestroyAsync(0.26f);
                }
            }
        }
        finally
        {
            AlchemyStarsAttackVfxFactory.SetHiiroKaresansuiHitHook(null);
            if (!handedOffSlowFade && stage != null && GodotObject.IsInstanceValid(stage))
                stage.ForceDestroyImmediate();
        }
    }

    private static void BindKaresansuiHit(
        AlchemyStarsKaresansuiVfxNode? stage,
        float angleDeg,
        bool isGrayPhase,
        bool isFinalHorizontal)
    {
        if (stage == null)
            return;

        var fired = false;
        AlchemyStarsAttackVfxFactory.SetHiiroKaresansuiHitHook(hitTarget =>
        {
            if (fired || !GodotObject.IsInstanceValid(stage))
                return;

            fired = true;
            var pos = AlchemyStarsAttackVfxFactory.GetCreatureVfxWorldPosition(hitTarget)
                ?? new Vector2(1280f, 540f);

            if (isFinalHorizontal)
                stage.TriggerFinalHorizontalSlash(pos);
            else
                stage.TriggerScreenSlash(pos, angleDeg, isGrayPhase, strongShake: !isGrayPhase);
        });
    }

    private bool HasLivingEnemy() =>
        CombatState?.HittableEnemies.Any(e => !e.IsDead) == true;

    private Creature? PickRandomEnemy()
    {
        var enemies = CombatState?.HittableEnemies.ToList();
        if (enemies == null || enemies.Count == 0)
            return null;

        return Owner.RunState.Rng.CombatTargets.NextItem(enemies);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(DamagePerCellUpgradeBy);
    }
}
