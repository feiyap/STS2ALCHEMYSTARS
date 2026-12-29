using System;
using System.Collections.Generic;
using AlchemyStars.Cards;
using Godot;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace AlchemyStars.Vfx;

/// <summary>
/// 攻击特效演出等级：基础清脆 / 进阶大招 / 终极全屏（带原版 Cut-in）。
/// </summary>
public enum AttackVfxTier
{
    Basic = 0,
    Heavy = 1,
    Ultimate = 2,
}

/// <summary>
/// 通用重击/大招视觉母题（用于未单独特制的罕见/高伤/AOE 攻击）。
/// </summary>
public enum HeavyVfxArchetype
{
    Auto = 0,
    ArcSlash = 1,
    CrossSlash = 2,
    Beam = 3,
    ChainLightning = 4,
    SniperLock = 5,
    GroundShatter = 6,
    TidalWave = 7,
}

/// <summary>
/// 26 张招牌卡（8 先古 + 17 稀有 + 樱华刹那·绯）独一无二的专属大招标识。
/// </summary>
public enum SignatureVfxId
{
    None = 0,
    // 8 张先古
    KarenBrightSoul = 1,
    VictoriaGraveSong = 2,
    ReinhardtRebel = 3,
    OldSealFrost = 4,
    OldSealGuard = 5,
    OldSealRequiem = 6,
    ViceEmptyPupil = 7,
    BartonWater = 8,
    // 17 张稀有
    Sinsa = 9,
    Jona = 10,
    Ke = 11,
    Paloma = 12,
    Goldie = 13,
    LiTianXian = 14,
    PhantomThieves = 15,
    ReinhardtLight = 16,
    Eve = 17,
    Schwartz = 18,
    Rektone = 19,
    Tiare = 20,
    Sheol = 21,
    Connolly = 22,
    Sharona = 23,
    Fleur = 24,
    QingTong = 25,
    // 特别定制：樱华刹那·绯
    Hiiro = 26,
}

/// <summary>
/// 单卡或当次攻击的完整特效演出配置。
/// </summary>
internal readonly record struct AttackVfxProfile(
    AttackVfxTier Tier,
    HeavyVfxArchetype Archetype,
    SignatureVfxId Signature,
    bool EnableCutin,
    bool IsAoeSweep,
    ShakeStrength Shake,
    string? CustomCutinPath = null,
    bool CustomCutinIsWideStrip = false,
    Color? CutinPrimaryOverride = null,
    Color? CutinAccentOverride = null,
    string[]? VoicePaths = null);

/// <summary>
/// 自动分级规则与 26 张招牌卡（8 先古 + 17 稀有 + 绯）专属大招/原版 Cut-in 映射表。
/// </summary>
internal static class AlchemyStarsAttackVfxCatalog
{
    private const decimal HeavyDamageThreshold = 15m;

    private readonly record struct CardOverrideSpec(
        AttackVfxTier Tier,
        HeavyVfxArchetype Archetype,
        SignatureVfxId Signature,
        bool EnableCutin,
        bool IsAoeSweep = false,
        string? CustomCutinPath = null,
        bool CustomCutinIsWideStrip = true,
        string? CutinPrimaryHex = null,
        string? CutinAccentHex = null,
        string[]? VoicePaths = null);

