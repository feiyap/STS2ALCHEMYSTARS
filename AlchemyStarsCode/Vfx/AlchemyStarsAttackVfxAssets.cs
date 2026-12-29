using System;
using System.Collections.Generic;
using Godot;

namespace AlchemyStars.Vfx;

/// <summary>
/// 自定义攻击特效贴图路径、加载缓存与专用 Godot 4 着色材质工厂。
/// </summary>
internal static class AlchemyStarsAttackVfxAssets
{
    private const string VfxDir = $"{Entry.ResPath}/images/vfx";

    // 基础四属性 + 通用贴图
    public const string FireBurstSheet = $"{VfxDir}/vfx_fire_burst_3x3.png";
    public const string FireSlash = $"{VfxDir}/vfx_fire_slash.png";
    public const string RadialLines = $"{VfxDir}/vfx_radial_lines.png";
    public const string StarFlash = $"{VfxDir}/vfx_star_flash.png";

    public const string WaterSplashSheet = $"{VfxDir}/vfx_water_splash_4x4.png";
    public const string WaterBurstSheet = $"{VfxDir}/vfx_water_burst_5x5.png";
    public const string IceCrack = $"{VfxDir}/vfx_ice_crack.png";
    public const string ShockRing = $"{VfxDir}/vfx_shock_ring.png";

    public const string ThunderBoltSheet = $"{VfxDir}/vfx_thunder_bolt_5x2.png";
    public const string ThunderArcSheet = $"{VfxDir}/vfx_thunder_arc_6x4.png";
    public const string ThunderCrack = $"{VfxDir}/vfx_thunder_crack.png";
    public const string ImpactBurst = $"{VfxDir}/vfx_impact_burst.png";

    public const string ForestSlash = $"{VfxDir}/vfx_forest_slash.png";
    public const string ForestLeaf = $"{VfxDir}/vfx_forest_leaf.png";
    public const string ForestPetalsSheet = $"{VfxDir}/vfx_forest_petals_2x2.png";
    public const string ForestThorn = $"{VfxDir}/vfx_forest_thorn.png";
    public const string CenterCrack = $"{VfxDir}/vfx_center_crack.png";

    public const string MagicCircle = $"{VfxDir}/vfx_magic_circle.png";
    public const string CoreFlare = $"{VfxDir}/vfx_core_flare.png";
    public const string NeutralSlash = $"{VfxDir}/vfx_neutral_slash.png";
    public const string SmokeBurstSheet = $"{VfxDir}/vfx_smoke_burst_3x3.png";

    // 进阶大招 / 跨屏光束 / 极坐标月牙斩 / 全息锁定 / Cut-in 高清贴图
    public const string BeamHelix = $"{VfxDir}/vfx_beam_helix.png";
    public const string BeamVine = $"{VfxDir}/vfx_beam_vine.png";
    public const string BeamEnergy = $"{VfxDir}/vfx_beam_energy.png";
    public const string BeamJet = $"{VfxDir}/vfx_beam_jet.png";
    public const string BeamLightning = $"{VfxDir}/vfx_beam_lightning.png";
    public const string BeamThunderArc = $"{VfxDir}/vfx_beam_thunder_arc.png";
    public const string WaterWave = $"{VfxDir}/vfx_water_wave.png";

    public const string ArcSlashHd = $"{VfxDir}/vfx_arc_slash_hd.png";
    public const string ArcSlashSoft = $"{VfxDir}/vfx_arc_slash_soft.png";
    public const string CrossFlare = $"{VfxDir}/vfx_cross_flare.png";
    public const string DiamondFlare = $"{VfxDir}/vfx_diamond_flare.png";
    public const string SpaceShatter = $"{VfxDir}/vfx_space_shatter.png";
    public const string GroundFissure = $"{VfxDir}/vfx_ground_fissure.png";
    public const string WebFissure = $"{VfxDir}/vfx_web_fissure.png";
    public const string TechReticle = $"{VfxDir}/vfx_tech_reticle.png";
    public const string SniperCrosshair = $"{VfxDir}/vfx_sniper_crosshair.png";
    public const string RingHd = $"{VfxDir}/vfx_ring_hd.png";
    public const string GlowSoft = $"{VfxDir}/vfx_glow_soft.png";
    public const string CutinSpeedlines = $"{VfxDir}/vfx_cutin_speedlines.png";

