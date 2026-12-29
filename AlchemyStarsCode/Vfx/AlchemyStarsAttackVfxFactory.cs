using System;
using System.Collections.Generic;
using System.Linq;
using AlchemyStars.Cards;
using AlchemyStars.Characters;
using AlchemyStars.Mechanics;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.TestSupport;

namespace AlchemyStars.Vfx;

/// <summary>
/// 空裔模组攻击特效风格。
/// </summary>
public enum AlchemyStarsAttackVfxKind
{
    Neutral = 0,
    Fire = 1,
    Water = 2,
    Thunder = 3,
    Forest = 4,
    FireAndThunder = 5,
    Prismatic = 6,
}

/// <summary>
/// 基于白夜极光原生贴图构建各属性基础 2D 特效、跨屏光束、极坐标弧形大斩、全屏 AOE 与大招 Cut-in 闪影。
/// </summary>
internal static class AlchemyStarsAttackVfxFactory
{
    private const ulong MultiHitWindowMs = 380;
    private const ulong CardShowcaseCooldownMs = 680;
    private const ulong CardShowcaseSafetyExpiryMs = 15000;
    private const ulong ScreenShakeCooldownMs = 260;
    private const float GoldenAngleRad = 2.3999632f;

    private static readonly Dictionary<ulong, (ulong LastMs, int Combo)> TargetHitHistory = new();
    private static readonly Dictionary<string, ulong> ShowcaseCooldowns = new(StringComparer.Ordinal);
    private static CardModel? _showcasedCardInPlay;
    private static ulong _showcasedCardMs;
    private static ulong _lastShakeMs;
    private static Action<Creature>? _hiiroKaresansuiHitHook;

    public static void SetHiiroKaresansuiHitHook(Action<Creature>? hook) => _hiiroKaresansuiHitHook = hook;

    public static void NotifyCardPlayFinished(CardModel? card)
    {
        if (card == null || ReferenceEquals(_showcasedCardInPlay, card))
        {
            _showcasedCardInPlay = null;
            _showcasedCardMs = 0;
            _hiiroKaresansuiHitHook = null;
            AlchemyStarsSignatureVfxBuilder.ResetPerPlayCombo();
        }
    }

    public static void ResetCombatState()
    {
        _showcasedCardInPlay = null;
        _showcasedCardMs = 0;
        _hiiroKaresansuiHitHook = null;
        ShowcaseCooldowns.Clear();
        TargetHitHistory.Clear();
        AlchemyStarsSignatureVfxBuilder.ResetPerPlayCombo();
    }

