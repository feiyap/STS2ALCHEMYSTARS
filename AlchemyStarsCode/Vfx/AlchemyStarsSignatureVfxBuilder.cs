using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace AlchemyStars.Vfx;

/// <summary>
/// 26 张招牌卡（8 先古 + 17 稀有 + 樱华刹那·绯）独一无二的专属大招与命中视觉编排。
/// 彻底打破“弧形刀光 + 直线激光”双模板，按角色人设拆分为 10 种截然不同的视觉形态：
/// 1) 动态锯齿分支真落雷  2) 天降弹幕/陨石/武器雨  3) 破土冰锥/荆棘/熔岩喷涌
/// 4) 准星连点狙杀/P5R星爆 5) 2.5D透视法阵+巨翼/祥云  6) 螺旋漩涡/水龙卷
/// 7) 铁链交叉束缚崩断    8) 偶像舞台聚光灯+音浪    9) 维度直切停顿碎裂/巨龙平行爪痕
/// 10) 仅绯、克保留本命刀光，启明莱因哈特保留本命贯穿主炮。
/// </summary>
internal static class AlchemyStarsSignatureVfxBuilder
{
    private static int _perPlayHitStep;

    public static void ResetPerPlayCombo() => _perPlayHitStep = 0;

    /// <summary>
    /// 播放招牌卡专属的群体/舞台级大招演出（每张卡每次打出仅播一次）。
    /// </summary>
    public static bool TrySpawnSignatureAoeSweep(
        SignatureVfxId id,
        Control container,
        Vector2 attackerPos,
        IReadOnlyList<NCreature> enemyNodes,
        Vector2 center)
    {
        if (id == SignatureVfxId.None || enemyNodes.Count == 0)
            return false;

        var leftX = enemyNodes[0].VfxSpawnPosition.X - 180f;
        var rightX = enemyNodes[^1].VfxSpawnPosition.X + 200f;
        var spanW = Mathf.Max(320f, rightX - leftX);

        switch (id)
        {
            // ==================== 1. 真·锯齿分支落雷 & 跳电电弧 ====================

            case SignatureVfxId.OldSealRequiem:
            {
                // 寂静猎兵·镇魂座：2.5D 旋转齿轮圣雷阵 + 全敌阵 5 道金紫巨型天降审判锯齿落雷
                var domain = new AlchemyStarsRitualDomainVfxNode();
                domain.Configure(
                    center,
                    AlchemyStarsAttackVfxAssets.MagicGearCircle,
                    AlchemyStarsAttackVfxAssets.RuneStarCircle,
                    Color.FromHtml("#FFD84D"),
                    Color.FromHtml("#D8B8FF"),
                    radiusPx: 265f,
                    duration: 0.68f);
                container.AddChildSafely(domain);

                var bolts = new AlchemyStarsLightningBoltVfxNode();
                for (var i = 0; i < enemyNodes.Count; i++)
                {
                    var pos = enemyNodes[i].VfxSpawnPosition;
                    bolts.AddSkyStrike(pos, Color.FromHtml("#FFD840"), Colors.White, delay: i * 0.055f, duration: 0.56f, width: 26f);
                    bolts.AddSkyStrike(pos + new Vector2(RandRange(-45f, 45f), 0f), Color.FromHtml("#C888FF"), Color.FromHtml("#FFF7CC"), delay: 0.08f + i * 0.055f, duration: 0.48f, width: 16f);
                }
                if (enemyNodes.Count == 1)
                {
                    var p = enemyNodes[0].VfxSpawnPosition;
                    bolts.AddSkyStrike(p + new Vector2(-95f, 12f), Color.FromHtml("#C888FF"), Colors.White, delay: 0.06f, duration: 0.50f, width: 18f);
                    bolts.AddSkyStrike(p + new Vector2(95f, -8f), Color.FromHtml("#FFD840"), Colors.White, delay: 0.12f, duration: 0.52f, width: 20f);
                }
                container.AddChildSafely(bolts);
                return true;
            }

            case SignatureVfxId.Eve:
            {
                // 半生黯星·伊芙：粉红×电黄狂暴失控分叉锯齿跳电电弧（在空裔与全敌间狂暴弹跳 + 随机天雷补劈）
                var bolts = new AlchemyStarsLightningBoltVfxNode();
                var prev = attackerPos;
                for (var i = 0; i < enemyNodes.Count; i++)
                {
                    var next = enemyNodes[i].VfxSpawnPosition;
                    bolts.AddChainArc(prev, next, Color.FromHtml("#FF54A4"), Color.FromHtml("#FFF699"), delay: i * 0.045f, duration: 0.52f, width: 20f);
                    bolts.AddChainArc(prev + new Vector2(0f, -24f), next + new Vector2(0f, 18f), Color.FromHtml("#FFE84D"), Colors.White, delay: 0.03f + i * 0.045f, duration: 0.46f, width: 13f);
                    prev = next;
                }
                // 失控电弧回跳与落雷
                for (var k = 0; k < 2; k++)
                {
                    var target = enemyNodes[k % enemyNodes.Count].VfxSpawnPosition + new Vector2(RandRange(-60f, 60f), 0f);
                    bolts.AddSkyStrike(target, Color.FromHtml("#FF4E98"), Color.FromHtml("#FFF6A8"), delay: 0.10f + k * 0.07f, duration: 0.48f, width: 19f);
                }
                container.AddChildSafely(bolts);
                return true;
            }

            case SignatureVfxId.Schwartz:
            {
                // 主宰之阳·索尔拉德：白夜城主黄金审判 — 2.5D 白金齿轮圣阵 + 巨型天使圣翼展开 + 粗大黄金天降圣雷劈落
                var domain = new AlchemyStarsRitualDomainVfxNode();
                domain.Configure(
                    center,
                    AlchemyStarsAttackVfxAssets.MagicGearCircle,
                    AlchemyStarsAttackVfxAssets.MagicPentagram,
                    Color.FromHtml("#FFD84D"),
                    Color.FromHtml("#FFFDF0"),
                    radiusPx: 255f,
                    duration: 0.72f,
                    wingTexPath: AlchemyStarsAttackVfxAssets.AngelWing,
                    wingScale: 1.38f);
                container.AddChildSafely(domain);

                var bolts = new AlchemyStarsLightningBoltVfxNode();
                bolts.AddSkyStrike(center, Color.FromHtml("#FFCE2E"), Colors.White, delay: 0.06f, duration: 0.60f, width: 32f, skyHeight: 660f);
                for (var i = 0; i < enemyNodes.Count; i++)
                {
                    bolts.AddSkyStrike(enemyNodes[i].VfxSpawnPosition, Color.FromHtml("#FFE875"), Colors.White, delay: 0.10f + i * 0.05f, duration: 0.52f, width: 20f);
                }
                container.AddChildSafely(bolts);
                return true;
            }

            // ==================== 2. 天降弹幕 / 陨火轰炸 / 星矢齐射 / 冰晶雪暴 ====================

            case SignatureVfxId.OldSealFrost:
            {
                // 寂静猎兵·焚霜座：5 颗巨型炽焰陨石火球从高空错峰轰砸敌阵 + 砸地裂坑 + 碎石飞溅 + 爆燃火焰
                var barrage = new AlchemyStarsSkyBarrageVfxNode();
                var count = Math.Max(5, enemyNodes.Count + 2);
                for (var i = 0; i < count; i++)
                {
                    var anchor = enemyNodes[i % enemyNodes.Count].VfxSpawnPosition;
                    var offset = i < enemyNodes.Count ? Vector2.Zero : new Vector2(RandRange(-110f, 110f), RandRange(-22f, 24f));
                    barrage.AddProjectile(
                        anchor + offset,
                        AlchemyStarsAttackVfxAssets.FireballComet,
                        Color.FromHtml("#FFE49E"),
                        Color.FromHtml("#FF4A1C"),
                        Color.FromHtml("#FF3C14"),
                        Color.FromHtml("#FFE484"),
                        delay: i * 0.065f,
                        fallDuration: 0.21f,
                        angleDeg: RandRange(-76f, -58f),
                        startDistance: 610f,
                        projectileScale: i == 0 ? 1.25f : RandRange(0.92f, 1.15f),
                        additiveProjectile: true,
                        spinProjectile: false,
                        boomSheetPath: i % 2 == 0 ? AlchemyStarsAttackVfxAssets.FireworkSheet : AlchemyStarsAttackVfxAssets.SmokeBoomSheet,
                        boomHframes: i % 2 == 0 ? 4 : 3,
                        boomVframes: 2,
                        debrisSheet2x2Path: AlchemyStarsAttackVfxAssets.RockShardsSheet,
                        showCrater: true);
                }
                container.AddChildSafely(barrage);
                return true;
            }

            case SignatureVfxId.ViceEmptyPupil:
            {
                // 薇丝·空瞳：6 发高速冰蓝星矢箭雨错峰斜射敌阵 + 冰晶碎块连环炸裂
                var barrage = new AlchemyStarsSkyBarrageVfxNode();
                var shots = Math.Max(6, enemyNodes.Count * 2);
                for (var i = 0; i < shots; i++)
                {
                    var anchor = enemyNodes[i % enemyNodes.Count].VfxSpawnPosition;
                    var jitter = new Vector2(RandRange(-48f, 48f), RandRange(-26f, 22f));
                    barrage.AddProjectile(
                        anchor + jitter,
                        AlchemyStarsAttackVfxAssets.PierceSpearSheet,
                        Color.FromHtml("#E6FCFF"),
                        Color.FromHtml("#2EA8FF"),
                        Color.FromHtml("#2296FF"),
                        Color.FromHtml("#CCF8FF"),
                        delay: i * 0.048f,
                        fallDuration: 0.17f,
                        angleDeg: RandRange(-158f, -138f), // 从左上方空裔方向斜射而下
                        startDistance: 640f,
                        projectileScale: RandRange(0.76f, 0.96f),
                        hframes: 2,
                        vframes: 2,
                        fixedFrame: i % 4,
                        additiveProjectile: true,
                        spinProjectile: false,
                        boomSheetPath: null,
                        debrisSheet2x2Path: AlchemyStarsAttackVfxAssets.CrystalShardsSheet,
                        showCrater: false);
                }
                container.AddChildSafely(barrage);
                return true;
            }

            case SignatureVfxId.Tiare:
            {
                // 傲雪白狐·提亚拉：5 枚高清旋转冰晶雪花轮从高空飘落砸击 + 寒冰碎晶与雪羽飞散
                var barrage = new AlchemyStarsSkyBarrageVfxNode();
                var count = Math.Max(5, enemyNodes.Count + 2);
                for (var i = 0; i < count; i++)
                {
                    var anchor = enemyNodes[i % enemyNodes.Count].VfxSpawnPosition;
                    var off = i < enemyNodes.Count ? Vector2.Zero : new Vector2(RandRange(-95f, 95f), RandRange(-24f, 20f));
                    barrage.AddProjectile(
                        anchor + off,
                        AlchemyStarsAttackVfxAssets.SnowCrystal,
                        Color.FromHtml("#F0FCFF"),
                        Color.FromHtml("#7CD8FF"),
                        Color.FromHtml("#5CCBFF"),
                        Color.FromHtml("#FFF7C8"),
                        delay: i * 0.06f,
                        fallDuration: 0.24f,
                        angleDeg: RandRange(-82f, -64f),
                        startDistance: 560f,
                        projectileScale: RandRange(0.32f, 0.44f),
                        additiveProjectile: true,
                        spinProjectile: true,
                        boomSheetPath: null,
                        debrisSheet2x2Path: AlchemyStarsAttackVfxAssets.CrystalShardsSheet,
                        showCrater: false);
                }
                container.AddChildSafely(barrage);

                // 追加白雪绒羽漫天飘散
                var layers = new List<AttackVfxLayerSpec>();
                AddBurstParticles(layers, AlchemyStarsAttackVfxAssets.FeatherSheet, additive: false, count: 10,
                    minDist: 95f, maxDist: 235f, minScale: 0.30f, maxScale: 0.50f,
                    startCol: Colors.White, endCol: Color.FromHtml("#BEE8FF"),
                    durationMin: 0.46f, durationMax: 0.64f, windDrift: new Vector2(45f, -30f), zOrder: 6);
                SpawnLayered(container, center, "AlchemyStarsVfx_TiareFeathers", layers);
                return true;
            }

            // ==================== 3. 破土突刺 / 荆棘绞杀 / 冰锥阵 / 熔岩喷泉 ====================

            case SignatureVfxId.OldSealGuard:
            {
                // 寂静猎兵·戒卫座：7 根极寒多棱面巨型冰锥破土穿刺 + 高清八角雪花爆发 + 满屏冰晶飞溅
                var eruption = new AlchemyStarsGroundEruptionVfxNode();
                eruption.Configure(
                    center,
                    GroundEruptionStyle.IceSpikes,
                    primaryCol: Color.FromHtml("#2BA8FF"),
                    accentCol: Color.FromHtml("#E6FCFF"),
                    shadowCol: Color.FromHtml("#0D3B7A"),
                    spikeCount: 7,
                    spreadWidth: Mathf.Clamp(spanW * 0.72f, 240f, 440f),
                    maxHeight: 275f,
                    duration: 0.68f);
                container.AddChildSafely(eruption);

                SpawnLayered(container, center, "AlchemyStarsVfx_OldSealGuardSnow",
                [
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.SnowCrystal,
                        Delay = 0.08f,
                        Duration = 0.52f,
                        FadeInRatio = 0.08f,
                        FadeOutStartRatio = 0.52f,
                        StartScale = Vector2.One * 0.28f,
                        EndScale = Vector2.One * 0.76f,
                        StartRotationDeg = 0f,
                        EndRotationDeg = 65f,
                        StartColor = Color.FromHtml("#EEFCFF"),
                        EndColor = Color.FromHtml("#33A8FF"),
                        PeakAlpha = 0.86f,
                        ZOrder = 5,
                    },
                ]);
                return true;
            }

            case SignatureVfxId.Paloma:
            {
                // 芒刺纹徽·普律玛：7 根暗紫×翠绿弯曲带倒刺荆棘破土穿刺绞杀 + 灵蝶/落叶纷飞
                var eruption = new AlchemyStarsGroundEruptionVfxNode();
                eruption.Configure(
                    center,
                    GroundEruptionStyle.Thorns,
                    primaryCol: Color.FromHtml("#20D470"),
                    accentCol: Color.FromHtml("#C872FF"),
                    shadowCol: Color.FromHtml("#1B2E26"),
                    spikeCount: 7,
                    spreadWidth: Mathf.Clamp(spanW * 0.76f, 250f, 460f),
                    maxHeight: 285f,
                    duration: 0.68f);
                container.AddChildSafely(eruption);

                // 追加暗紫蝴蝶双翼飞舞点缀
                var layers = new List<AttackVfxLayerSpec>();
                for (var i = 0; i < 6; i++)
                {
                    var ang = (Mathf.Tau / 6f) * i + RandRange(-0.25f, 0.25f);
                    var dir = Vector2.FromAngle(ang);
                    layers.Add(new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.ButterflyWing,
                        Additive = true,
                        Delay = RandRange(0.04f, 0.14f),
                        Duration = RandRange(0.46f, 0.62f),
                        FadeInRatio = 0.10f,
                        FadeOutStartRatio = 0.52f,
                        StartOffset = dir * 24f,
                        EndOffset = dir * RandRange(130f, 225f) + new Vector2(0f, -45f),
                        StartScale = Vector2.One * 0.36f,
                        EndScale = Vector2.One * 0.52f,
                        StartRotationDeg = RandRange(-30f, 30f),
                        EndRotationDeg = RandRange(-60f, 60f),
                        FlipH = i % 2 == 1,
                        StartColor = Color.FromHtml("#E2A4FF"),
                        EndColor = Color.FromHtml("#36E888"),
                        PeakAlpha = 0.90f,
                        ZOrder = 6,
                    });
                }
                SpawnLayered(container, center, "AlchemyStarsVfx_PalomaButterflies", layers);
                return true;
            }