    // 招牌角色专属特色贴图 & Basic 填充粒子
    public const string SakuraPetalsSheet = $"{VfxDir}/vfx_sakura_petals_2x2.png";
    public const string MusicNotesSheet = $"{VfxDir}/vfx_music_notes_2x2.png";
    public const string SparkDotsSheet = $"{VfxDir}/vfx_spark_dots_2x2.png";
    public const string FeatherSheet = $"{VfxDir}/vfx_feather_2x2.png";
    public const string FlameInkSheet = $"{VfxDir}/vfx_flame_ink_2x2.png";
    public const string PierceSpearSheet = $"{VfxDir}/vfx_pierce_spear_2x2.png";
    public const string CloudScroll = $"{VfxDir}/vfx_cloud_scroll.png";
    public const string RuneStarCircle = $"{VfxDir}/vfx_rune_star_circle.png";

    // 多形态大招实体贴图（锁链、血溅、恶魔翼、天使翼、雪花、莲花、祥云、气泡、爱心、碎石、冰晶、法阵、烟火、火球、漩涡、雷达等）
    public const string ChainStrip = $"{VfxDir}/vfx_chain_strip.png";
    public const string BloodSplash = $"{VfxDir}/vfx_blood_splash.png";
    public const string BatWing = $"{VfxDir}/vfx_bat_wing.png";
    public const string AngelWing = $"{VfxDir}/vfx_angel_wing.png";
    public const string SnowCrystal = $"{VfxDir}/vfx_snow_crystal.png";
    public const string LotusPetal = $"{VfxDir}/vfx_lotus_petal.png";
    public const string CloudPlume = $"{VfxDir}/vfx_cloud_plume.png";
    public const string BubbleRainbow = $"{VfxDir}/vfx_bubble_rainbow.png";
    public const string BubbleGlass = $"{VfxDir}/vfx_bubble_glass.png";
    public const string NeonHeart = $"{VfxDir}/vfx_neon_heart.png";
    public const string RockShardsSheet = $"{VfxDir}/vfx_rock_shards_2x2.png";
    public const string CrystalShardsSheet = $"{VfxDir}/vfx_crystal_shards_2x2.png";
    public const string TrebleClef = $"{VfxDir}/vfx_treble_clef.png";
    public const string ButterflyWing = $"{VfxDir}/vfx_butterfly_wing.png";
    public const string MagicPentagram = $"{VfxDir}/vfx_magic_pentagram.png";
    public const string MagicGearCircle = $"{VfxDir}/vfx_magic_gear_circle.png";
    public const string FlameTotemCircle = $"{VfxDir}/vfx_flame_totem_circle.png";
    public const string FireworkSheet = $"{VfxDir}/vfx_firework_4x2.png";
    public const string SmokeBoomSheet = $"{VfxDir}/vfx_smoke_boom_3x2.png";
    public const string RadialShatter = $"{VfxDir}/vfx_radial_shatter.png";
    public const string FireballComet = $"{VfxDir}/vfx_fireball_comet.png";
    public const string FlameBitsSheet = $"{VfxDir}/vfx_flame_bits_2x2.png";
    public const string VortexNebula = $"{VfxDir}/vfx_vortex_nebula.png";
    public const string ImpactCrater = $"{VfxDir}/vfx_impact_crater.png";
    public const string ThunderGround = $"{VfxDir}/vfx_thunder_ground.png";
    public const string TechRadar = $"{VfxDir}/vfx_tech_radar.png";