    /// <summary>
    /// 允许专属多段演出卡牌（如绯的枯山水）在出牌首段前手动播完原版 Cut-in 与角色语音，
    /// 后续每次 AttackCommand 会因已完成出牌级展示而自动跳过重复 Cut-in。
    /// </summary>
    public static async Task PlayCardShowcaseNowAsync(CardModel card, Creature? attacker)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive)
            return;

        var kind = ResolveForAttack(card);
        var profile = AlchemyStarsAttackVfxCatalog.Resolve(card, command: null, kind);
        await TryPlayCardShowcaseAsync(card, attacker, kind, profile);
    }

    public static Vector2? GetCreatureVfxWorldPosition(Creature? creature) =>
        GetCreatureNode(creature)?.VfxSpawnPosition;

    /// <summary>
    /// 按真实时间（不受游戏加速倍率影响）等待指定秒数；测试模式下立即跳过。
    /// </summary>
    public static async Task WaitRealSecondsAsync(float seconds)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive || seconds <= 0f)
            return;

        if (Engine.GetMainLoop() is not SceneTree tree)
            return;

        try
        {
            var timer = tree.CreateTimer(seconds, processAlways: true, processInPhysics: false, ignoreTimeScale: true);
            await tree.ToSignal(timer, SceneTreeTimer.SignalName.Timeout);
        }
        catch
        {
            // 场景切换或树销毁时安全跳过等待
        }
    }

    public static AlchemyStarsAttackVfxKind FromElement(LightElement element) => element switch
    {
        LightElement.Fire => AlchemyStarsAttackVfxKind.Fire,
        LightElement.Water => AlchemyStarsAttackVfxKind.Water,
        LightElement.Thunder => AlchemyStarsAttackVfxKind.Thunder,
        LightElement.Forest => AlchemyStarsAttackVfxKind.Forest,
        LightElement.Prismatic => AlchemyStarsAttackVfxKind.Prismatic,
        _ => AlchemyStarsAttackVfxKind.Neutral,
    };

    /// <summary>
    /// 结合当前伤害上下文与卡牌属性关键词，解析本次攻击对应的特效风格。
    /// </summary>
    public static AlchemyStarsAttackVfxKind ResolveForAttack(CardModel? card)
    {
        if (LightMechanicDamageContext.IsFireAndThunder)
            return AlchemyStarsAttackVfxKind.FireAndThunder;

        if (LightMechanicDamageContext.CurrentElement is { } contextElement)
            return FromElement(contextElement);

        if (card == null)
            return AlchemyStarsAttackVfxKind.Neutral;

        var fire = AlchemyStarsCardHelpers.HasFireKeyword(card);
        var water = AlchemyStarsCardHelpers.HasWaterKeyword(card);
        var thunder = AlchemyStarsCardHelpers.HasThunderKeyword(card);
        var forest = AlchemyStarsCardHelpers.HasForestKeyword(card);
        var count = (fire ? 1 : 0) + (water ? 1 : 0) + (thunder ? 1 : 0) + (forest ? 1 : 0);

        if (count == 2 && fire && thunder)
            return AlchemyStarsAttackVfxKind.FireAndThunder;
        if (count > 1)
            return AlchemyStarsAttackVfxKind.Prismatic;
        if (fire)
            return AlchemyStarsAttackVfxKind.Fire;
        if (water)
            return AlchemyStarsAttackVfxKind.Water;
        if (thunder)
            return AlchemyStarsAttackVfxKind.Thunder;
        if (forest)
            return AlchemyStarsAttackVfxKind.Forest;

        return AlchemyStarsAttackVfxKind.Neutral;
    }

    /// <summary>
    /// 在 BeforeAttack 中统一为空裔 / 本模组攻击挂载分级 VFX：
    /// 有 Cut-in 时先同步播放原版大招 Cut-in 与角色语音并等待其收尾，再释放战斗特效与伤害结算。
    /// </summary>
    public static async Task AttachAttackVfxAsync(AttackCommand command)
    {
        if (TestMode.IsOn || CardPlayAttackGroup.IsCreatingContext)
            return;

        // 保留已有原版或单卡显式指定的受击特效，避免覆盖或重复叠加。
        if (command.HitVfx != null || command._customHitVfxNodes.Count > 0)
            return;

        var card = command.ModelSource as CardModel;
        var hasElementContext =
            LightMechanicDamageContext.IsFireAndThunder ||
            LightMechanicDamageContext.CurrentElement != null;
        var isModCard = card != null &&
            card.GetType().Namespace?.StartsWith("AlchemyStars", StringComparison.Ordinal) == true;
        var isModCharacterAttack =
            card != null &&
            command.Attacker?.Player?.Character is AlchemyStarsCharacter;

        if (!hasElementContext && !isModCard && !isModCharacterAttack)
            return;

        var kind = ResolveForAttack(card);
        var profile = AlchemyStarsAttackVfxCatalog.Resolve(card, command, kind);
        var attacker = command.Attacker;

        // 出牌级一次性演出：先播 Cut-in + 角色语音并等 Cut-in 收尾，随后再触发压暗与 AOE 战斗特效。
        if (profile.Tier != AttackVfxTier.Basic)
            await TryPlayCardShowcaseAsync(card, attacker, kind, profile);

        // 绯处于「枯山水」全屏斩屏演出时，由专属舞台在 AttackCommand 受击同一帧精确对拍触发全屏刀痕与子弹时间，不叠加旧版圆弧刀光
        if (profile.Signature == SignatureVfxId.Hiiro && _hiiroKaresansuiHitHook != null)
        {
            var hook = _hiiroKaresansuiHitHook;
            command.WithHitVfxNode(target =>
            {
                if (target != null)
                    hook(target);
                return null;
            });
            return;
        }

        command.WithHitVfxNode(target => CreateTieredHitVfx(attacker, target, kind, profile));
    }

    public static Node2D? CreateHitVfx(Creature? target, AlchemyStarsAttackVfxKind kind, float scale = 1f)
    {
        if (TestMode.IsOn || target == null || target.IsDead)
            return null;

        var creatureNode = GetCreatureNode(target);
        if (creatureNode == null)
            return null;

        var comboIndex = RegisterTargetHit(creatureNode.GetInstanceId());
        var offset = ComputeHitOffset(comboIndex);
        var comboScale = comboIndex == 0 ? 1f : RandRange(0.72f, 0.86f);
        var alphaScale = comboIndex == 0 ? 1f : 0.78f;

        var node = new AlchemyStarsAttackVfxNode
        {
            Name = $"AlchemyStarsVfx_{kind}",
            GlobalPosition = creatureNode.VfxSpawnPosition + offset,
            Scale = Vector2.One * (scale * comboScale),
        };

        var layers = BuildLayers(kind);
        if (alphaScale < 0.999f)
        {
            for (var i = 0; i < layers.Count; i++)
                layers[i] = CloneWithAlphaScale(layers[i], alphaScale);
        }

        node.Configure(layers);
        return node;
    }

    public static void SpawnOnCreature(Creature? target, AlchemyStarsAttackVfxKind kind, float scale = 1f)
    {
        if (target == null)
            return;

        var node = CreateHitVfx(target, kind, scale);
        if (node == null)
            return;

        target.GetVfxContainer()?.AddChildSafely(node);
    }

    /// <summary>
    /// 回合末「虹光」全体爆发终极演出：轻度全屏聚光 + 极光双法阵 + 跨屏彩虹主光束 + 敌阵冲天极光柱 + 震屏。
    /// </summary>
    public static void SpawnPrismaticBurst(Player player, IReadOnlyList<Creature> enemies)
    {
        if (TestMode.IsOn)
            return;

        var container = NCombatRoom.Instance?.CombatVfxContainer;
        if (container == null)
            return;

        var aliveNodes = enemies
            .Where(e => !e.IsDead)
            .Select(GetCreatureNode)
            .Where(n => n != null)
            .Cast<NCreature>()
            .ToList();
        if (aliveNodes.Count == 0)
            return;

        var viewportSize = NGame.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);
        var enemyCenter = Vector2.Zero;
        foreach (var n in aliveNodes)
            enemyCenter += n.VfxSpawnPosition;
        enemyCenter /= aliveNodes.Count;

        // 短暂轻柔和全屏聚光
        var dim = new AlchemyStarsScreenDimVfxNode();
        dim.Configure(viewportSize, Color.FromHtml("#0A0D24"), peakAlpha: 0.30f, duration: 0.44f);
        container.AddChildSafely(dim);

        // 从空裔身前射向敌阵中心的双螺旋虹光主光束
        var playerNode = GetCreatureNode(player.Creature);
        if (playerNode != null)
        {
            var beam = new AlchemyStarsBeamVfxNode();
            beam.Configure(
                playerNode.VfxSpawnPosition + new Vector2(64f, -18f),
                enemyCenter,
                AlchemyStarsAttackVfxAssets.BeamHelix,
                Color.FromHtml("#7CEFFF"),
                Color.FromHtml("#FF9AEF"),
                beamThickness: 155f,
                duration: 0.44f,
                scrollSpeed: 4.5f,
                showEndImpact: true);
            container.AddChildSafely(beam);
        }

        // 敌阵中心冲天彩虹极光柱
        var pillar = new AlchemyStarsBeamVfxNode();
        pillar.Configure(
            enemyCenter + new Vector2(0f, 160f),
            enemyCenter + new Vector2(0f, -420f),
            AlchemyStarsAttackVfxAssets.BeamHelix,
            Color.FromHtml("#FFE885"),
            Color.FromHtml("#7DF4FF"),
            beamThickness: 190f,
            duration: 0.48f,
            scrollSpeed: 5.0f,
            showEndImpact: false);
        container.AddChildSafely(pillar);

        // 敌阵中心双层巨型极光法阵 + 十字长耀斑 + 空间碎裂
        var centerpiece = new AlchemyStarsAttackVfxNode
        {
            Name = "AlchemyStarsVfx_PrismaticUlt",
            GlobalPosition = enemyCenter,
        };
        centerpiece.Configure(BuildPrismaticCenterpieceLayers());
        container.AddChildSafely(centerpiece);

        // 巨型交叉虹光双月斩
        var arc = new AlchemyStarsArcSlashVfxNode { GlobalPosition = enemyCenter };
        arc.AddArc(Color.FromHtml("#9EFAFF"), Color.FromHtml("#66B5FF"), radiusPx: 270f, rotationDeg: -22f, reverse: false, delay: 0.02f, duration: 0.32f, peakAlpha: 0.92f);
        arc.AddArc(Color.FromHtml("#FFE88A"), Color.FromHtml("#FF7CE8"), radiusPx: 255f, rotationDeg: 26f, reverse: true, delay: 0.07f, duration: 0.32f, peakAlpha: 0.88f);
        container.AddChildSafely(arc);

        TriggerShake(ShakeStrength.Medium, ShakeDuration.Short);

        // 每个敌人身上追加个体万色爆发
        foreach (var enemy in enemies)
        {
            if (!enemy.IsDead)
                SpawnOnCreature(enemy, AlchemyStarsAttackVfxKind.Prismatic, scale: 1.05f);
        }
    }

    private static bool TryAcquireCardShowcase(
        CardModel? card,
        AlchemyStarsAttackVfxKind kind,
        AttackVfxProfile profile)
    {
        if (card != null)
        {
            var now = Time.GetTicksMsec();
            if (ReferenceEquals(_showcasedCardInPlay, card) &&
                now - _showcasedCardMs < CardShowcaseSafetyExpiryMs)
            {
                return false;
            }

            _showcasedCardInPlay = card;
            _showcasedCardMs = now;
            AlchemyStarsSignatureVfxBuilder.ResetPerPlayCombo();
            return true;
        }

        var key = $"ctx_{kind}_{profile.Archetype}";
        return TryAcquireCooldown(key, CardShowcaseCooldownMs);
    }

    private static async Task TryPlayCardShowcaseAsync(
        CardModel? card,
        Creature? attacker,
        AlchemyStarsAttackVfxKind kind,
        AttackVfxProfile profile)
    {
        var container = NCombatRoom.Instance?.CombatVfxContainer;
        if (container == null)
            return;

        if (!TryAcquireCardShowcase(card, kind, profile))
            return;

        var (basePrimary, baseAccent) = GetPalette(kind);
        var primaryCol = profile.CutinPrimaryOverride ?? basePrimary;
        var accentCol = profile.CutinAccentOverride ?? baseAccent;
        var viewportSize = NGame.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);

        // 1. 先播大招 Cut-in 横条闪影并同步触发角色语音，等待 Cut-in 收尾后再进入战斗特效与伤害结算
        if (profile.EnableCutin && card != null)
        {
            var hasCustom = !string.IsNullOrWhiteSpace(profile.CustomCutinPath) &&
                            ResourceLoader.Exists(profile.CustomCutinPath);
            var cutinPath = hasCustom ? profile.CustomCutinPath! : card.PortraitPath;
            var isWideStrip = hasCustom && profile.CustomCutinIsWideStrip;
            if (!string.IsNullOrWhiteSpace(cutinPath) && ResourceLoader.Exists(cutinPath))
            {
                AlchemyStarsAttackVfxVoice.PlayRandom(profile.VoicePaths);
                var cutin = new AlchemyStarsCutinVfxNode();
                cutin.Configure(viewportSize, cutinPath, isWideStrip, primaryCol, accentCol);
                container.AddChildSafely(cutin);
                await Task.WhenAny(cutin.WaitForFinishAsync(), WaitRealSecondsAsync(1.15f));
            }
        }

        if (!GodotObject.IsInstanceValid(container) || attacker is { IsDead: true })
            return;

        // 2. Cut-in 结束后再触发 Ultimate 级短暂轻度压暗聚光（绯由「枯山水」专属灰阶/黑白滤镜接管，不叠加普通压暗）
        if (profile.Tier == AttackVfxTier.Ultimate && profile.Signature != SignatureVfxId.Hiiro)
        {
            var dim = new AlchemyStarsScreenDimVfxNode();
            dim.Configure(viewportSize, new Color(primaryCol.R * 0.14f, primaryCol.G * 0.14f, primaryCol.B * 0.20f, 1f), peakAlpha: 0.24f, duration: 0.36f);
            container.AddChildSafely(dim);
        }

        // 3. 群体 AOE 全敌阵横扫演出（优先招牌角色专属编排，否则走通用属性模板）
        if (profile.IsAoeSweep)
            SpawnAoeFieldSweep(container, attacker, kind, profile.Archetype, profile.Signature, primaryCol, accentCol);
    }

    private static void SpawnAoeFieldSweep(
        Control container,
        Creature? attacker,
        AlchemyStarsAttackVfxKind kind,
        HeavyVfxArchetype archetype,
        SignatureVfxId signature,
        Color primaryCol,
        Color accentCol)
    {
        var combatState = attacker?.CombatState;
        if (combatState == null)
            return;

        var enemyNodes = combatState.HittableEnemies
            .Where(e => !e.IsDead)
            .Select(GetCreatureNode)
            .Where(n => n != null)
            .Cast<NCreature>()
            .OrderBy(n => n.VfxSpawnPosition.X)
            .ToList();
        if (enemyNodes.Count == 0)
            return;

        var attackerPos = GetAttackerOrigin(attacker, enemyNodes[0].VfxSpawnPosition);
        var center = Vector2.Zero;
        foreach (var n in enemyNodes)
            center += n.VfxSpawnPosition;
        center /= enemyNodes.Count;

        if (AlchemyStarsSignatureVfxBuilder.TrySpawnSignatureAoeSweep(signature, container, attackerPos, enemyNodes, center))
            return;

        switch (archetype)
        {
            case HeavyVfxArchetype.TidalWave:
            {
                // 通用水 AOE：海啸浪墙 + 深水气泡漩涡，不再套光束激光
                var leftX = enemyNodes[0].VfxSpawnPosition.X - 180f;
                var rightX = enemyNodes[^1].VfxSpawnPosition.X + 200f;
                var sweepNode = new AlchemyStarsAttackVfxNode
                {
                    Name = "AlchemyStarsVfx_TidalWave",
                    GlobalPosition = center,
                };
                sweepNode.Configure(
                [
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.WaterWave,
                        Additive = false,
                        Duration = 0.44f,
                        FadeInRatio = 0.10f,
                        FadeOutStartRatio = 0.60f,
                        StartOffset = new Vector2(leftX - center.X, 18f),
                        EndOffset = new Vector2(rightX - center.X, 4f),
                        StartScale = new Vector2(1.45f, 1.35f),
                        EndScale = new Vector2(2.15f, 1.75f),
                        StartColor = Color.FromHtml("#9CF0FF"),
                        EndColor = Color.FromHtml("#2698FF"),
                        PeakAlpha = 0.90f,
                        ZOrder = 4,
                    },
                ]);
                container.AddChildSafely(sweepNode);

                var vortex = new AlchemyStarsVortexSwirlVfxNode();
                vortex.Configure(
                    center,
                    Color.FromHtml("#2294FF"),
                    Color.FromHtml("#C8F6FF"),
                    AlchemyStarsAttackVfxAssets.BubbleGlass,
                    AlchemyStarsAttackVfxAssets.BubbleRainbow,
                    orbitalCount: 12,
                    startRadius: 215f,
                    duration: 0.58f,
                    additiveOrbitals: false,
                    explodeAtEnd: true);
                container.AddChildSafely(vortex);
                break;
            }
            case HeavyVfxArchetype.ChainLightning:
            {
                // 通用雷 AOE：动态分叉锯齿跳电电弧 + 落地天雷，彻底取代直线激光雷
                var bolts = new AlchemyStarsLightningBoltVfxNode();
                var prevPos = attackerPos;
                for (var i = 0; i < enemyNodes.Count; i++)
                {
                    var nextPos = enemyNodes[i].VfxSpawnPosition;
                    bolts.AddChainArc(prevPos, nextPos, Color.FromHtml("#FFE84D"), Colors.White, delay: i * 0.045f, duration: 0.48f, width: 18f);
                    prevPos = nextPos;
                }
                bolts.AddSkyStrike(center, Color.FromHtml("#FFD438"), Color.FromHtml("#D6F2FF"), delay: 0.06f, duration: 0.48f, width: 20f);
                container.AddChildSafely(bolts);
                break;
            }
            case HeavyVfxArchetype.GroundShatter:
            {
                // 通用火/森/水砸地 AOE：破土熔岩喷泉/荆棘/冰锥，告别直条火柱激光
                var style = kind switch
                {
                    AlchemyStarsAttackVfxKind.Water => GroundEruptionStyle.IceSpikes,
                    AlchemyStarsAttackVfxKind.Forest => GroundEruptionStyle.Thorns,
                    _ => GroundEruptionStyle.MagmaGeyser,
                };
                var shadow = kind switch
                {
                    AlchemyStarsAttackVfxKind.Water => Color.FromHtml("#0D3B7A"),
                    AlchemyStarsAttackVfxKind.Forest => Color.FromHtml("#1B2E26"),
                    _ => Color.FromHtml("#8C190A"),
                };
                var spanW = Mathf.Clamp(enemyNodes[^1].VfxSpawnPosition.X - enemyNodes[0].VfxSpawnPosition.X + 220f, 220f, 420f);
                var eruption = new AlchemyStarsGroundEruptionVfxNode();
                eruption.Configure(center, style, primaryCol, accentCol, shadow, spikeCount: 5, spreadWidth: spanW, maxHeight: 245f, duration: 0.60f);
                container.AddChildSafely(eruption);
                break;
            }
            case HeavyVfxArchetype.SniperLock:
            {
                // 通用贯穿 AOE：逐名敌人锁定连点爆破，告别长条激光
                var lockBurst = new AlchemyStarsMultiLockBurstVfxNode();
                for (var i = 0; i < enemyNodes.Count; i++)
                {
                    lockBurst.AddShot(
                        enemyNodes[i].VfxSpawnPosition,
                        primaryCol,
                        accentCol,
                        delay: i * 0.07f,
                        useTechRadar: kind is AlchemyStarsAttackVfxKind.Water or AlchemyStarsAttackVfxKind.Thunder,
                        p5StarBurst: false,
                        showSmoke: kind == AlchemyStarsAttackVfxKind.Fire);
                }
                container.AddChildSafely(lockBurst);
                break;
            }
            case HeavyVfxArchetype.Beam:
            {
                // 通用远程齐射 AOE：天降弹幕雨，避免跟激光撞车
                var barrage = new AlchemyStarsSkyBarrageVfxNode();
                var projTex = kind == AlchemyStarsAttackVfxKind.Fire
                    ? AlchemyStarsAttackVfxAssets.FireballComet
                    : AlchemyStarsAttackVfxAssets.PierceSpearSheet;
                var isSheet = projTex == AlchemyStarsAttackVfxAssets.PierceSpearSheet;
                for (var i = 0; i < enemyNodes.Count; i++)
                {
                    barrage.AddProjectile(
                        enemyNodes[i].VfxSpawnPosition,
                        projTex,
                        accentCol,
                        primaryCol,
                        primaryCol,
                        accentCol,
                        delay: i * 0.06f,
                        fallDuration: 0.19f,
                        angleDeg: RandRange(-138f, -112f),
                        startDistance: 540f,
                        projectileScale: 0.92f,
                        hframes: isSheet ? 2 : 1,
                        vframes: isSheet ? 2 : 1,
                        fixedFrame: i % 4,
                        debrisSheet2x2Path: kind == AlchemyStarsAttackVfxKind.Water ? AlchemyStarsAttackVfxAssets.CrystalShardsSheet : AlchemyStarsAttackVfxAssets.RockShardsSheet,
                        showCrater: kind == AlchemyStarsAttackVfxKind.Fire);
                }
                container.AddChildSafely(barrage);
                break;
            }
            default:
            {
                // 通用森/火雷/万色 AOE：森用破土荆棘阵，其余用停顿维度直切（不再清一色弧形刀光）
                if (kind == AlchemyStarsAttackVfxKind.Forest)
                {
                    var spanW = Mathf.Clamp(enemyNodes[^1].VfxSpawnPosition.X - enemyNodes[0].VfxSpawnPosition.X + 220f, 220f, 420f);
                    var eruption = new AlchemyStarsGroundEruptionVfxNode();
                    eruption.Configure(center, GroundEruptionStyle.Thorns, primaryCol, accentCol, Color.FromHtml("#1B2E26"), spikeCount: 5, spreadWidth: spanW, maxHeight: 245f, duration: 0.60f);
                    container.AddChildSafely(eruption);
                }
                else
                {
                    var cutLen = Mathf.Clamp(enemyNodes[^1].VfxSpawnPosition.X - enemyNodes[0].VfxSpawnPosition.X + 300f, 380f, 640f);
                    var dimCut = new AlchemyStarsDimensionCutVfxNode();
                    dimCut.AddStraightCut(center, cutLen, -14f, primaryCol, Colors.White, delay: 0f, holdDuration: 0.13f, totalDuration: 0.52f, width: 24f);
                    dimCut.AddStraightCut(center, cutLen * 0.9f, 16f, accentCol, Colors.White, delay: 0.05f, holdDuration: 0.12f, totalDuration: 0.50f, width: 20f);
                    container.AddChildSafely(dimCut);
                }
                break;
            }
        }
    }

    private static Node2D? CreateTieredHitVfx(
        Creature? attacker,
        Creature? target,
        AlchemyStarsAttackVfxKind kind,
        AttackVfxProfile profile)
    {
        var baseNode = CreateHitVfx(target, kind, scale: profile.Tier == AttackVfxTier.Basic ? 1f : 1.06f);
        if (baseNode == null || profile.Tier == AttackVfxTier.Basic || target == null)
            return baseNode;

        var container = target.GetVfxContainer();
        var targetNode = GetCreatureNode(target);
        if (container == null || targetNode == null)
            return baseNode;

        var targetPos = targetNode.VfxSpawnPosition;
        var (primaryCol, accentCol) = GetPalette(kind);
        var isUlt = profile.Tier == AttackVfxTier.Ultimate;

        // 震屏（短窗节流避免多段连击抖晕）
        if (profile.Shake != ShakeStrength.None)
            TriggerShake(profile.Shake, ShakeDuration.Short);

        // 优先走 26 张招牌卡独一无二的专属命中演出
        if (AlchemyStarsSignatureVfxBuilder.TrySpawnSignatureHit(
                profile.Signature,
                container,
                GetAttackerOrigin(attacker, targetPos),
                targetPos))
        {
            return baseNode;
        }

        // 通用进阶/大招级单目标附加演出（按属性全面区分形态，告别清一色弧斩/激光）
        switch (profile.Archetype)
        {
            case HeavyVfxArchetype.ArcSlash:
            {
                if (kind == AlchemyStarsAttackVfxKind.Fire)
                {
                    // 火系单体重击：天降炽焰陨火轰炸
                    var barrage = new AlchemyStarsSkyBarrageVfxNode();
                    barrage.AddProjectile(
                        targetPos,
                        AlchemyStarsAttackVfxAssets.FireballComet,
                        Color.FromHtml("#FFE49E"),
                        Color.FromHtml("#FF4A1A"),
                        primaryCol,
                        accentCol,
                        fallDuration: 0.18f,
                        angleDeg: RandRange(-76f, -56f),
                        startDistance: 500f,
                        projectileScale: 1.0f,
                        boomSheetPath: AlchemyStarsAttackVfxAssets.FireworkSheet,
                        boomHframes: 4,
                        boomVframes: 2,
                        debrisSheet2x2Path: AlchemyStarsAttackVfxAssets.RockShardsSheet,
                        showCrater: true);
                    container.AddChildSafely(barrage);
                }
                else if (kind == AlchemyStarsAttackVfxKind.Forest)
                {
                    // 森系单体重击：破土翡翠荆棘突刺
                    var eruption = new AlchemyStarsGroundEruptionVfxNode();
                    eruption.Configure(targetPos, GroundEruptionStyle.Thorns, primaryCol, accentCol, Color.FromHtml("#1B2E26"), spikeCount: 4, spreadWidth: 145f, maxHeight: 215f, duration: 0.54f);
                    container.AddChildSafely(eruption);
                }
                else
                {
                    // 无属性单体重击：维度直切
                    var dimCut = new AlchemyStarsDimensionCutVfxNode();
                    dimCut.AddStraightCut(targetPos, 320f, RandSign() > 0f ? -26f : 26f, primaryCol, Colors.White, holdDuration: 0.11f, totalDuration: 0.46f, width: 22f);
                    container.AddChildSafely(dimCut);
                }
                break;
            }
            case HeavyVfxArchetype.CrossSlash:
            {
                // 交叉维度直切停顿碎裂
                var dimCut = new AlchemyStarsDimensionCutVfxNode();
                dimCut.AddStraightCut(targetPos, 340f, -28f, primaryCol, Colors.White, delay: 0f, holdDuration: 0.12f, totalDuration: 0.48f, width: 22f);
                dimCut.AddStraightCut(targetPos, 320f, 28f, accentCol, Colors.White, delay: 0.04f, holdDuration: 0.12f, totalDuration: 0.48f, width: 20f);
                container.AddChildSafely(dimCut);
                break;
            }
            case HeavyVfxArchetype.Beam:
            {
                if (!profile.IsAoeSweep)
                {
                    if (kind == AlchemyStarsAttackVfxKind.Thunder)
                    {
                        // 雷系单体重击：天降分叉锯齿真落雷
                        var bolts = new AlchemyStarsLightningBoltVfxNode();
                        bolts.AddSkyStrike(targetPos, Color.FromHtml("#FFE84D"), Colors.White, duration: 0.48f, width: isUlt ? 24f : 19f);
                        container.AddChildSafely(bolts);
                    }
                    else
                    {
                        // 水系单体重击：极寒冰锥破土穿刺 + 冰晶飞溅
                        var eruption = new AlchemyStarsGroundEruptionVfxNode();
                        eruption.Configure(targetPos, GroundEruptionStyle.IceSpikes, primaryCol, accentCol, Color.FromHtml("#0D3B7A"), spikeCount: 4, spreadWidth: 145f, maxHeight: 220f, duration: 0.54f);
                        container.AddChildSafely(eruption);
                    }
                }
                else
                {
                    SpawnImpactAccent(container, targetPos, primaryCol, accentCol, shatter: isUlt, reticle: false);
                }
                break;
            }
            case HeavyVfxArchetype.ChainLightning:
            {
                if (!profile.IsAoeSweep)
                {
                    var bolts = new AlchemyStarsLightningBoltVfxNode();
                    bolts.AddChainArc(GetAttackerOrigin(attacker, targetPos), targetPos, Color.FromHtml("#FFE84D"), Colors.White, duration: 0.44f, width: isUlt ? 20f : 16f);
                    container.AddChildSafely(bolts);
                }
                else
                {
                    SpawnImpactAccent(container, targetPos, Color.FromHtml("#FFE85C"), Colors.White, shatter: isUlt, reticle: false);
                }
                break;
            }
            case HeavyVfxArchetype.SniperLock:
            {
                if (!profile.IsAoeSweep)
                {
                    var lockBurst = new AlchemyStarsMultiLockBurstVfxNode();
                    lockBurst.AddShot(targetPos + new Vector2(-18f, -12f), primaryCol, accentCol, delay: 0f, useTechRadar: kind is AlchemyStarsAttackVfxKind.Water or AlchemyStarsAttackVfxKind.Thunder, showSmoke: kind == AlchemyStarsAttackVfxKind.Fire);
                    lockBurst.AddShot(targetPos + new Vector2(18f, 10f), primaryCol, accentCol, delay: 0.07f, useTechRadar: kind is AlchemyStarsAttackVfxKind.Water or AlchemyStarsAttackVfxKind.Thunder, showSmoke: kind == AlchemyStarsAttackVfxKind.Fire);
                    container.AddChildSafely(lockBurst);
                }
                else
                {
                    SpawnImpactAccent(container, targetPos, primaryCol, accentCol, shatter: true, reticle: true);
                }
                break;
            }
            case HeavyVfxArchetype.GroundShatter:
            {
                if (!profile.IsAoeSweep)
                {
                    var eruption = new AlchemyStarsGroundEruptionVfxNode();
                    eruption.Configure(targetPos, GroundEruptionStyle.MagmaGeyser, primaryCol, accentCol, Color.FromHtml("#8C190A"), spikeCount: 4, spreadWidth: 150f, maxHeight: 220f, duration: 0.54f);
                    container.AddChildSafely(eruption);
                }
                else
                {
                    SpawnImpactAccent(container, targetPos, primaryCol, accentCol, shatter: isUlt, reticle: false);
                }
                break;
            }
            case HeavyVfxArchetype.TidalWave:
            {
                if (!profile.IsAoeSweep)
                {
                    var eruption = new AlchemyStarsGroundEruptionVfxNode();
                    eruption.Configure(targetPos, GroundEruptionStyle.IceSpikes, primaryCol, accentCol, Color.FromHtml("#0D3B7A"), spikeCount: 4, spreadWidth: 145f, maxHeight: 215f, duration: 0.54f);
                    container.AddChildSafely(eruption);
                }
                else
                {
                    SpawnImpactAccent(container, targetPos, primaryCol, accentCol, shatter: false, reticle: false);
                }
                break;
            }
        }

        return baseNode;
    }

    private static void SpawnImpactAccent(
        Control container,
        Vector2 pos,
        Color primaryCol,
        Color accentCol,
        bool shatter,
        bool reticle)
    {
        var layers = new List<AttackVfxLayerSpec>
        {
            // 动漫大招标志性十字长拉丝闪光
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = 0.24f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.68f,
                EndScale = Vector2.One * 0.34f,
                StartRotationDeg = RandRange(-8f, 8f),
                EndRotationDeg = RandRange(-8f, 8f),
                StartColor = Colors.White,
                EndColor = accentCol,
                PeakAlpha = 0.84f,
                ZOrder = 5,
            },
            // 高清细光环扩散
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.32f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.16f,
                EndScale = Vector2.One * 0.62f,
                StartColor = accentCol,
                EndColor = primaryCol,
                PeakAlpha = 0.72f,
                ZOrder = 3,
            },
        };

        if (shatter)
        {
            var rot = RandRange(0f, 360f);
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SpaceShatter,
                Duration = 0.34f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.48f,
                StartScale = Vector2.One * 0.36f,
                EndScale = Vector2.One * 0.62f,
                StartRotationDeg = rot,
                EndRotationDeg = rot + RandRange(-6f, 6f),
                StartColor = Colors.White,
                EndColor = primaryCol,
                PeakAlpha = 0.76f,
                ZOrder = 2,
            });
        }

        if (reticle)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.TechReticle,
                Duration = 0.34f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.56f,
                StartScale = Vector2.One * 0.66f,
                EndScale = Vector2.One * 0.40f,
                StartRotationDeg = -40f,
                EndRotationDeg = 50f,
                StartColor = accentCol,
                EndColor = primaryCol,
                PeakAlpha = 0.88f,
                ZOrder = 4,
            });
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SniperCrosshair,
                Duration = 0.30f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.54f,
                StartScale = Vector2.One * 0.95f,
                EndScale = Vector2.One * 0.65f,
                StartColor = Colors.White,
                EndColor = accentCol,
                PeakAlpha = 0.90f,
                ZOrder = 5,
            });
        }

        var accentNode = new AlchemyStarsAttackVfxNode
        {
            Name = "AlchemyStarsVfx_HeavyAccent",
            GlobalPosition = pos,
        };
        accentNode.Configure(layers);
        container.AddChildSafely(accentNode);
    }

    private static List<AttackVfxLayerSpec> BuildPrismaticCenterpieceLayers()
    {
        var rot = RandRange(0f, 360f);
        return
        [
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.MagicCircle,
                Duration = 0.52f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.55f,
                StartScale = Vector2.One * 0.95f,
                EndScale = Vector2.One * 1.95f,
                StartRotationDeg = rot,
                EndRotationDeg = rot + 95f,
                StartColor = Color.FromHtml("#80F5FF"),
                EndColor = Color.FromHtml("#E680FF"),
                PeakAlpha = 0.85f,
                ZOrder = 0,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.MagicCircle,
                Delay = 0.04f,
                Duration = 0.48f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.55f,
                StartScale = Vector2.One * 0.72f,
                EndScale = Vector2.One * 1.55f,
                StartRotationDeg = -rot,
                EndRotationDeg = -rot - 110f,
                StartColor = Color.FromHtml("#FFE885"),
                EndColor = Color.FromHtml("#6EC4FF"),
                PeakAlpha = 0.72f,
                ZOrder = 1,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SpaceShatter,
                Duration = 0.40f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.50f,
                StartScale = Vector2.One * 0.52f,
                EndScale = Vector2.One * 0.92f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#B8ECFF"),
                PeakAlpha = 0.80f,
                ZOrder = 2,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = 0.34f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.40f,
                StartScale = Vector2.One * 1.15f,
                EndScale = Vector2.One * 0.55f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#FFB5F5"),
                PeakAlpha = 0.92f,
                ZOrder = 5,
            },
        ];
    }

    private static string SelectBeamTexture(AlchemyStarsAttackVfxKind kind) => kind switch
    {
        AlchemyStarsAttackVfxKind.Fire => AlchemyStarsAttackVfxAssets.BeamJet,
        AlchemyStarsAttackVfxKind.Water => AlchemyStarsAttackVfxAssets.BeamHelix,
        AlchemyStarsAttackVfxKind.Thunder => AlchemyStarsAttackVfxAssets.BeamLightning,
        AlchemyStarsAttackVfxKind.Forest => AlchemyStarsAttackVfxAssets.BeamVine,
        AlchemyStarsAttackVfxKind.FireAndThunder => AlchemyStarsAttackVfxAssets.BeamLightning,
        _ => AlchemyStarsAttackVfxAssets.BeamHelix,
    };

    private static (Color Primary, Color Accent) GetPalette(AlchemyStarsAttackVfxKind kind) => kind switch
    {
        AlchemyStarsAttackVfxKind.Fire => (Color.FromHtml("#FF5A24"), Color.FromHtml("#FFE08A")),
        AlchemyStarsAttackVfxKind.Water => (Color.FromHtml("#269EFF"), Color.FromHtml("#C8F6FF")),
        AlchemyStarsAttackVfxKind.Thunder => (Color.FromHtml("#FFD438"), Color.FromHtml("#C2E4FF")),
        AlchemyStarsAttackVfxKind.Forest => (Color.FromHtml("#26E06E"), Color.FromHtml("#C8FFD8")),
        AlchemyStarsAttackVfxKind.FireAndThunder => (Color.FromHtml("#FF6E2E"), Color.FromHtml("#FFF07A")),
        AlchemyStarsAttackVfxKind.Prismatic => (Color.FromHtml("#7CEFFF"), Color.FromHtml("#FF9AF0")),
        _ => (Color.FromHtml("#80B4FF"), Color.FromHtml("#F0F6FF")),
    };

    private static NCreature? GetCreatureNode(Creature? creature)
    {
        if (creature == null)
            return null;

        return NCombatRoom.Instance?.GetCreatureNode(creature) ?? creature.GetCreatureNode();
    }

    private static Vector2 GetAttackerOrigin(Creature? attacker, Vector2 fallbackTarget)
    {
        var attackerNode = GetCreatureNode(attacker);
        if (attackerNode != null)
            return attackerNode.VfxSpawnPosition + new Vector2(58f, -16f);

        return fallbackTarget + new Vector2(-560f, -20f);
    }

    private static void TriggerShake(ShakeStrength strength, ShakeDuration duration)
    {
        var now = Time.GetTicksMsec();
        if (now >= _lastShakeMs && now - _lastShakeMs < ScreenShakeCooldownMs)
            return;

        _lastShakeMs = now;
        NGame.Instance?.ScreenShake(strength, duration);
    }

    private static bool TryAcquireCooldown(string key, ulong cooldownMs)
    {
        var now = Time.GetTicksMsec();
        if (ShowcaseCooldowns.Count > 64)
            ShowcaseCooldowns.Clear();

        if (ShowcaseCooldowns.TryGetValue(key, out var lastMs) &&
            now >= lastMs &&
            now - lastMs < cooldownMs)
        {
            return false;
        }

        ShowcaseCooldowns[key] = now;
        return true;
    }

    private static int RegisterTargetHit(ulong nodeId)
    {
        var now = Time.GetTicksMsec();
        if (TargetHitHistory.Count > 32)
            TargetHitHistory.Clear();

        var combo = 0;
        if (TargetHitHistory.TryGetValue(nodeId, out var prev) &&
            now >= prev.LastMs &&
            now - prev.LastMs <= MultiHitWindowMs)
        {
            combo = prev.Combo + 1;
        }

        TargetHitHistory[nodeId] = (now, combo);
        return combo;
    }

    /// <summary>
    /// 首击落在目标中心附近；短时间内连续多段命中时按黄金角错开落点，避免叠爆成纯白一团。
    /// </summary>
    private static Vector2 ComputeHitOffset(int comboIndex)
    {
        if (comboIndex <= 0)
            return new Vector2(RandRange(-12f, 12f), RandRange(-10f, 10f));

        var angle = comboIndex * GoldenAngleRad + RandRange(-0.25f, 0.25f);
        var radius = Mathf.Min(26f + (comboIndex % 4) * 10f, 54f);
        return new Vector2(
            Mathf.Cos(angle) * radius * 1.15f,
            Mathf.Sin(angle) * radius * 0.85f);
    }

    private static AttackVfxLayerSpec CloneWithAlphaScale(AttackVfxLayerSpec s, float alphaScale) => new()
    {
        TexturePath = s.TexturePath,
        Additive = s.Additive,
        Hframes = s.Hframes,
        Vframes = s.Vframes,
        FrameCount = s.FrameCount,
        FixedFrame = s.FixedFrame,
        Delay = s.Delay,
        Duration = s.Duration,
        FadeInRatio = s.FadeInRatio,
        FadeOutStartRatio = s.FadeOutStartRatio,
        StartOffset = s.StartOffset,
        EndOffset = s.EndOffset,
        StartScale = s.StartScale,
        EndScale = s.EndScale,
        StartRotationDeg = s.StartRotationDeg,
        EndRotationDeg = s.EndRotationDeg,
        FlipH = s.FlipH,
        FlipV = s.FlipV,
        StartColor = s.StartColor,
        EndColor = s.EndColor,
        PeakAlpha = s.PeakAlpha * alphaScale,
        ZOrder = s.ZOrder,
    };

    private static List<AttackVfxLayerSpec> BuildLayers(AlchemyStarsAttackVfxKind kind) => kind switch
    {
        AlchemyStarsAttackVfxKind.Fire => BuildFireLayers(),
        AlchemyStarsAttackVfxKind.Water => BuildWaterLayers(),
        AlchemyStarsAttackVfxKind.Thunder => BuildThunderLayers(),
        AlchemyStarsAttackVfxKind.Forest => BuildForestLayers(),
        AlchemyStarsAttackVfxKind.FireAndThunder => BuildFireAndThunderLayers(),
        AlchemyStarsAttackVfxKind.Prismatic => BuildPrismaticLayers(),
        _ => BuildNeutralLayers(),
    };

    private static List<AttackVfxLayerSpec> BuildFireLayers()
    {
        var slashAngle = RandSign() > 0f
            ? RandRange(-34f, -18f)
            : RandRange(18f, 34f);
        var slashDir = Vector2.FromAngle(Mathf.DegToRad(slashAngle));

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.GlowSoft,
                Duration = 0.20f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.32f,
                StartScale = Vector2.One * 0.24f,
                EndScale = Vector2.One * 0.44f,
                StartColor = Color.FromHtml("#FF9038"),
                EndColor = Color.FromHtml("#FF3C14"),
                PeakAlpha = 0.45f,
                ZOrder = -1,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RadialLines,
                Duration = 0.22f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.35f,
                StartScale = Vector2.One * 0.28f,
                EndScale = Vector2.One * 0.56f,
                StartRotationDeg = RandRange(0f, 360f),
                EndRotationDeg = RandRange(0f, 360f),
                StartColor = Color.FromHtml("#FFD07A"),
                EndColor = Color.FromHtml("#FF5124"),
                PeakAlpha = 0.54f,
                ZOrder = 0,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.FireBurstSheet,
                Additive = false,
                Hframes = 3,
                Vframes = 3,
                FrameCount = 9,
                Duration = 0.34f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.62f,
                StartOffset = new Vector2(0f, 8f),
                EndOffset = new Vector2(0f, -16f),
                StartScale = Vector2.One * 1.15f,
                EndScale = Vector2.One * 1.56f,
                FlipH = GD.Randf() > 0.5f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#FF9A52"),
                PeakAlpha = 0.94f,
                ZOrder = 1,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.FireSlash,
                Duration = 0.20f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.42f,
                StartOffset = -slashDir * 44f,
                EndOffset = slashDir * 56f,
                StartScale = new Vector2(0.75f, 0.80f),
                EndScale = new Vector2(1.48f, 0.42f),
                StartRotationDeg = slashAngle,
                EndRotationDeg = slashAngle,
                StartColor = Color.FromHtml("#FFE8A8"),
                EndColor = Color.FromHtml("#FF6426"),
                PeakAlpha = 0.82f,
                ZOrder = 2,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.StarFlash,
                Duration = 0.14f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.30f,
                StartScale = Vector2.One * 0.68f,
                EndScale = Vector2.One * 0.22f,
                StartRotationDeg = RandRange(-25f, 25f),
                EndRotationDeg = RandRange(20f, 55f),
                StartColor = Color.FromHtml("#FFF4C2"),
                EndColor = Color.FromHtml("#FF7B2E"),
                PeakAlpha = 0.68f,
                ZOrder = 3,
            },
        };

        // 填充：5 颗炽金橙余烬火星向斜上方与四周迸溅
        AddBasicSparkBurst(
            layers,
            count: 5,
            minDist: 56f,
            maxDist: 112f,
            startCol: Color.FromHtml("#FFF294"),
            endCol: Color.FromHtml("#FF4A1C"),
            drift: new Vector2(0f, -28f),
            zOrder: 4);

        return layers;
    }

    private static List<AttackVfxLayerSpec> BuildWaterLayers()
    {
        var slashAngle = RandSign() > 0f
            ? RandRange(-30f, -12f)
            : RandRange(12f, 30f);
        var splashRot = RandRange(-22f, 22f);
        var spearDir = Vector2.FromAngle(Mathf.DegToRad(slashAngle));

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.28f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.34f,
                StartScale = Vector2.One * 0.14f,
                EndScale = Vector2.One * 0.44f,
                StartColor = Color.FromHtml("#A6F0FF"),
                EndColor = Color.FromHtml("#1B8FFF"),
                PeakAlpha = 0.66f,
                ZOrder = 0,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.WaterBurstSheet,
                Additive = false,
                Hframes = 5,
                Vframes = 5,
                FrameCount = 22,
                Duration = 0.34f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.60f,
                StartScale = Vector2.One * 1.38f,
                EndScale = Vector2.One * 1.88f,
                FlipH = GD.Randf() > 0.5f,
                StartColor = Color.FromHtml("#78DBFF"),
                EndColor = Color.FromHtml("#2294FF"),
                PeakAlpha = 0.88f,
                ZOrder = 1,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.WaterSplashSheet,
                Additive = false,
                Hframes = 4,
                Vframes = 4,
                FrameCount = 16,
                Delay = 0.01f,
                Duration = 0.32f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.58f,
                StartScale = Vector2.One * 1.18f,
                EndScale = Vector2.One * 1.56f,
                StartRotationDeg = splashRot,
                EndRotationDeg = splashRot + RandRange(-10f, 10f),
                FlipH = GD.Randf() > 0.5f,
                StartColor = Color.FromHtml("#D8F8FF"),
                EndColor = Color.FromHtml("#3DBBFF"),
                PeakAlpha = 0.92f,
                ZOrder = 2,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.PierceSpearSheet,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = (int)(GD.Randi() % 4),
                Duration = 0.16f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.36f,
                StartOffset = -spearDir * 44f,
                EndOffset = spearDir * 42f,
                StartScale = new Vector2(0.82f, 0.52f),
                EndScale = new Vector2(1.22f, 0.32f),
                StartRotationDeg = slashAngle,
                EndRotationDeg = slashAngle,
                StartColor = Color.FromHtml("#E0FAFF"),
                EndColor = Color.FromHtml("#2AA8FF"),
                PeakAlpha = 0.68f,
                ZOrder = 3,
            },
        };

        // 填充：5 颗冰白→湛蓝高速飞散晶莹水珠
        AddBasicSparkBurst(
            layers,
            count: 5,
            minDist: 52f,
            maxDist: 108f,
            startCol: Color.FromHtml("#E0FAFF"),
            endCol: Color.FromHtml("#29A4FF"),
            drift: new Vector2(0f, 14f),
            zOrder: 4);

        return layers;
    }

    private static List<AttackVfxLayerSpec> BuildThunderLayers()
    {
        var boltTilt = RandRange(-10f, 10f);

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ThunderCrack,
                Duration = 0.24f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.42f,
                StartScale = Vector2.One * 0.62f,
                EndScale = Vector2.One * 1.00f,
                StartRotationDeg = RandRange(0f, 360f),
                EndRotationDeg = RandRange(0f, 360f),
                StartColor = Color.FromHtml("#FFF08A"),
                EndColor = Color.FromHtml("#84AEFF"),
                PeakAlpha = 0.60f,
                ZOrder = 0,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ThunderBoltSheet,
                Hframes = 5,
                Vframes = 2,
                FrameCount = 10,
                Duration = 0.28f,
                FadeInRatio = 0.04f,
                FadeOutStartRatio = 0.52f,
                StartOffset = new Vector2(0f, -86f),
                EndOffset = new Vector2(0f, -74f),
                StartScale = new Vector2(1.20f, 1.24f),
                EndScale = new Vector2(1.42f, 1.32f),
                StartRotationDeg = boltTilt,
                EndRotationDeg = boltTilt,
                FlipH = GD.Randf() > 0.5f,
                StartColor = Color.FromHtml("#FFF49E"),
                EndColor = Color.FromHtml("#7AC2FF"),
                PeakAlpha = 0.88f,
                ZOrder = 2,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ThunderArcSheet,
                Hframes = 6,
                Vframes = 4,
                FrameCount = 21,
                Delay = 0.01f,
                Duration = 0.30f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.58f,
                StartScale = Vector2.One * 1.42f,
                EndScale = Vector2.One * 1.82f,
                StartRotationDeg = RandRange(-25f, 25f),
                EndRotationDeg = RandRange(-25f, 25f),
                FlipH = GD.Randf() > 0.5f,
                StartColor = Color.FromHtml("#FFEF66"),
                EndColor = Color.FromHtml("#FFB824"),
                PeakAlpha = 0.88f,
                ZOrder = 3,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = 0.14f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.30f,
                StartScale = Vector2.One * 0.34f,
                EndScale = Vector2.One * 0.14f,
                StartRotationDeg = RandRange(-15f, 15f),
                EndRotationDeg = RandRange(-15f, 15f),
                StartColor = Color.FromHtml("#FFFDE0"),
                EndColor = Color.FromHtml("#FFE042"),
                PeakAlpha = 0.72f,
                ZOrder = 4,
            },
        };

        // 填充：5 颗高速炸射的金白电火花
        AddBasicSparkBurst(
            layers,
            count: 5,
            minDist: 64f,
            maxDist: 124f,
            startCol: Color.FromHtml("#FFFAD6"),
            endCol: Color.FromHtml("#FFCC2E"),
            drift: Vector2.Zero,
            zOrder: 5);

        return layers;
    }

    private static List<AttackVfxLayerSpec> BuildForestLayers()
    {
        var slashAngle = RandSign() > 0f
            ? RandRange(-32f, -14f)
            : RandRange(14f, 32f);
        var slashDir = Vector2.FromAngle(Mathf.DegToRad(slashAngle));
        var thornAngle = -slashAngle + RandRange(-14f, 14f);
        var thornDir = Vector2.FromAngle(Mathf.DegToRad(thornAngle));

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.26f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.14f,
                EndScale = Vector2.One * 0.42f,
                StartColor = Color.FromHtml("#98FFBA"),
                EndColor = Color.FromHtml("#1FD664"),
                PeakAlpha = 0.56f,
                ZOrder = 0,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ForestSlash,
                Duration = 0.22f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.42f,
                StartOffset = -slashDir * 48f,
                EndOffset = slashDir * 60f,
                StartScale = new Vector2(0.88f, 1.08f),
                EndScale = new Vector2(1.68f, 0.62f),
                StartRotationDeg = slashAngle,
                EndRotationDeg = slashAngle,
                StartColor = Color.FromHtml("#B8FFD0"),
                EndColor = Color.FromHtml("#2CE675"),
                PeakAlpha = 0.86f,
                ZOrder = 1,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ForestThorn,
                Additive = false,
                Delay = 0.01f,
                Duration = 0.24f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.45f,
                StartOffset = -thornDir * 38f,
                EndOffset = thornDir * 46f,
                StartScale = new Vector2(0.62f, 0.86f),
                EndScale = new Vector2(1.20f, 0.62f),
                StartRotationDeg = thornAngle,
                EndRotationDeg = thornAngle,
                StartColor = Color.FromHtml("#80FF98"),
                EndColor = Color.FromHtml("#1FC45B"),
                PeakAlpha = 0.78f,
                ZOrder = 2,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ForestLeaf,
                Additive = false,
                Duration = 0.30f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.52f,
                StartOffset = -slashDir * 36f,
                EndOffset = slashDir * 88f,
                StartScale = Vector2.One * 0.34f,
                EndScale = Vector2.One * 0.44f,
                StartRotationDeg = slashAngle + 180f,
                EndRotationDeg = slashAngle + 180f + RandRange(-16f, 16f),
                StartColor = Color.FromHtml("#7DFF8B"),
                EndColor = Color.FromHtml("#2AC45B"),
                PeakAlpha = 0.90f,
                ZOrder = 3,
            },
        };

        // 填充：6 片大小错落翠绿叶瓣旋转飘散
        const int petalCount = 6;
        for (var i = 0; i < petalCount; i++)
        {
            var angleRad = (Mathf.Tau / petalCount) * i + RandRange(-0.32f, 0.32f);
            var dist = RandRange(56f, 114f);
            var endPos = Vector2.FromAngle(angleRad) * dist + new Vector2(0f, RandRange(-12f, 20f));
            var startRot = RandRange(0f, 360f);
            var spin = RandRange(85f, 195f) * RandSign();

            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ForestPetalsSheet,
                Additive = false,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = (int)(GD.Randi() % 4),
                Delay = RandRange(0.01f, 0.04f),
                Duration = RandRange(0.28f, 0.40f),
                FadeInRatio = 0.10f,
                FadeOutStartRatio = 0.50f,
                StartOffset = Vector2.FromAngle(angleRad) * 12f,
                EndOffset = endPos,
                StartScale = Vector2.One * RandRange(0.22f, 0.36f),
                EndScale = Vector2.One * RandRange(0.14f, 0.24f),
                StartRotationDeg = startRot,
                EndRotationDeg = startRot + spin,
                StartColor = Color.FromHtml("#8BFF94"),
                EndColor = Color.FromHtml("#24BF5B"),
                PeakAlpha = 0.88f,
                ZOrder = 4,
            });
        }

        // 填充：3 颗翠绿荧光微光点
        AddBasicSparkBurst(
            layers,
            count: 3,
            minDist: 48f,
            maxDist: 96f,
            startCol: Color.FromHtml("#C8FFD8"),
            endCol: Color.FromHtml("#2EE874"),
            drift: new Vector2(0f, -18f),
            zOrder: 5);

        return layers;
    }

    private static List<AttackVfxLayerSpec> BuildFireAndThunderLayers()
    {
        var boltTilt = RandRange(-12f, 12f);

        return
        [
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.FireBurstSheet,
                Additive = false,
                Hframes = 3,
                Vframes = 3,
                FrameCount = 9,
                Duration = 0.34f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.62f,
                StartScale = Vector2.One * 1.12f,
                EndScale = Vector2.One * 1.55f,
                FlipH = GD.Randf() > 0.5f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#FF9042"),
                PeakAlpha = 0.92f,
                ZOrder = 1,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ThunderBoltSheet,
                Hframes = 5,
                Vframes = 2,
                FrameCount = 10,
                Duration = 0.28f,
                FadeInRatio = 0.04f,
                FadeOutStartRatio = 0.52f,
                StartOffset = new Vector2(0f, -86f),
                EndOffset = new Vector2(0f, -74f),
                StartScale = new Vector2(1.15f, 1.22f),
                EndScale = new Vector2(1.38f, 1.30f),
                StartRotationDeg = boltTilt,
                EndRotationDeg = boltTilt,
                StartColor = Color.FromHtml("#FFF294"),
                EndColor = Color.FromHtml("#FF9F38"),
                PeakAlpha = 0.84f,
                ZOrder = 2,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ThunderArcSheet,
                Hframes = 6,
                Vframes = 4,
                FrameCount = 21,
                Delay = 0.01f,
                Duration = 0.32f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.58f,
                StartScale = Vector2.One * 1.48f,
                EndScale = Vector2.One * 1.90f,
                StartColor = Color.FromHtml("#FFEC5C"),
                EndColor = Color.FromHtml("#FF6730"),
                PeakAlpha = 0.82f,
                ZOrder = 3,
            },
        ];
    }

    private static List<AttackVfxLayerSpec> BuildPrismaticLayers()
    {
        var circleStartRot = RandRange(0f, 360f);

        return
        [
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.MagicCircle,
                Duration = 0.42f,
                FadeInRatio = 0.10f,
                FadeOutStartRatio = 0.52f,
                StartScale = Vector2.One * 0.55f,
                EndScale = Vector2.One * 1.22f,
                StartRotationDeg = circleStartRot,
                EndRotationDeg = circleStartRot + 70f,
                StartColor = Color.FromHtml("#80F2FF"),
                EndColor = Color.FromHtml("#DB80FF"),
                PeakAlpha = 0.72f,
                ZOrder = 0,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ShockRing,
                Duration = 0.32f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.38f,
                StartScale = Vector2.One * 0.42f,
                EndScale = Vector2.One * 1.95f,
                StartColor = Color.FromHtml("#6CF5FF"),
                EndColor = Color.FromHtml("#5AAEFF"),
                PeakAlpha = 0.64f,
                ZOrder = 1,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ShockRing,
                Delay = 0.05f,
                Duration = 0.34f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.40f,
                StartScale = Vector2.One * 0.45f,
                EndScale = Vector2.One * 2.25f,
                StartColor = Color.FromHtml("#FFE57A"),
                EndColor = Color.FromHtml("#FF73E0"),
                PeakAlpha = 0.58f,
                ZOrder = 2,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CoreFlare,
                Duration = 0.24f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 1.45f,
                EndScale = Vector2.One * 0.60f,
                StartRotationDeg = 0f,
                EndRotationDeg = 42f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#B3EEFF"),
                PeakAlpha = 0.72f,
                ZOrder = 3,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.StarFlash,
                Duration = 0.22f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.82f,
                EndScale = Vector2.One * 0.32f,
                StartRotationDeg = 20f,
                EndRotationDeg = -36f,
                StartColor = Color.FromHtml("#FFF4CC"),
                EndColor = Color.FromHtml("#FF8CE8"),
                PeakAlpha = 0.68f,
                ZOrder = 4,
            },
        ];
    }

    private static List<AttackVfxLayerSpec> BuildNeutralLayers()
    {
        var slashAngle = RandSign() > 0f
            ? RandRange(-34f, -16f)
            : RandRange(16f, 34f);
        var slashDir = Vector2.FromAngle(Mathf.DegToRad(slashAngle));

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SmokeBurstSheet,
                Additive = false,
                Hframes = 3,
                Vframes = 3,
                FrameCount = 8,
                Delay = 0.01f,
                Duration = 0.30f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.48f,
                StartScale = Vector2.One * 0.90f,
                EndScale = Vector2.One * 1.28f,
                FlipH = GD.Randf() > 0.5f,
                StartColor = Color.FromHtml("#E6ECFF"),
                EndColor = Color.FromHtml("#8F9EBD"),
                PeakAlpha = 0.48f,
                ZOrder = 0,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.PierceSpearSheet,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = (int)(GD.Randi() % 4),
                Duration = 0.17f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.38f,
                StartOffset = -slashDir * 52f,
                EndOffset = slashDir * 48f,
                StartScale = new Vector2(0.88f, 0.54f),
                EndScale = new Vector2(1.32f, 0.34f),
                StartRotationDeg = slashAngle,
                EndRotationDeg = slashAngle,
                StartColor = Color.FromHtml("#F5F9FF"),
                EndColor = Color.FromHtml("#8CBEFF"),
                PeakAlpha = 0.72f,
                ZOrder = 1,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.NeutralSlash,
                Duration = 0.18f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.42f,
                StartOffset = -slashDir * 48f,
                EndOffset = slashDir * 56f,
                StartScale = new Vector2(0.82f, 0.78f),
                EndScale = new Vector2(1.55f, 0.42f),
                StartRotationDeg = slashAngle,
                EndRotationDeg = slashAngle,
                StartColor = Color.FromHtml("#EEF5FF"),
                EndColor = Color.FromHtml("#7DB0FF"),
                PeakAlpha = 0.85f,
                ZOrder = 2,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CoreFlare,
                Duration = 0.16f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.34f,
                StartScale = Vector2.One * 1.15f,
                EndScale = Vector2.One * 0.42f,
                StartRotationDeg = RandRange(-20f, 20f),
                EndRotationDeg = RandRange(15f, 45f),
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#A8CCFF"),
                PeakAlpha = 0.68f,
                ZOrder = 3,
            },
        };

        AddBasicSparkBurst(
            layers,
            count: 4,
            minDist: 48f,
            maxDist: 96f,
            startCol: Colors.White,
            endCol: Color.FromHtml("#98C4FF"),
            drift: Vector2.Zero,
            zOrder: 4);

        return layers;
    }

    private static void AddBasicSparkBurst(
        List<AttackVfxLayerSpec> layers,
        int count,
        float minDist,
        float maxDist,
        Color startCol,
        Color endCol,
        Vector2 drift,
        int zOrder)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (Mathf.Tau / count) * i + RandRange(-0.35f, 0.35f);
            var dist = RandRange(minDist, maxDist);
            var dir = Vector2.FromAngle(angle);
            var sc = RandRange(0.24f, 0.40f);
            var rot = RandRange(0f, 360f);

            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SparkDotsSheet,
                Additive = true,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = (int)(GD.Randi() % 4),
                Delay = RandRange(0.0f, 0.03f),
                Duration = RandRange(0.24f, 0.36f),
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.42f,
                StartOffset = dir * RandRange(8f, 18f),
                EndOffset = dir * dist + drift,
                StartScale = Vector2.One * sc,
                EndScale = Vector2.One * (sc * 0.35f),
                StartRotationDeg = rot,
                EndRotationDeg = rot + RandRange(-90f, 90f),
                StartColor = startCol,
                EndColor = endCol,
                PeakAlpha = 0.84f,
                ZOrder = zOrder,
            });
        }
    }

    private static float RandRange(float min, float max) => (float)GD.RandRange(min, max);

    private static float RandSign() => GD.Randf() > 0.5f ? 1f : -1f;
}