    private static readonly Dictionary<Type, CardOverrideSpec> CardOverrides = new()
    {
        // === 8 张先古攻击牌（全部专属大招 + 原版眼神 Cut-in + 原版大招语音） ===
        [typeof(AlchemyStarsKarenBrightSoul)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.Beam, SignatureVfxId.KarenBrightSoul,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinKarenBrightSoul,
            CutinPrimaryHex: "#FF6B35", CutinAccentHex: "#AEE8FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceKarenBrightSoul),

        [typeof(AlchemyStarsVictoriaGraveSong)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.VictoriaGraveSong,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinVictoriaGrave,
            CutinPrimaryHex: "#D91E48", CutinAccentHex: "#FFB0C8",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceVictoriaGrave),

        [typeof(AlchemyStarsGeneratedRebellionBurningReinhardt)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.ReinhardtRebel,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinReinhardtRebel,
            CutinPrimaryHex: "#FF5E24", CutinAccentHex: "#FFF078",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceReinhardtRebel),

        [typeof(AlchemyStarsOldSealFrost)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.GroundShatter, SignatureVfxId.OldSealFrost,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinOldSealFrost,
            CutinPrimaryHex: "#FF421F", CutinAccentHex: "#FFD37A",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceOldSealFrost),

        [typeof(AlchemyStarsOldSealGuard)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.TidalWave, SignatureVfxId.OldSealGuard,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinOldSealGuard,
            CutinPrimaryHex: "#248CFF", CutinAccentHex: "#CCF5FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceOldSealGuard),

        [typeof(AlchemyStarsOldSealRequiem)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.ChainLightning, SignatureVfxId.OldSealRequiem,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinOldSealRequiem,
            CutinPrimaryHex: "#FFCC2E", CutinAccentHex: "#D8B8FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceOldSealRequiem),

        [typeof(AlchemyStarsViceEmptyPupil)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.Beam, SignatureVfxId.ViceEmptyPupil,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinViceEmptyPupil,
            CutinPrimaryHex: "#2EA8FF", CutinAccentHex: "#C6F6FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceViceEmptyPupil),

        [typeof(AlchemyStarsWaterRareBarton)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.BartonWater,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinBartonWater,
            CutinPrimaryHex: "#2D9EFF", CutinAccentHex: "#FFE98A",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceBartonWater),

        // === 17 张稀有攻击牌（全部专属大招 + 原版眼神 Cut-in，醒山/约拿/莎罗娜因解包无战斗人声留静音） ===
        [typeof(AlchemyStarsFireRare2)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.GroundShatter, SignatureVfxId.Sinsa,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: null, CustomCutinIsWideStrip: false,
            CutinPrimaryHex: "#FF4A1A", CutinAccentHex: "#FFD878"),

        [typeof(AlchemyStarsFireRare5)] = new(
            AttackVfxTier.Heavy, HeavyVfxArchetype.SniperLock, SignatureVfxId.Jona,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinJona,
            CutinPrimaryHex: "#FF4238", CutinAccentHex: "#FFE08A"),

        [typeof(AlchemyStarsKe)] = new(
            AttackVfxTier.Heavy, HeavyVfxArchetype.CrossSlash, SignatureVfxId.Ke,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinKe,
            CutinPrimaryHex: "#FF6E24", CutinAccentHex: "#FFE694",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceKe),

        [typeof(AlchemyStarsForestRare1)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.Paloma,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinPaloma,
            CutinPrimaryHex: "#20C968", CutinAccentHex: "#D68AFF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoicePaloma),

        [typeof(AlchemyStarsForestRare5)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.ArcSlash, SignatureVfxId.Goldie,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinGoldie,
            CutinPrimaryHex: "#36E88A", CutinAccentHex: "#FF9EE8",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceGoldie),

        [typeof(AlchemyStarsLiTianXian)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.Beam, SignatureVfxId.LiTianXian,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinLiTianXian,
            CutinPrimaryHex: "#28D98A", CutinAccentHex: "#FFF0A8",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceLiTianXian),

        [typeof(AlchemyStarsRare3)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.PhantomThieves,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinP5Joker,
            CutinPrimaryHex: "#E61C2E", CutinAccentHex: "#FFF09E",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceP5Joker),

        [typeof(AlchemyStarsThunderRare3)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.SniperLock, SignatureVfxId.ReinhardtLight,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinReinhardtLight,
            CutinPrimaryHex: "#FFCE2E", CutinAccentHex: "#FFFBE0",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceReinhardtLight),

        [typeof(AlchemyStarsThunderRare1)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.ChainLightning, SignatureVfxId.Eve,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinEve,
            CutinPrimaryHex: "#FF5E9C", CutinAccentHex: "#FFF078",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceEve),

        [typeof(AlchemyStarsThunderRare5)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.ChainLightning, SignatureVfxId.Schwartz,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinSchwartz,
            CutinPrimaryHex: "#FFD442", CutinAccentHex: "#FFF8D6",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceSchwartz),

        [typeof(AlchemyStarsRektone)] = new(
            AttackVfxTier.Heavy, HeavyVfxArchetype.CrossSlash, SignatureVfxId.Rektone,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinRektone,
            CutinPrimaryHex: "#FF4242", CutinAccentHex: "#FFEE66",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceRektone),

        [typeof(AlchemyStarsThunderRare7)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.Beam, SignatureVfxId.Tiare,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinTiare,
            CutinPrimaryHex: "#7CD8FF", CutinAccentHex: "#FFF7B8",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceTiare),

        [typeof(AlchemyStarsWaterRare2)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.TidalWave, SignatureVfxId.Sheol,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinSheol,
            CutinPrimaryHex: "#5C4CFF", CutinAccentHex: "#78E8FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceSheol),

        [typeof(AlchemyStarsWaterRare4)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.TidalWave, SignatureVfxId.Connolly,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinConnolly,
            CutinPrimaryHex: "#248FFF", CutinAccentHex: "#9CF0FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceConnolly),

        [typeof(AlchemyStarsWaterRare5)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.Sharona,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinSharona,
            CutinPrimaryHex: "#1E7EFF", CutinAccentHex: "#9CF5FF"),

        [typeof(AlchemyStarsFlower)] = new(
            AttackVfxTier.Heavy, HeavyVfxArchetype.SniperLock, SignatureVfxId.Fleur,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinFleur,
            CutinPrimaryHex: "#2EB5FF", CutinAccentHex: "#E0FAFF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceFleur),

        [typeof(AlchemyStarsQingTong)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.ArcSlash, SignatureVfxId.QingTong,
            EnableCutin: true, IsAoeSweep: true,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinQingTong,
            CutinPrimaryHex: "#1CB4FF", CutinAccentHex: "#DCF9FF",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceQingTong),

        // === 特别定制：樱华刹那·绯（逐段四向错角居合樱斩 + 原版眼神 Cut-in + 原版大招语音） ===
        [typeof(AlchemyStarsForestUncommon5)] = new(
            AttackVfxTier.Ultimate, HeavyVfxArchetype.CrossSlash, SignatureVfxId.Hiiro,
            EnableCutin: true, IsAoeSweep: false,
            CustomCutinPath: AlchemyStarsAttackVfxAssets.CutinHiiro,
            CutinPrimaryHex: "#FF69A8", CutinAccentHex: "#96FFB8",
            VoicePaths: AlchemyStarsAttackVfxAssets.VoiceHiiro),
    };

    public static AttackVfxProfile Resolve(
        CardModel? card,
        AttackCommand? command,
        AlchemyStarsAttackVfxKind kind,
        bool isPenetrating = false)
    {
        if (card != null && CardOverrides.TryGetValue(card.GetType(), out var ov))
        {
            var cutinPath = ov.CustomCutinPath;
            var isWide = ov.CustomCutinIsWideStrip;
            var voicePaths = ov.VoicePaths;

            // P5R 心之怪盗团：每次打出随机切换 5 位怪盗成员的原版眼神 Cut-in 并联动对应成员语音
            if (ov.Signature == SignatureVfxId.PhantomThieves)
            {
                var pool = AlchemyStarsAttackVfxAssets.PhantomThievesShowcases;
                var picked = pool[(int)(GD.Randi() % (uint)pool.Length)];
                cutinPath = picked.CutinPath;
                voicePaths = picked.VoicePaths;
                isWide = true;
            }

            var shake = ov.Tier == AttackVfxTier.Ultimate ? ShakeStrength.Medium : ShakeStrength.Weak;
            return new AttackVfxProfile(
                ov.Tier,
                ov.Archetype == HeavyVfxArchetype.Auto ? DefaultArchetype(kind, ov.IsAoeSweep) : ov.Archetype,
                ov.Signature,
                ov.EnableCutin,
                ov.IsAoeSweep,
                shake,
                cutinPath,
                isWide,
                ov.CutinPrimaryHex != null ? Color.FromHtml(ov.CutinPrimaryHex) : null,
                ov.CutinAccentHex != null ? Color.FromHtml(ov.CutinAccentHex) : null,
                voicePaths);
        }

        var isAoe = (card?.TargetType == TargetType.AllEnemies) || (command?.IsMultiTargeted == true);
        var rawDamage = command?._damagePerHit ?? 0m;
        var isHighDamage = rawDamage >= HeavyDamageThreshold;

        if (isPenetrating)
        {
            return new AttackVfxProfile(
                AttackVfxTier.Heavy,
                HeavyVfxArchetype.SniperLock,
                SignatureVfxId.None,
                EnableCutin: card is { Rarity: CardRarity.Rare or CardRarity.Ancient },
                IsAoeSweep: isAoe,
                Shake: ShakeStrength.Weak);
        }

        if (card is { Rarity: CardRarity.Ancient })
        {
            return new AttackVfxProfile(
                AttackVfxTier.Ultimate,
                DefaultArchetype(kind, isAoe),
                SignatureVfxId.None,
                EnableCutin: true,
                IsAoeSweep: isAoe,
                Shake: ShakeStrength.Medium);
        }

        if (card is { Rarity: CardRarity.Rare })
        {
            var tier = isAoe || isHighDamage || kind is AlchemyStarsAttackVfxKind.Prismatic or AlchemyStarsAttackVfxKind.FireAndThunder
                ? AttackVfxTier.Ultimate
                : AttackVfxTier.Heavy;
            return new AttackVfxProfile(
                tier,
                DefaultArchetype(kind, isAoe),
                SignatureVfxId.None,
                EnableCutin: true,
                IsAoeSweep: isAoe,
                Shake: tier == AttackVfxTier.Ultimate ? ShakeStrength.Medium : ShakeStrength.Weak);
        }

        if (isAoe || isHighDamage || kind is AlchemyStarsAttackVfxKind.Prismatic or AlchemyStarsAttackVfxKind.FireAndThunder)
        {
            return new AttackVfxProfile(
                AttackVfxTier.Heavy,
                DefaultArchetype(kind, isAoe),
                SignatureVfxId.None,
                EnableCutin: false,
                IsAoeSweep: isAoe,
                Shake: ShakeStrength.Weak);
        }

        return new AttackVfxProfile(
            AttackVfxTier.Basic,
            HeavyVfxArchetype.Auto,
            SignatureVfxId.None,
            EnableCutin: false,
            IsAoeSweep: false,
            Shake: ShakeStrength.None);
    }

    public static HeavyVfxArchetype DefaultArchetype(AlchemyStarsAttackVfxKind kind, bool isAoe) => kind switch
    {
        AlchemyStarsAttackVfxKind.Fire => isAoe ? HeavyVfxArchetype.GroundShatter : HeavyVfxArchetype.ArcSlash,
        AlchemyStarsAttackVfxKind.Water => isAoe ? HeavyVfxArchetype.TidalWave : HeavyVfxArchetype.Beam,
        AlchemyStarsAttackVfxKind.Thunder => isAoe ? HeavyVfxArchetype.ChainLightning : HeavyVfxArchetype.Beam,
        AlchemyStarsAttackVfxKind.Forest => isAoe ? HeavyVfxArchetype.CrossSlash : HeavyVfxArchetype.ArcSlash,
        AlchemyStarsAttackVfxKind.FireAndThunder => HeavyVfxArchetype.CrossSlash,
        AlchemyStarsAttackVfxKind.Prismatic => HeavyVfxArchetype.CrossSlash,
        _ => HeavyVfxArchetype.ArcSlash,
    };
}