    // 白夜极光原版大招眼神 Cut-in 横条（1024x256 宽屏）
    private const string CutinDir = $"{VfxDir}/cutin";
    public const string CutinKarenBrightSoul = $"{CutinDir}/cutin_karen_bright_soul.png";
    public const string CutinVictoriaGrave = $"{CutinDir}/cutin_victoria_grave.png";
    public const string CutinReinhardtRebel = $"{CutinDir}/cutin_reinhardt_rebel.png";
    public const string CutinOldSealFrost = $"{CutinDir}/cutin_oldseal_frost.png";
    public const string CutinOldSealGuard = $"{CutinDir}/cutin_oldseal_guard.png";
    public const string CutinOldSealRequiem = $"{CutinDir}/cutin_oldseal_requiem.png";
    public const string CutinViceEmptyPupil = $"{CutinDir}/cutin_vice_empty_pupil.png";
    public const string CutinBartonWater = $"{CutinDir}/cutin_barton_water.png";
    public const string CutinJona = $"{CutinDir}/cutin_jona.png";
    public const string CutinKe = $"{CutinDir}/cutin_ke.png";
    public const string CutinPaloma = $"{CutinDir}/cutin_paloma.png";
    public const string CutinGoldie = $"{CutinDir}/cutin_goldie.png";
    public const string CutinLiTianXian = $"{CutinDir}/cutin_litianxian.png";
    public const string CutinP5Joker = $"{CutinDir}/cutin_p5_joker.png";
    public const string CutinP5Queen = $"{CutinDir}/cutin_p5_queen.png";
    public const string CutinP5Fox = $"{CutinDir}/cutin_p5_fox.png";
    public const string CutinP5Violet = $"{CutinDir}/cutin_p5_violet.png";
    public const string CutinP5Mona = $"{CutinDir}/cutin_p5_mona.png";
    public const string CutinReinhardtLight = $"{CutinDir}/cutin_reinhardt_light.png";
    public const string CutinEve = $"{CutinDir}/cutin_eve.png";
    public const string CutinSchwartz = $"{CutinDir}/cutin_schwartz.png";
    public const string CutinRektone = $"{CutinDir}/cutin_rektone.png";
    public const string CutinTiare = $"{CutinDir}/cutin_tiare.png";
    public const string CutinSheol = $"{CutinDir}/cutin_sheol.png";
    public const string CutinConnolly = $"{CutinDir}/cutin_connolly.png";
    public const string CutinSharona = $"{CutinDir}/cutin_sharona.png";
    public const string CutinFleur = $"{CutinDir}/cutin_fleur.png";
    public const string CutinQingTong = $"{CutinDir}/cutin_qingtong.png";
    public const string CutinHiiro = $"{CutinDir}/cutin_hiiro.png";

    public static readonly string[] PhantomThievesCutins =
    [
        CutinP5Joker,
        CutinP5Queen,
        CutinP5Fox,
        CutinP5Violet,
        CutinP5Mona,
    ];