            case SignatureVfxId.Sinsa:
            {
                // 红油魁首·醒山：重拳砸地引爆焦土图腾 + 巨型熔岩喷泉破土冲天 + 炽热碎石乱飞 + 卡通爆烟
                var eruption = new AlchemyStarsGroundEruptionVfxNode();
                eruption.Configure(
                    center,
                    GroundEruptionStyle.MagmaGeyser,
                    primaryCol: Color.FromHtml("#FF4A1A"),
                    accentCol: Color.FromHtml("#FFE07A"),
                    shadowCol: Color.FromHtml("#8C190A"),
                    spikeCount: 6,
                    spreadWidth: Mathf.Clamp(spanW * 0.68f, 240f, 400f),
                    maxHeight: 280f,
                    duration: 0.68f);
                container.AddChildSafely(eruption);

                SpawnLayered(container, center, "AlchemyStarsVfx_SinsaCrater",
                [
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.ImpactCrater,
                        Additive = false,
                        Duration = 0.54f,
                        FadeInRatio = 0.05f,
                        FadeOutStartRatio = 0.58f,
                        StartOffset = new Vector2(0f, 34f),
                        EndOffset = new Vector2(0f, 34f),
                        StartScale = new Vector2(0.55f, 0.28f),
                        EndScale = new Vector2(1.42f, 0.72f),
                        StartColor = Color.FromHtml("#FFB86C"),
                        EndColor = Color.FromHtml("#FF441A"),
                        PeakAlpha = 0.92f,
                        ZOrder = 1,
                    },
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.RadialLines,
                        Duration = 0.34f,
                        FadeInRatio = 0.05f,
                        FadeOutStartRatio = 0.36f,
                        StartScale = Vector2.One * 0.85f,
                        EndScale = Vector2.One * 1.95f,
                        StartColor = Color.FromHtml("#FFE88A"),
                        EndColor = Color.FromHtml("#FF4A1A"),
                        PeakAlpha = 0.78f,
                        ZOrder = 5,
                    },
                ]);
                return true;
            }

            // ==================== 4. 精准科技瞄准连点爆破 ====================

            case SignatureVfxId.Fleur:
            {
                // 蓝颜祸水·弗劳尔：512px 科技雷达扫描瞄准环 + 4 点高压水压精准点射连爆
                var lockBurst = new AlchemyStarsMultiLockBurstVfxNode();
                var count = Math.Max(4, enemyNodes.Count + 2);
                for (var i = 0; i < count; i++)
                {
                    var anchor = enemyNodes[i % enemyNodes.Count].VfxSpawnPosition;
                    var off = i < enemyNodes.Count ? Vector2.Zero : new Vector2(RandRange(-65f, 65f), RandRange(-38f, 28f));
                    lockBurst.AddShot(
                        anchor + off,
                        Color.FromHtml("#2EC4FF"),
                        Color.FromHtml("#E6FCFF"),
                        delay: i * 0.075f,
                        useTechRadar: true,
                        p5StarBurst: false,
                        showSmoke: false,
                        lockDuration: 0.12f);
                }
                container.AddChildSafely(lockBurst);
                return true;
            }

            // ==================== 5. 2.5D 透视法阵召唤 & 国风祥云莲花 ====================

            case SignatureVfxId.LiTianXian:
            {
                // 演天志异·李天闲：2.5D 巨型青金齿轮八卦法阵展开旋转 + 国风立体祥云与青白莲花瓣腾空
                var domain = new AlchemyStarsRitualDomainVfxNode();
                domain.Configure(
                    center,
                    AlchemyStarsAttackVfxAssets.MagicGearCircle,
                    AlchemyStarsAttackVfxAssets.RuneStarCircle,
                    Color.FromHtml("#26E096"),
                    Color.FromHtml("#FFF3B0"),
                    radiusPx: 260f,
                    duration: 0.72f,
                    risingTexPath: AlchemyStarsAttackVfxAssets.CloudPlume,
                    risingCount: 8,
                    additiveRising: true);
                container.AddChildSafely(domain);

                // 追加青白莲花瓣盘旋飘散
                var layers = new List<AttackVfxLayerSpec>();
                for (var i = 0; i < 8; i++)
                {
                    var ang = (Mathf.Tau / 8f) * i;
                    var dir = Vector2.FromAngle(ang);
                    layers.Add(new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.LotusPetal,
                        Additive = true,
                        Delay = 0.06f + i * 0.025f,
                        Duration = 0.56f,
                        FadeInRatio = 0.10f,
                        FadeOutStartRatio = 0.52f,
                        StartOffset = dir * 28f,
                        EndOffset = dir * RandRange(145f, 240f) + new Vector2(0f, -40f),
                        StartScale = Vector2.One * 0.34f,
                        EndScale = Vector2.One * 0.56f,
                        StartRotationDeg = Mathf.RadToDeg(ang),
                        EndRotationDeg = Mathf.RadToDeg(ang) + 95f,
                        StartColor = Color.FromHtml("#D8FFF0"),
                        EndColor = Color.FromHtml("#32E698"),
                        PeakAlpha = 0.92f,
                        ZOrder = 6,
                    });
                }
                SpawnLayered(container, center, "AlchemyStarsVfx_LiTianXianLotus", layers);
                return true;
            }

            // ==================== 6. 螺旋漩涡 & 铁链束缚 ====================

            case SignatureVfxId.Sheol:
            {
                // 贪婪之蛇·涉：4 条幽紫发光铁链从四角高速射出交叉锁死崩碎 + 幽暗深水星云漩涡吞噬
                var chains = new AlchemyStarsChainBindVfxNode();
                chains.Configure(
                    center,
                    tintCol: Color.FromHtml("#C8B8FF"),
                    glowCol: Color.FromHtml("#6E4CFF"),
                    chainCount: 4,
                    span: Mathf.Clamp(spanW * 1.05f, 420f, 640f),
                    duration: 0.68f);
                container.AddChildSafely(chains);

                var vortex = new AlchemyStarsVortexSwirlVfxNode();
                vortex.Configure(
                    center,
                    primaryCol: Color.FromHtml("#5E48FF"),
                    accentCol: Color.FromHtml("#7CF0FF"),
                    orbitalTexPath: AlchemyStarsAttackVfxAssets.BubbleGlass,
                    secondaryOrbitalTexPath: AlchemyStarsAttackVfxAssets.CrystalShardsSheet,
                    orbitalCount: 12,
                    startRadius: 230f,
                    duration: 0.66f,
                    additiveOrbitals: true,
                    explodeAtEnd: true);
                container.AddChildSafely(vortex);
                return true;
            }

            case SignatureVfxId.Connolly:
            {
                // 水形之音·克娜莉：深海气泡星云水龙卷 — 16 枚虹彩玻璃气泡与高音谱号音符沿螺旋急卷入中心再爆开海潮
                var vortex = new AlchemyStarsVortexSwirlVfxNode();
                vortex.Configure(
                    center,
                    primaryCol: Color.FromHtml("#1E96FF"),
                    accentCol: Color.FromHtml("#A8F6FF"),
                    orbitalTexPath: AlchemyStarsAttackVfxAssets.BubbleRainbow,
                    secondaryOrbitalTexPath: AlchemyStarsAttackVfxAssets.TrebleClef,
                    orbitalCount: 16,
                    startRadius: 265f,
                    duration: 0.72f,
                    additiveOrbitals: false,
                    explodeAtEnd: true);
                container.AddChildSafely(vortex);
                return true;
            }

            case SignatureVfxId.QingTong:
            {
                // 烈日幽蓝·青瞳：国风清冽莲花祥云水涡回旋 + 高清冰花绽放
                var vortex = new AlchemyStarsVortexSwirlVfxNode();
                vortex.Configure(
                    center,
                    primaryCol: Color.FromHtml("#1CB8FF"),
                    accentCol: Color.FromHtml("#E0FCFF"),
                    orbitalTexPath: AlchemyStarsAttackVfxAssets.LotusPetal,
                    secondaryOrbitalTexPath: AlchemyStarsAttackVfxAssets.CloudPlume,
                    orbitalCount: 14,
                    startRadius: 245f,
                    duration: 0.68f,
                    additiveOrbitals: true,
                    explodeAtEnd: true);
                container.AddChildSafely(vortex);
                return true;
            }

            // ==================== 7. 偶像舞台聚光灯 & 音浪共振 ====================

            case SignatureVfxId.Goldie:
            {
                // 强运天星·歌尔蒂：3 道彩色摇摆舞台聚光灯 + 3 圈霓虹音浪波纹 + 舞台烟花 + 粉红霓虹爱心与高音谱号漫天飞舞
                var stage = new AlchemyStarsStageConcertVfxNode();
                stage.Configure(center, spanWidth: Mathf.Clamp(spanW, 440f, 640f), duration: 0.76f);
                container.AddChildSafely(stage);
                return true;
            }

            // ==================== 8. 维度直切（停顿崩裂）& Z 字瞬闪 ====================

            case SignatureVfxId.ReinhardtRebel:
            {
                // 反叛灼燃·莱因哈特：火雷双色维度直切停顿崩裂（2 道横跨敌阵直切缝 → 蓄力定格 → 沿切线瞬间爆裂 + 天雷补劈）
                var dimCut = new AlchemyStarsDimensionCutVfxNode();
                var cutLen = Mathf.Clamp(spanW * 1.15f, 460f, 720f);
                dimCut.AddStraightCut(center + new Vector2(0f, -18f), cutLen, -14f, Color.FromHtml("#FF5620"), Colors.White, delay: 0f, holdDuration: 0.16f, totalDuration: 0.60f, width: 30f);
                dimCut.AddStraightCut(center + new Vector2(0f, 18f), cutLen * 0.92f, 16f, Color.FromHtml("#FFE652"), Colors.White, delay: 0.06f, holdDuration: 0.15f, totalDuration: 0.60f, width: 26f);
                container.AddChildSafely(dimCut);

                var bolts = new AlchemyStarsLightningBoltVfxNode();
                bolts.AddSkyStrike(center, Color.FromHtml("#FF8C24"), Color.FromHtml("#FFF8B0"), delay: 0.18f, duration: 0.48f, width: 24f);
                container.AddChildSafely(bolts);
                return true;
            }

            case SignatureVfxId.Rektone:
            {
                // 钧雷灼刃·雷文顿：超高速 Z 字 3 段猩红×电黄折线电切（瞬闪停顿崩裂）+ 跳跃电弧
                var dimCut = new AlchemyStarsDimensionCutVfxNode();
                var p1 = center + new Vector2(-210f, -110f);
                var p2 = center + new Vector2(195f, -55f);
                var p3 = center + new Vector2(-185f, 75f);
                var p4 = center + new Vector2(215f, 115f);
                dimCut.AddSegmentCut(p1, p2, Color.FromHtml("#FF3848"), Colors.White, delay: 0.00f, holdDuration: 0.13f, totalDuration: 0.54f, width: 24f);
                dimCut.AddSegmentCut(p2, p3, Color.FromHtml("#FFE848"), Colors.White, delay: 0.05f, holdDuration: 0.13f, totalDuration: 0.54f, width: 24f);
                dimCut.AddSegmentCut(p3, p4, Color.FromHtml("#FF3848"), Color.FromHtml("#FFF6A8"), delay: 0.10f, holdDuration: 0.13f, totalDuration: 0.54f, width: 26f);
                container.AddChildSafely(dimCut);

                var bolts = new AlchemyStarsLightningBoltVfxNode();
                bolts.AddChainArc(p1, p4, Color.FromHtml("#FFE848"), Colors.White, delay: 0.06f, duration: 0.46f, width: 16f);
                container.AddChildSafely(bolts);
                return true;
            }

            case SignatureVfxId.BartonWater:
            {
                // 壮志凌云·巴顿：军团长巨型十字直切破空裂口（停顿碎裂）+ 汹涌蓝色海啸浪墙推进 + 飞石
                var dimCut = new AlchemyStarsDimensionCutVfxNode();
                var len = Mathf.Clamp(spanW * 1.1f, 440f, 680f);
                dimCut.AddStraightCut(center, len, -8f, Color.FromHtml("#2EA8FF"), Color.FromHtml("#FFF29E"), delay: 0f, holdDuration: 0.15f, totalDuration: 0.58f, width: 32f);
                dimCut.AddStraightCut(center, 360f, 82f, Color.FromHtml("#FFE46E"), Colors.White, delay: 0.04f, holdDuration: 0.14f, totalDuration: 0.56f, width: 26f);
                container.AddChildSafely(dimCut);

                SpawnTidalWall(container, center, leftX, rightX, Color.FromHtml("#A6F2FF"), Color.FromHtml("#1B7FFF"));
                return true;
            }

            // ==================== 9. 保留本命重剑刀光：勇士之锋·克 ====================

            case SignatureVfxId.Ke:
            {
                // 勇士之锋·克：启光重剑炽金双层重月斩 + 砸地裂坑与滚石四溅
                var arc = new AlchemyStarsArcSlashVfxNode { GlobalPosition = center };
                arc.AddArc(Color.FromHtml("#FFF2A8"), Color.FromHtml("#FF6820"), radiusPx: 268f, rotationDeg: -16f, reverse: false, delay: 0f, duration: 0.46f, arcSpanDeg: 225f, peakAlpha: 0.96f);
                arc.AddArc(Colors.White, Color.FromHtml("#FFAA30"), radiusPx: 235f, rotationDeg: -16f, reverse: false, delay: 0.04f, duration: 0.42f, peakAlpha: 0.72f, softOuter: true);
                container.AddChildSafely(arc);

                var layers = new List<AttackVfxLayerSpec>
                {
                    new()
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.ImpactCrater,
                        Additive = false,
                        Duration = 0.50f,
                        FadeInRatio = 0.06f,
                        FadeOutStartRatio = 0.54f,
                        StartOffset = new Vector2(0f, 34f),
                        EndOffset = new Vector2(0f, 34f),
                        StartScale = new Vector2(0.55f, 0.28f),
                        EndScale = new Vector2(1.22f, 0.62f),
                        StartColor = Color.FromHtml("#FFD67A"),
                        EndColor = Color.FromHtml("#FF5E1A"),
                        PeakAlpha = 0.90f,
                        ZOrder = 1,
                    },
                };
                AddBurstParticles(layers, AlchemyStarsAttackVfxAssets.RockShardsSheet, additive: false, count: 8,
                    minDist: 90f, maxDist: 215f, minScale: 0.30f, maxScale: 0.52f,
                    startCol: Color.FromHtml("#FFE09E"), endCol: Color.FromHtml("#CC4A20"),
                    durationMin: 0.40f, durationMax: 0.56f, windDrift: new Vector2(0f, -20f), zOrder: 6);
                SpawnLayered(container, center, "AlchemyStarsVfx_KeHeavy", layers);
                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// 播放招牌卡单目标专属大招命中演出（对单体招牌卡提供完整主角大招，对多段攻击自动分级防糊屏）。
    /// </summary>
    public static bool TrySpawnSignatureHit(
        SignatureVfxId id,
        Control container,
        Vector2 attackerPos,
        Vector2 targetPos)
    {
        if (id == SignatureVfxId.None)
            return false;

        var step = _perPlayHitStep++;

        switch (id)
        {
            case SignatureVfxId.KarenBrightSoul:
            {
                // 卡莲·煜魂：白夜圣枪天降 — 首段展开天使巨翼+2.5D圣阵+4发圣枪齐插，后续连击每段精准补插1发圣枪+圣羽
                if (step == 0)
                {
                    var domain = new AlchemyStarsRitualDomainVfxNode();
                    domain.Configure(
                        targetPos,
                        AlchemyStarsAttackVfxAssets.MagicGearCircle,
                        AlchemyStarsAttackVfxAssets.MagicPentagram,
                        Color.FromHtml("#FF7838"),
                        Color.FromHtml("#B8EEFF"),
                        radiusPx: 215f,
                        duration: 0.70f,
                        wingTexPath: AlchemyStarsAttackVfxAssets.AngelWing,
                        wingScale: 1.28f);
                    container.AddChildSafely(domain);

                    var barrage = new AlchemyStarsSkyBarrageVfxNode();
                    for (var i = 0; i < 4; i++)
                    {
                        var off = new Vector2((i - 1.5f) * 44f, RandRange(-18f, 18f));
                        barrage.AddProjectile(
                            targetPos + off,
                            AlchemyStarsAttackVfxAssets.PierceSpearSheet,
                            Colors.White,
                            i % 2 == 0 ? Color.FromHtml("#FF6E2E") : Color.FromHtml("#6AD6FF"),
                            i % 2 == 0 ? Color.FromHtml("#FF6E2E") : Color.FromHtml("#5CCBFF"),
                            Color.FromHtml("#FFF4CC"),
                            delay: i * 0.055f,
                            fallDuration: 0.19f,
                            angleDeg: RandRange(-82f, -64f),
                            startDistance: 580f,
                            projectileScale: 1.05f,
                            hframes: 2,
                            vframes: 2,
                            fixedFrame: i % 4,
                            additiveProjectile: true,
                            boomSheetPath: AlchemyStarsAttackVfxAssets.FireworkSheet,
                            boomHframes: 4,
                            boomVframes: 2,
                            showCrater: i == 1);
                    }
                    container.AddChildSafely(barrage);
                }
                else
                {
                    // 后续连击段：单发炽金/圣蓝光枪俯冲穿刺 + 羽毛
                    var barrage = new AlchemyStarsSkyBarrageVfxNode();
                    var isFire = step % 2 == 0;
                    barrage.AddProjectile(
                        targetPos + new Vector2(RandRange(-36f, 36f), RandRange(-18f, 18f)),
                        AlchemyStarsAttackVfxAssets.PierceSpearSheet,
                        Colors.White,
                        isFire ? Color.FromHtml("#FF6E2E") : Color.FromHtml("#6AD6FF"),
                        isFire ? Color.FromHtml("#FF6E2E") : Color.FromHtml("#5CCBFF"),
                        Color.FromHtml("#FFF4CC"),
                        delay: 0f,
                        fallDuration: 0.16f,
                        angleDeg: RandRange(-105f, -55f),
                        startDistance: 460f,
                        projectileScale: 0.92f,
                        hframes: 2,
                        vframes: 2,
                        fixedFrame: step % 4,
                        additiveProjectile: true,
                        showCrater: false);
                    container.AddChildSafely(barrage);
                }
                return true;
            }

            case SignatureVfxId.VictoriaGraveSong:
            {
                // 维多利亚·墓歌：2.5D 猩红五芒星血月法阵 + 成对血红恶魔蝙蝠翼冲出 + 暗红血溅拖尾 + 玫瑰瓣风暴
                var domain = new AlchemyStarsRitualDomainVfxNode();
                domain.Configure(
                    targetPos,
                    AlchemyStarsAttackVfxAssets.MagicPentagram,
                    AlchemyStarsAttackVfxAssets.FlameTotemCircle,
                    Color.FromHtml("#D91844"),
                    Color.FromHtml("#FF9EC2"),
                    radiusPx: 225f,
                    duration: 0.72f,
                    wingTexPath: AlchemyStarsAttackVfxAssets.BatWing,
                    wingScale: 1.32f);
                container.AddChildSafely(domain);

                var layers = new List<AttackVfxLayerSpec>
                {
                    new()
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.BloodSplash,
                        Additive = false,
                        Delay = 0.05f,
                        Duration = 0.50f,
                        FadeInRatio = 0.06f,
                        FadeOutStartRatio = 0.52f,
                        StartScale = Vector2.One * 0.65f,
                        EndScale = Vector2.One * 1.65f,
                        StartRotationDeg = -18f,
                        EndRotationDeg = -6f,
                        StartColor = Color.FromHtml("#FF335E"),
                        EndColor = Color.FromHtml("#8C0C2A"),
                        PeakAlpha = 0.95f,
                        ZOrder = 5,
                    },
                    new()
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.BloodSplash,
                        Additive = true,
                        Delay = 0.10f,
                        Duration = 0.44f,
                        FadeInRatio = 0.08f,
                        FadeOutStartRatio = 0.48f,
                        StartScale = Vector2.One * 0.55f,
                        EndScale = Vector2.One * 1.48f,
                        StartRotationDeg = 148f,
                        EndRotationDeg = 160f,
                        FlipH = true,
                        StartColor = Color.FromHtml("#FF7AA2"),
                        EndColor = Color.FromHtml("#D9143C"),
                        PeakAlpha = 0.88f,
                        ZOrder = 5,
                    },
                };
                // 额外飞散 6 只成群冲出的血红恶魔蝙蝠翼 + 玫瑰瓣
                for (var i = 0; i < 6; i++)
                {
                    var ang = (Mathf.Tau / 6f) * i + RandRange(-0.25f, 0.25f);
                    var dir = Vector2.FromAngle(ang);
                    layers.Add(new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.BatWing,
                        Additive = false,
                        Delay = 0.08f + i * 0.025f,
                        Duration = 0.52f,
                        FadeInRatio = 0.08f,
                        FadeOutStartRatio = 0.54f,
                        StartOffset = dir * 18f,
                        EndOffset = dir * RandRange(135f, 235f) + new Vector2(0f, -45f),
                        StartScale = Vector2.One * 0.24f,
                        EndScale = Vector2.One * 0.42f,
                        StartRotationDeg = RandRange(-22f, 22f),
                        EndRotationDeg = RandRange(-45f, 45f),
                        FlipH = i % 2 == 1,
                        StartColor = Color.FromHtml("#FF4E78"),
                        EndColor = Color.FromHtml("#990F2E"),
                        PeakAlpha = 0.94f,
                        ZOrder = 6,
                    });
                }
                AddBurstParticles(layers, AlchemyStarsAttackVfxAssets.SakuraPetalsSheet, additive: false, count: 8,
                    minDist: 75f, maxDist: 185f, minScale: 0.28f, maxScale: 0.46f,
                    startCol: Color.FromHtml("#FF4D79"), endCol: Color.FromHtml("#8C0E2C"),
                    durationMin: 0.44f, durationMax: 0.62f, windDrift: new Vector2(0f, -26f), zOrder: 6);
                SpawnLayered(container, targetPos, "AlchemyStarsVfx_VictoriaBloodMoon", layers);
                return true;
            }

            case SignatureVfxId.Jona:
            {
                // 左轮之徒·约拿：彻底干掉激光！左轮红十字准星 4 连点锁焦连爆 + 弹孔爆烟火星
                var lockBurst = new AlchemyStarsMultiLockBurstVfxNode();
                Vector2[] offsets = [new(-34f, -26f), new(38f, -12f), new(-22f, 26f), new(8f, -4f)];
                for (var i = 0; i < offsets.Length; i++)
                {
                    lockBurst.AddShot(
                        targetPos + offsets[i],
                        Color.FromHtml("#FF3C2E"),
                        Color.FromHtml("#FFE88A"),
                        delay: i * 0.075f,
                        useTechRadar: false,
                        p5StarBurst: false,
                        showSmoke: true,
                        lockDuration: 0.09f);
                }
                container.AddChildSafely(lockBurst);
                return true;
            }

            case SignatureVfxId.PhantomThieves:
            {
                // 心之怪盗团：P5R 全屏总攻击！红黑高反差全屏闪电折线 + 5 处猩红黑边五芒星连续爆破 + 空间玻璃碎裂
                var lockBurst = new AlchemyStarsMultiLockBurstVfxNode();
                Vector2[] pts = [new(-75f, -42f), new(82f, -34f), new(-52f, 44f), new(64f, 38f), Vector2.Zero];
                for (var i = 0; i < pts.Length; i++)
                {
                    lockBurst.AddShot(
                        targetPos + pts[i],
                        Color.FromHtml("#E61C2E"),
                        Color.FromHtml("#FFF08A"),
                        delay: i * 0.065f,
                        useTechRadar: false,
                        p5StarBurst: true,
                        showSmoke: false,
                        lockDuration: 0.07f);
                }
                container.AddChildSafely(lockBurst);

                // P5R 标志性猩红白芯高速剪影折线直切掠过
                var dimCut = new AlchemyStarsDimensionCutVfxNode();
                dimCut.AddStraightCut(targetPos, 460f, -24f, Color.FromHtml("#E61C2E"), Colors.White, delay: 0.02f, holdDuration: 0.14f, totalDuration: 0.56f, width: 24f);
                dimCut.AddStraightCut(targetPos, 430f, 28f, Color.FromHtml("#FFE866"), Colors.White, delay: 0.10f, holdDuration: 0.13f, totalDuration: 0.54f, width: 20f);
                container.AddChildSafely(dimCut);
                return true;
            }

            case SignatureVfxId.ReinhardtLight:
            {
                // 启明之光·莱因哈特：保留本命「贯穿之星」主炮！首段 512px 科技雷达锁定 + 超粗金白贯穿主炮 + 空间破碎；后续连击轻快准星点爆
                if (step == 0)
                {
                    SpawnBeam(container, attackerPos, targetPos + new Vector2(130f, 0f),
                        AlchemyStarsAttackVfxAssets.BeamEnergy, Color.FromHtml("#FFD02E"), Colors.White,
                        thickness: 178f, duration: 0.50f, scrollSpeed: 6.4f, showEndImpact: true);

                    SpawnLayered(container, targetPos, "AlchemyStarsVfx_ReinhardtLightRadar",
                    [
                        new AttackVfxLayerSpec
                        {
                            TexturePath = AlchemyStarsAttackVfxAssets.TechRadar,
                            Duration = 0.44f,
                            FadeInRatio = 0.06f,
                            FadeOutStartRatio = 0.48f,
                            StartScale = Vector2.One * 0.88f,
                            EndScale = Vector2.One * 0.44f,
                            StartRotationDeg = -60f,
                            EndRotationDeg = 12f,
                            StartColor = Color.FromHtml("#FFF4A8"),
                            EndColor = Color.FromHtml("#FFBA1A"),
                            PeakAlpha = 0.96f,
                            ZOrder = 6,
                        },
                        new AttackVfxLayerSpec
                        {
                            TexturePath = AlchemyStarsAttackVfxAssets.SpaceShatter,
                            Delay = 0.06f,
                            Duration = 0.44f,
                            FadeInRatio = 0.05f,
                            FadeOutStartRatio = 0.50f,
                            StartScale = Vector2.One * 0.48f,
                            EndScale = Vector2.One * 1.12f,
                            StartColor = Colors.White,
                            EndColor = Color.FromHtml("#FFD84D"),
                            PeakAlpha = 0.94f,
                            ZOrder = 4,
                        },
                    ]);
                }
                else
                {
                    var lockBurst = new AlchemyStarsMultiLockBurstVfxNode();
                    lockBurst.AddShot(
                        targetPos + new Vector2(RandRange(-42f, 42f), RandRange(-28f, 24f)),
                        Color.FromHtml("#FFD02E"),
                        Colors.White,
                        delay: 0f,
                        useTechRadar: true,
                        p5StarBurst: false,
                        showSmoke: false,
                        lockDuration: 0.08f);
                    container.AddChildSafely(lockBurst);
                }
                return true;
            }

            case SignatureVfxId.Sharona:
            {
                // 终末之龙·希罗娜：彻底告别弧形刀光！深渊冰蓝巨龙 3 道平行利爪撕裂痕 + 冰晶碎块与水墨龙炎
                var dimCut = new AlchemyStarsDimensionCutVfxNode();
                var clawAngle = step % 2 == 0 ? 32f : -32f;
                dimCut.AddDragonClaws(
                    targetPos + new Vector2(RandRange(-16f, 16f), RandRange(-12f, 12f)),
                    angleDeg: clawAngle,
                    outerCol: Color.FromHtml("#1B7EFF"),
                    coreCol: Color.FromHtml("#E0FCFF"),
                    delay: 0f,
                    duration: 0.56f,
                    scale: step == 0 ? 1.12f : 0.92f);
                container.AddChildSafely(dimCut);

                var layers = new List<AttackVfxLayerSpec>
                {
                    new()
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.FlameInkSheet,
                        Hframes = 2,
                        Vframes = 2,
                        FrameCount = 4,
                        Duration = 0.44f,
                        FadeInRatio = 0.08f,
                        FadeOutStartRatio = 0.56f,
                        StartScale = Vector2.One * 1.55f,
                        EndScale = Vector2.One * 2.25f,
                        StartColor = Color.FromHtml("#9CF5FF"),
                        EndColor = Color.FromHtml("#1664FF"),
                        PeakAlpha = 0.86f,
                        ZOrder = 3,
                    },
                };
                AddBurstParticles(layers, AlchemyStarsAttackVfxAssets.CrystalShardsSheet, additive: false, count: 6,
                    minDist: 70f, maxDist: 175f, minScale: 0.28f, maxScale: 0.48f,
                    startCol: Color.FromHtml("#E0FCFF"), endCol: Color.FromHtml("#1C84FF"),
                    durationMin: 0.40f, durationMax: 0.56f, windDrift: new Vector2(0f, -15f), zOrder: 6);
                SpawnLayered(container, targetPos, "AlchemyStarsVfx_SharonaDragon", layers);
                return true;
            }

            case SignatureVfxId.Hiiro:
            {
                // 樱华刹那·绯：保留本命 4 向错角轮换居合樱斩 + 粉色樱花瓣狂舞（配合 0.22s 刀间停顿）
                var pattern = step % 4;
                var (rotDeg, reverse, offset, startCol, endCol) = pattern switch
                {
                    0 => (-32f, false, new Vector2(-22f, -14f), Color.FromHtml("#FFB4D8"), Color.FromHtml("#FF4A93")),
                    1 => (148f, true,  new Vector2(24f,  12f),  Color.FromHtml("#D8FFE4"), Color.FromHtml("#2CE678")),
                    2 => (58f,  false, new Vector2(18f, -20f),  Color.FromHtml("#FFD0E8"), Color.FromHtml("#FF5CA0")),
                    _ => (-125f, true, new Vector2(-20f, 18f),  Color.FromHtml("#C8FFD8"), Color.FromHtml("#22D96E")),
                };

                var slashPos = targetPos + offset;
                var arc = new AlchemyStarsArcSlashVfxNode { GlobalPosition = slashPos };
                arc.AddArc(startCol, endCol, radiusPx: 255f, rotationDeg: rotDeg, reverse: reverse, delay: 0f, duration: 0.44f, arcSpanDeg: 220f, peakAlpha: 0.98f);
                arc.AddArc(Colors.White, startCol, radiusPx: 268f, rotationDeg: rotDeg, reverse: reverse, delay: 0.02f, duration: 0.38f, arcSpanDeg: 215f, peakAlpha: 0.58f, softOuter: true);
                if (pattern == 3)
                    arc.AddArc(Color.FromHtml("#FFB4D8"), Color.FromHtml("#FF4A93"), radiusPx: 245f, rotationDeg: rotDeg + 150f, reverse: !reverse, delay: 0.05f, duration: 0.42f, arcSpanDeg: 210f, peakAlpha: 0.90f);
                container.AddChildSafely(arc);

                var layers = new List<AttackVfxLayerSpec>
                {
                    new()
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                        Duration = 0.26f,
                        FadeInRatio = 0.05f,
                        FadeOutStartRatio = 0.35f,
                        StartScale = Vector2.One * 0.92f,
                        EndScale = Vector2.One * 0.34f,
                        StartRotationDeg = rotDeg * 0.25f,
                        EndRotationDeg = rotDeg * 0.25f,
                        StartColor = Colors.White,
                        EndColor = endCol,
                        PeakAlpha = 0.94f,
                        ZOrder = 5,
                    },
                };
                AddBurstParticles(layers, AlchemyStarsAttackVfxAssets.SakuraPetalsSheet, additive: false, count: 6,
                    minDist: 65f, maxDist: 155f, minScale: 0.26f, maxScale: 0.44f,
                    startCol: Color.FromHtml("#FFD6E8"), endCol: Color.FromHtml("#FF6EA8"),
                    durationMin: 0.42f, durationMax: 0.60f, windDrift: new Vector2(pattern % 2 == 0 ? 48f : -42f, -18f), zOrder: 6);
                SpawnLayered(container, slashPos, "AlchemyStarsVfx_HiiroTarget", layers);
                return true;
            }

            default:
            {
                // 其余已完成全场舞台级大招的招牌卡，给每个目标补一道贴合本卡主题的轻量化受击反馈
                SpawnThemeHitAccent(id, container, targetPos);
                return true;
            }
        }
    }

    private static void SpawnThemeHitAccent(SignatureVfxId id, Control container, Vector2 pos)
    {
        var (tex, colA, colB, additive) = id switch
        {
            SignatureVfxId.OldSealRequiem or SignatureVfxId.Eve or SignatureVfxId.Schwartz or SignatureVfxId.Rektone
                => (AlchemyStarsAttackVfxAssets.ThunderGround, Colors.White, Color.FromHtml("#FFE04D"), true),
            SignatureVfxId.OldSealFrost or SignatureVfxId.Sinsa or SignatureVfxId.Ke or SignatureVfxId.ReinhardtRebel
                => (AlchemyStarsAttackVfxAssets.RadialShatter, Color.FromHtml("#FFE694"), Color.FromHtml("#FF4A1A"), true),
            SignatureVfxId.OldSealGuard or SignatureVfxId.ViceEmptyPupil or SignatureVfxId.Tiare or SignatureVfxId.QingTong
                => (AlchemyStarsAttackVfxAssets.SnowCrystal, Color.FromHtml("#E6FCFF"), Color.FromHtml("#2EA8FF"), true),
            SignatureVfxId.Connolly or SignatureVfxId.Sheol
                => (AlchemyStarsAttackVfxAssets.BubbleRainbow, Color.FromHtml("#CCF6FF"), Color.FromHtml("#4B6CFF"), false),
            SignatureVfxId.Goldie
                => (AlchemyStarsAttackVfxAssets.NeonHeart, Color.FromHtml("#FF9EE8"), Color.FromHtml("#38FF9B"), true),
            SignatureVfxId.Paloma or SignatureVfxId.LiTianXian
                => (AlchemyStarsAttackVfxAssets.LotusPetal, Color.FromHtml("#C8FFD8"), Color.FromHtml("#28D98A"), true),
            _
                => (AlchemyStarsAttackVfxAssets.CrossFlare, Colors.White, Color.FromHtml("#9CE6FF"), true),
        };

        SpawnLayered(container, pos, $"AlchemyStarsVfx_SigHit_{id}",
        [
            new AttackVfxLayerSpec
            {
                TexturePath = tex,
                Additive = additive,
                Duration = 0.30f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.42f,
                StartScale = Vector2.One * 0.24f,
                EndScale = Vector2.One * 0.58f,
                StartRotationDeg = RandRange(-20f, 20f),
                EndRotationDeg = RandRange(-35f, 35f),
                StartColor = colA,
                EndColor = colB,
                PeakAlpha = 0.86f,
                ZOrder = 5,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.28f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.16f,
                EndScale = Vector2.One * 0.54f,
                StartColor = Colors.White,
                EndColor = colB,
                PeakAlpha = 0.64f,
                ZOrder = 3,
            },
        ]);
    }

    private static void SpawnBeam(
        Control container,
        Vector2 start,
        Vector2 end,
        string texturePath,
        Color primary,
        Color core,
        float thickness,
        float duration,
        float scrollSpeed,
        bool showEndImpact)
    {
        var beam = new AlchemyStarsBeamVfxNode();
        beam.Configure(start, end, texturePath, primary, core, thickness, Mathf.Max(duration, 0.46f), scrollSpeed, showEndImpact);
        container.AddChildSafely(beam);
    }

    private static void SpawnTidalWall(
        Control container,
        Vector2 center,
        float leftX,
        float rightX,
        Color topCol,
        Color deepCol)
    {
        SpawnLayered(container, center, "AlchemyStarsVfx_SigTidalWall",
        [
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.WaterWave,
                Additive = false,
                Duration = 0.46f,
                FadeInRatio = 0.10f,
                FadeOutStartRatio = 0.60f,
                StartOffset = new Vector2(leftX - center.X, 18f),
                EndOffset = new Vector2(rightX - center.X, 4f),
                StartScale = new Vector2(1.55f, 1.45f),
                EndScale = new Vector2(2.35f, 1.90f),
                StartColor = topCol,
                EndColor = deepCol,
                PeakAlpha = 0.92f,
                ZOrder = 4,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.WaterWave,
                Additive = true,
                Delay = 0.05f,
                Duration = 0.40f,
                FadeInRatio = 0.12f,
                FadeOutStartRatio = 0.56f,
                StartOffset = new Vector2(leftX - center.X - 35f, 26f),
                EndOffset = new Vector2(rightX - center.X + 20f, 12f),
                StartScale = new Vector2(1.70f, 1.10f),
                EndScale = new Vector2(2.45f, 1.42f),
                StartColor = Colors.White,
                EndColor = topCol,
                PeakAlpha = 0.72f,
                ZOrder = 5,
            },
        ]);
    }

    private static void AddBurstParticles(
        List<AttackVfxLayerSpec> layers,
        string sheet2x2Path,
        bool additive,
        int count,
        float minDist,
        float maxDist,
        float minScale,
        float maxScale,
        Color startCol,
        Color endCol,
        float durationMin,
        float durationMax,
        Vector2 windDrift,
        int zOrder)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (Mathf.Tau / count) * i + RandRange(-0.32f, 0.32f);
            var dist = RandRange(minDist, maxDist);
            var dir = Vector2.FromAngle(angle);
            var startRot = RandRange(0f, 360f);
            var spin = RandRange(85f, 210f) * (GD.Randf() > 0.5f ? 1f : -1f);
            var sc = RandRange(minScale, maxScale);

            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = sheet2x2Path,
                Additive = additive,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = (int)(GD.Randi() % 4),
                Delay = RandRange(0.0f, 0.06f),
                Duration = RandRange(durationMin, durationMax),
                FadeInRatio = 0.10f,
                FadeOutStartRatio = 0.50f,
                StartOffset = dir * RandRange(12f, 28f),
                EndOffset = dir * dist + windDrift,
                StartScale = Vector2.One * sc,
                EndScale = Vector2.One * (sc * 0.62f),
                StartRotationDeg = startRot,
                EndRotationDeg = startRot + spin,
                StartColor = startCol,
                EndColor = endCol,
                PeakAlpha = additive ? 0.90f : 0.94f,
                ZOrder = zOrder,
            });
        }
    }

    private static void SpawnLayered(Control container, Vector2 pos, string name, IEnumerable<AttackVfxLayerSpec> layers)
    {
        var node = new AlchemyStarsAttackVfxNode
        {
            Name = name,
            GlobalPosition = pos,
        };
        node.Configure(layers);
        container.AddChildSafely(node);
    }

    private static float RandRange(float min, float max) => (float)GD.RandRange(min, max);
}