    // 白夜极光原版大招 Cut-in 角色语音（24kHz 单声道 WAV，导入 PCK 压缩）
    private const string VoiceDir = $"{Entry.ResPath}/audio/cutin_voice";
    public static readonly string[] VoiceKarenBrightSoul = [$"{VoiceDir}/voice_karen_bright_soul_1.wav", $"{VoiceDir}/voice_karen_bright_soul_2.wav"];
    public static readonly string[] VoiceVictoriaGrave = [$"{VoiceDir}/voice_victoria_grave_1.wav", $"{VoiceDir}/voice_victoria_grave_2.wav"];
    public static readonly string[] VoiceReinhardtRebel = [$"{VoiceDir}/voice_reinhardt_rebel_1.wav", $"{VoiceDir}/voice_reinhardt_rebel_2.wav"];
    public static readonly string[] VoiceReinhardtLight = [$"{VoiceDir}/voice_reinhardt_light_1.wav", $"{VoiceDir}/voice_reinhardt_light_2.wav"];
    public static readonly string[] VoiceOldSealFrost = [$"{VoiceDir}/voice_oldseal_frost_1.wav", $"{VoiceDir}/voice_oldseal_frost_2.wav"];
    public static readonly string[] VoiceOldSealGuard = [$"{VoiceDir}/voice_oldseal_guard_1.wav", $"{VoiceDir}/voice_oldseal_guard_2.wav"];
    public static readonly string[] VoiceOldSealRequiem = [$"{VoiceDir}/voice_oldseal_requiem_1.wav", $"{VoiceDir}/voice_oldseal_requiem_2.wav"];
    public static readonly string[] VoiceViceEmptyPupil = [$"{VoiceDir}/voice_vice_empty_pupil_1.wav", $"{VoiceDir}/voice_vice_empty_pupil_2.wav"];
    public static readonly string[] VoiceBartonWater = [$"{VoiceDir}/voice_barton_water_1.wav", $"{VoiceDir}/voice_barton_water_2.wav"];
    public static readonly string[] VoiceKe = [$"{VoiceDir}/voice_ke_1.wav", $"{VoiceDir}/voice_ke_2.wav"];
    public static readonly string[] VoicePaloma = [$"{VoiceDir}/voice_paloma_1.wav", $"{VoiceDir}/voice_paloma_2.wav"];
    public static readonly string[] VoiceGoldie = [$"{VoiceDir}/voice_goldie_1.wav", $"{VoiceDir}/voice_goldie_2.wav"];
    public static readonly string[] VoiceLiTianXian = [$"{VoiceDir}/voice_li_tian_xian_1.wav", $"{VoiceDir}/voice_li_tian_xian_2.wav"];
    public static readonly string[] VoiceP5Joker = [$"{VoiceDir}/voice_p5_joker_1.wav", $"{VoiceDir}/voice_p5_joker_2.wav"];
    public static readonly string[] VoiceP5Queen = [$"{VoiceDir}/voice_p5_queen_1.wav", $"{VoiceDir}/voice_p5_queen_2.wav"];
    public static readonly string[] VoiceP5Fox = [$"{VoiceDir}/voice_p5_fox_1.wav", $"{VoiceDir}/voice_p5_fox_2.wav"];
    public static readonly string[] VoiceP5Violet = [$"{VoiceDir}/voice_p5_violet_1.wav", $"{VoiceDir}/voice_p5_violet_2.wav"];
    public static readonly string[] VoiceP5Mona = [$"{VoiceDir}/voice_p5_mona_1.wav", $"{VoiceDir}/voice_p5_mona_2.wav"];
    public static readonly string[] VoiceEve = [$"{VoiceDir}/voice_eve_1.wav", $"{VoiceDir}/voice_eve_2.wav"];
    public static readonly string[] VoiceSchwartz = [$"{VoiceDir}/voice_schwartz_1.wav", $"{VoiceDir}/voice_schwartz_2.wav"];
    public static readonly string[] VoiceRektone = [$"{VoiceDir}/voice_rektone_1.wav", $"{VoiceDir}/voice_rektone_2.wav"];
    public static readonly string[] VoiceTiare = [$"{VoiceDir}/voice_tiare_1.wav", $"{VoiceDir}/voice_tiare_2.wav"];
    public static readonly string[] VoiceSheol = [$"{VoiceDir}/voice_sheol_1.wav", $"{VoiceDir}/voice_sheol_2.wav"];
    public static readonly string[] VoiceConnolly = [$"{VoiceDir}/voice_connolly_1.wav", $"{VoiceDir}/voice_connolly_2.wav"];
    public static readonly string[] VoiceFleur = [$"{VoiceDir}/voice_fleur_1.wav", $"{VoiceDir}/voice_fleur_2.wav"];
    public static readonly string[] VoiceQingTong = [$"{VoiceDir}/voice_qingtong_1.wav", $"{VoiceDir}/voice_qingtong_2.wav"];
    public static readonly string[] VoiceHiiro = [$"{VoiceDir}/voice_hiiro_1.wav", $"{VoiceDir}/voice_hiiro_2.wav"];

    public static readonly (string CutinPath, string[] VoicePaths)[] PhantomThievesShowcases =
    [
        (CutinP5Joker, VoiceP5Joker),
        (CutinP5Queen, VoiceP5Queen),
        (CutinP5Fox, VoiceP5Fox),
        (CutinP5Violet, VoiceP5Violet),
        (CutinP5Mona, VoiceP5Mona),
    ];

    private const string AdditiveShaderCode = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;

        void fragment() {
            // Godot 4 的 blend_add 不会自动按 alpha 压低 RGB，显式预乘以杜绝透明区方框并支持平滑淡出。
            COLOR = vec4(COLOR.rgb * COLOR.a, COLOR.a);
        }
        """;

    private const string ScrollingBeamShaderCode = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;

        uniform float scroll_speed = 3.2;
        uniform float repeat_x = 1.6;
        uniform float edge_fade = 0.14;
        uniform float head_progress = 1.0;

        varying vec4 v_modulate;

        void vertex() {
            v_modulate = COLOR;
        }

        void fragment() {
            vec2 uv = vec2(fract(UV.x * repeat_x - TIME * scroll_speed), UV.y);
            vec4 tex = texture(TEXTURE, uv);
            float head_mask = 1.0 - smoothstep(head_progress - 0.14, head_progress + 0.02, UV.x);
            float ends = smoothstep(0.0, edge_fade, UV.x) * smoothstep(1.0, 1.0 - edge_fade, UV.x);
            float y_soft = smoothstep(0.0, 0.08, UV.y) * smoothstep(1.0, 0.92, UV.y);
            float a = tex.a * v_modulate.a * ends * y_soft * head_mask;
            COLOR = vec4(tex.rgb * v_modulate.rgb * a, a);
        }
        """;

    private const string PolarArcSlashShaderCode = """
        shader_type canvas_item;
        render_mode blend_add, unshaded;

        uniform float arc_span = 3.665;
        uniform float inner_radius = 0.18;
        uniform float outer_radius = 0.49;
        uniform float sweep_progress = 0.5;
        uniform float trail_length = 0.68;
        uniform float flip_dir = 1.0;

        varying vec4 v_modulate;

        void vertex() {
            v_modulate = COLOR;
        }

        void fragment() {
            vec2 p = UV - vec2(0.5);
            float r = length(p);
            float v = (r - inner_radius) / max(0.001, outer_radius - inner_radius);
            if (v <= 0.0 || v >= 1.0) {
                COLOR = vec4(0.0);
            } else {
                float ang = atan(p.y, p.x) * flip_dir;
                float u_arc = (ang + arc_span * 0.5) / arc_span;
                float head = sweep_progress;
                float tail = sweep_progress - trail_length;
                float in_arc = smoothstep(0.0, 0.05, u_arc) * smoothstep(1.0, 0.95, u_arc);
                float in_sweep = smoothstep(tail, tail + 0.24, u_arc) * (1.0 - smoothstep(head - 0.08, head + 0.02, u_arc));
                float u_tex = clamp((u_arc - tail) / max(0.05, trail_length), 0.0, 1.0);
                vec4 tex = texture(TEXTURE, vec2(u_tex, 1.0 - v));
                float r_soft = smoothstep(0.0, 0.12, v) * smoothstep(1.0, 0.92, v);
                float edge_boost = 1.0 + smoothstep(0.68, 0.95, v) * 0.75;
                float a = tex.a * v_modulate.a * in_arc * in_sweep * r_soft;
                COLOR = vec4(tex.rgb * v_modulate.rgb * edge_boost * a, a);
            }
        }
        """;

    private const string CutinPortraitShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;

        uniform float slant = 0.14;
        uniform float crop_top = 0.06;
        uniform float crop_height = 0.56;

        varying vec4 v_modulate;

        void vertex() {
            v_modulate = COLOR;
        }

        void fragment() {
            float shear = (0.5 - UV.y) * slant;
            float sx = UV.x + shear;
            float x_mask = smoothstep(0.0, 0.10, sx) * smoothstep(1.0, 0.90, sx);
            float y_mask = smoothstep(0.0, 0.07, UV.y) * smoothstep(1.0, 0.93, UV.y);
            vec2 sample_uv = vec2(UV.x, clamp(crop_top + UV.y * crop_height, 0.0, 1.0));
            vec4 tex = texture(TEXTURE, sample_uv);
            float a = tex.a * v_modulate.a * x_mask * y_mask;
            COLOR = vec4(tex.rgb * v_modulate.rgb, a);
        }
        """;

    private static readonly Dictionary<string, Texture2D?> TextureCache = new(StringComparer.Ordinal);
    private static Shader? _additiveShader;
    private static Shader? _beamShader;
    private static Shader? _polarArcShader;
    private static Shader? _cutinPortraitShader;
    private static ShaderMaterial? _additiveMaterial;

    public static Material AdditiveMaterial =>
        _additiveMaterial ??= new ShaderMaterial
        {
            Shader = _additiveShader ??= new Shader { Code = AdditiveShaderCode },
        };

    public static ShaderMaterial CreateBeamMaterial(float scrollSpeed, float repeatX, float edgeFade = 0.12f)
    {
        var mat = new ShaderMaterial
        {
            Shader = _beamShader ??= new Shader { Code = ScrollingBeamShaderCode },
        };
        mat.SetShaderParameter("scroll_speed", scrollSpeed);
        mat.SetShaderParameter("repeat_x", repeatX);
        mat.SetShaderParameter("edge_fade", edgeFade);
        mat.SetShaderParameter("head_progress", 0.0f);
        return mat;
    }

    public static ShaderMaterial CreatePolarArcMaterial(
        float arcSpanDeg,
        float innerRadius,
        float outerRadius,
        bool reverseDirection)
    {
        var mat = new ShaderMaterial
        {
            Shader = _polarArcShader ??= new Shader { Code = PolarArcSlashShaderCode },
        };
        mat.SetShaderParameter("arc_span", Mathf.DegToRad(arcSpanDeg));
        mat.SetShaderParameter("inner_radius", innerRadius);
        mat.SetShaderParameter("outer_radius", outerRadius);
        mat.SetShaderParameter("sweep_progress", 0.0f);
        mat.SetShaderParameter("trail_length", 0.68f);
        mat.SetShaderParameter("flip_dir", reverseDirection ? -1.0f : 1.0f);
        return mat;
    }

    public static ShaderMaterial CreateCutinPortraitMaterial(bool isWideStrip)
    {
        var mat = new ShaderMaterial
        {
            Shader = _cutinPortraitShader ??= new Shader { Code = CutinPortraitShaderCode },
        };
        mat.SetShaderParameter("slant", isWideStrip ? 0.08f : 0.14f);
        mat.SetShaderParameter("crop_top", isWideStrip ? 0.0f : 0.05f);
        mat.SetShaderParameter("crop_height", isWideStrip ? 1.0f : 0.56f);
        return mat;
    }

    public static Texture2D? LoadTexture(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        if (TextureCache.TryGetValue(path, out var cached))
            return cached;

        Texture2D? texture = null;
        if (ResourceLoader.Exists(path))
            texture = ResourceLoader.Load<Texture2D>(path);

        TextureCache[path] = texture;
        return texture;
    }
}
