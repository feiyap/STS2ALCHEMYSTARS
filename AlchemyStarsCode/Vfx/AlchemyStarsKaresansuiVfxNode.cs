using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.TestSupport;

namespace AlchemyStars.Vfx;

/// <summary>
/// 「樱华刹那·绯」专属《绯夜氏》「枯山水」全屏居合斩屏舞台节点：
/// - 每一刀均为带自然挥刀弧度、两端针尖收锋、中段厚实撕裂且附剑风飞白的拟真居合刀痕；
/// - 每一刀斩屏后在屏幕上持续残留暗墨发光刀痕，直到最后一刀收尾才一齐消散；
/// - 支持平滑褪色为水墨灰阶（第 1 刀停顿后）、瞬切高对比黑白 + 反色冲击闪 + 沿横斩线上下错位撕裂（最后一刀）；
/// - 最后一刀横向斩中目标时触发原生 NHitStop 子弹时间缓滞 + 刀光/樱花同步慢动作悬停。
/// </summary>
public partial class AlchemyStarsKaresansuiVfxNode : Node2D
{
    private const string KaresansuiScreenShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;

        uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;
        uniform float desaturate = 0.0;
        uniform float bw_amount = 0.0;
        uniform float invert_flash = 0.0;
        uniform float vignette = 0.0;
        uniform float split_y = 0.5;
        uniform float split_shift = 0.0;

        void fragment() {
            vec2 uv = SCREEN_UV;
            if (abs(split_shift) > 0.00005) {
                float side = uv.y < split_y ? 1.0 : -1.0;
                uv.x = clamp(uv.x + side * split_shift, 0.0, 1.0);
            }

            vec4 src = texture(screen_texture, uv);
            float lum = dot(src.rgb, vec3(0.299, 0.587, 0.114));

            // 1) 枯山水冷墨灰阶
            vec3 gray_col = vec3(lum * 0.89, lum * 0.91, lum * 0.95);
            vec3 c = mix(src.rgb, gray_col, desaturate);

            // 2) 高对比水墨黑白版画质感
            float bw_lum = smoothstep(0.15, 0.72, lum);
            bw_lum = pow(bw_lum, 1.12);
            vec3 bw_col = vec3(bw_lum);
            c = mix(c, bw_col, bw_amount);

            // 3) 横斩瞬间的黑白反色绝杀冲击帧
            c = mix(c, vec3(1.0) - c, invert_flash);

            // 4) 枯山水四周暗角聚光
            vec2 centered = SCREEN_UV - vec2(0.5);
            float vig = smoothstep(0.30, 0.88, length(centered));
            c *= (1.0 - vig * 0.44 * vignette);

            COLOR = vec4(c, 1.0);
        }
        """;

    private const int CurveSampleCount = 30;

    private sealed class ScreenSlashScar
    {
        public required Vector2[] SpinePoints { get; init; }
        public required Vector2[] SpineNormals { get; init; }
        public required float[] RoughnessUpper { get; init; }
        public required float[] RoughnessLower { get; init; }
        public required Vector2[] WispPoints { get; init; }
        public required Polygon2D FlashPoly { get; init; }
        public required Polygon2D ScarDarkPoly { get; init; }
        public required Polygon2D ScarGlowPoly { get; init; }
        public required Polygon2D ScarCorePoly { get; init; }
        public required Line2D WispLine { get; init; }
        public required Color GlowColor { get; init; }
        public required float PeakU { get; init; }
        public required float FlashHalfWidth { get; init; }
        public required float DarkHalfWidth { get; init; }
        public required float GlowHalfWidth { get; init; }
        public required float CoreHalfWidth { get; init; }
        public required float WispWidth { get; init; }
        public required bool IsFinalHorizontal { get; init; }
        public float Age;
        public float PhaseOffset;
        public int LastBuiltStep = -1;
        public bool QuickFading;
        public float QuickFadeElapsed;
        public float QuickFadeDuration = 0.12f;
    }

    private sealed class SlowMoPetal
    {
        public required Sprite2D Sprite { get; init; }
        public required Vector2 Velocity { get; init; }
        public required float SwayAmplitude { get; init; }
        public required float SwayFreq { get; init; }
        public required float SwayPhase { get; init; }
        public required float SpinDegPerSec { get; init; }
        public required float Lifetime { get; init; }
        public required float BaseAlpha { get; init; }
        public required bool AffectedByBulletTime { get; init; }
        public float Delay;
        public float Age;
    }

    private static Shader? _screenShader;

    private ColorRect? _filterRect;
    private ShaderMaterial? _filterMat;
    private readonly List<ScreenSlashScar> _scars = [];
    private readonly List<SlowMoPetal> _petals = [];
    private int _slashOrdinal;

    // 滤镜状态（真实墙钟驱动）
    private float _desat;
    private float _desatStart;
    private float _desatTarget;
    private float _desatLerpElapsed;
    private float _desatLerpDuration;

    private float _bw;
    private float _bwTarget;
    private float _invertFlash;
    private float _vignette;
    private float _vignetteTarget;
    private float _splitY = 0.5f;
    private float _splitShift;
    private float _splitShiftTarget;

    // 最后一刀子弹时间缓滞计时（真实时间，精炼干脆不呆滞）
    private bool _bulletTimeActive;
    private float _bulletTimeElapsed;
    private const float BulletTimeHoldSeconds = 0.22f;
    private const float BulletTimeRecoverSeconds = 0.14f;

    // 整体收尾淡出控制（支持黑白屏缓慢淡出同时满屏樱花持续飘扬）
    private bool _fadingOut;
    private float _fadeElapsed;
    private float _fadeDuration = 0.28f;
    private float _globalAlpha = 1f;
    private float _fadeStartDesat;
    private float _fadeStartBw;
    private float _fadeStartVignette;
    private float _fadeStartSplitShift;
    private bool _keepPetalsBrightDuringFade;
    private float _aliveRealSeconds;
    private const float MaxSafetyLifetimeSeconds = 12f;
    private bool _freed;
    private readonly TaskCompletionSource _fadeFinishedTcs = new();

    public static AlchemyStarsKaresansuiVfxNode? CreateInCombatRoom()
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive)
            return null;

        var container = NCombatRoom.Instance?.CombatVfxContainer;
        if (container == null || !GodotObject.IsInstanceValid(container))
            return null;

        // 若前一次演出的黑白余韵仍在缓慢淡出，立即清理旧节点避免滤镜叠加
        foreach (var child in container.GetChildren())
        {
            if (child is AlchemyStarsKaresansuiVfxNode existing && GodotObject.IsInstanceValid(existing))
                existing.ForceDestroyImmediate();
        }

        var node = new AlchemyStarsKaresansuiVfxNode
        {
            Name = "AlchemyStarsVfx_HiiroKaresansui",
            ZIndex = 20,
        };
        container.AddChildSafely(node);
        return node;
    }

    public override void _Ready()
    {
        _screenShader ??= new Shader { Code = KaresansuiScreenShaderCode };
        _filterMat = new ShaderMaterial { Shader = _screenShader };
        _filterRect = new ColorRect
        {
            Name = "KaresansuiFilterRect",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _filterMat,
            Color = Colors.White,
            Visible = false,
            ZIndex = 0,
        };
        AddChild(_filterRect);
        SyncFilterRectBounds();
        SetProcess(true);
    }

    public override void _ExitTree()
    {
        _freed = true;
        _fadeFinishedTcs.TrySetResult();
    }

    /// <summary>
    /// 阶段 2：将整个战斗画面平滑转为冷峻枯山水灰阶。
    /// </summary>
    public void TransitionToGrayscale(float duration = 0.34f)
    {
        if (_freed || _fadingOut)
            return;

        _desatStart = _desat;
        _desatTarget = 0.92f;
        _desatLerpElapsed = 0f;
        _desatLerpDuration = Mathf.Max(0.05f, duration);
        _vignetteTarget = 0.72f;
    }

    /// <summary>
    /// 阶段 4 前小聚气：进一步压深枯山水暗角，拉满最后一刀前的静默张力。
    /// </summary>
    public void DeepenPreFinisherTension()
    {
        if (_freed || _fadingOut)
            return;

        _vignetteTarget = 0.95f;
    }

    /// <summary>
    /// 斩出一道带自然挥刀微弧、两端针尖收锋、中段厚实撕裂的拟真砍屏刀痕，并持续残留直至收尾。
    /// </summary>
    public void TriggerScreenSlash(Vector2 worldTargetPos, float angleDeg, bool isGrayPhase, bool strongShake = false)
    {
        if (_freed || _fadingOut)
            return;

        var viewport = GetViewportRect().Size;
        if (viewport.X <= 1f || viewport.Y <= 1f)
            viewport = new Vector2(1920f, 1080f);

        var dir = Vector2.FromAngle(Mathf.DegToRad(angleDeg));
        var perp = new Vector2(-dir.Y, dir.X);

        // 将可视总长控制在屏幕跨度的 58%~72%，保证两头针尖收锋清晰可见，而非延伸到屏外变成等宽直条
        var totalLen = viewport.Length() * VarietyVfxMath.RandRange(0.56f, 0.70f);
        var centerBias = VarietyVfxMath.RandRange(0.42f, 0.58f);
        var targetJitter = perp * VarietyVfxMath.RandRange(-28f, 28f);
        var anchor = worldTargetPos + targetJitter;

        var worldStart = anchor - dir * (totalLen * centerBias);
        var worldEnd = anchor + dir * (totalLen * (1f - centerBias));

        // 交替正负弓形弧弯（58~102px），让每道居合挥刀都有凌厉甩刃感且绝不雷同
        var bendSign = (_slashOrdinal++ % 2 == 0) ? 1f : -1f;
        var arcBend = bendSign * VarietyVfxMath.RandRange(58f, 102f);

        var glowCol = isGrayPhase
            ? Color.FromHtml("#FF72AD")
            : Color.FromHtml("#FF86BA");

        AddOrganicSlashScar(
            ToLocal(worldStart),
            ToLocal(worldEnd),
            ToLocal(anchor),
            arcBend,
            peakU: centerBias,
            glowCol,
            flashHalfWidth: 34f,
            darkHalfWidth: 7.5f,
            glowHalfWidth: 16.5f,
            coreHalfWidth: 2.8f,
            wispWidth: 3.4f,
            isFinalHorizontal: false);

        SpawnTargetHitSpark(worldTargetPos, glowCol, isFinal: false);
        SpawnSlashPetals(worldTargetPos, dir, count: isGrayPhase ? 5 : 7, isFinal: false);
        NGame.Instance?.ScreenShake(strongShake ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
    }

    /// <summary>
    /// 最后一刀：
    /// - 瞬切高对比黑白 + 反色闪帧 + 水平微弧横斩；
    /// - 先前残留的所有旧刀痕立即淡出，最后一刀自身也迅速利落淡出不滞留；
    /// - 触发干脆的子弹时间缓滞，并沿最后一刀方向在全屏飘起大量绯樱花瓣；
    /// - 黑白滤镜由调用方通过 BeginSlowMonochromeFadeOut 缓慢优雅淡回彩色。
    /// </summary>
    public void TriggerFinalHorizontalSlash(Vector2 worldTargetPos)
    {
        if (_freed || _fadingOut)
            return;

        var viewport = GetViewportRect().Size;
        if (viewport.X <= 1f || viewport.Y <= 1f)
            viewport = new Vector2(1920f, 1080f);

        // 0) 最后一刀砍出的同时，先前所有斜斩残留刀痕立刻干脆淡出（0.11s）
        for (var i = 0; i < _scars.Count; i++)
        {
            _scars[i].QuickFading = true;
            _scars[i].QuickFadeElapsed = 0f;
            _scars[i].QuickFadeDuration = 0.11f;
        }

        // 1) 屏幕瞬间切为高对比黑白 + 短反色冲击帧 + 短暂水平错位（随刀光淡出迅速合拢）
        _desat = 1.0f;
        _desatTarget = 1.0f;
        _bw = 1.0f;
        _bwTarget = 1.0f;
        _vignette = 0.96f;
        _vignetteTarget = 0.92f;
        _invertFlash = 0.84f;
        _splitY = Mathf.Clamp(worldTargetPos.Y / viewport.Y, 0.12f, 0.88f);
        _splitShift = 0.012f;
        _splitShiftTarget = 0.0f; // 错位随最后一刀淡出利落合拢归位

        // 2) 水平横贯屏幕（起锋左屏针尖破入 → 经过怪物胸口厚重撕裂 → 右屏针尖拉丝收锋）
        var leftX = Mathf.Min(worldTargetPos.X - 620f, viewport.X * 0.03f);
        var rightX = Mathf.Max(worldTargetPos.X + 460f, viewport.X * 0.97f);
        var worldStart = new Vector2(leftX, worldTargetPos.Y + 14f);
        var worldEnd = new Vector2(rightX, worldTargetPos.Y - 12f);
        var peakU = Mathf.Clamp((worldTargetPos.X - leftX) / Mathf.Max(1f, rightX - leftX), 0.35f, 0.72f);

        AddOrganicSlashScar(
            ToLocal(worldStart),
            ToLocal(worldEnd),
            ToLocal(worldTargetPos),
            arcBendPx: -34f,
            peakU: peakU,
            Color.FromHtml("#FFFFFF"),
            flashHalfWidth: 56f,
            darkHalfWidth: 13.5f,
            glowHalfWidth: 30f,
            coreHalfWidth: 4.8f,
            wispWidth: 4.5f,
            isFinalHorizontal: true);

        // 3) 干脆利落的子弹时间缓滞（0.3s Normal 级别，清晰有冲击感但不呆板）
        _bulletTimeActive = true;
        _bulletTimeElapsed = 0f;
        NGame.Instance?.DoHitStop(ShakeStrength.TooMuch, ShakeDuration.Normal);
        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal);

        // 4) 目标处短暂黑白冲击闪 + 沿着最后一刀横向方向在全屏飘起大量樱花花瓣！
        SpawnTargetHitSpark(worldTargetPos, Colors.White, isFinal: true);
        SpawnFinalSakuraStorm(viewport, worldTargetPos.Y);
    }

    /// <summary>
    /// 保留黑白屏缓慢优雅淡回彩色，同时保持满屏飘扬的樱花清晰绚丽直至全部飘散后自动销毁。
    /// </summary>
    public void BeginSlowMonochromeFadeOut(float duration = 0.98f)
    {
        if (_freed || _fadingOut)
            return;

        _fadingOut = true;
        _keepPetalsBrightDuringFade = true;
        _fadeElapsed = 0f;
        _fadeDuration = Mathf.Max(0.45f, duration);
        _fadeStartDesat = _desat;
        _fadeStartBw = _bw;
        _fadeStartVignette = _vignette;
        _fadeStartSplitShift = _splitShift;
    }

    public Task FadeOutAndDestroyAsync(float duration = 0.28f)
    {
        if (_freed)
            return Task.CompletedTask;

        if (!_fadingOut)
        {
            _fadingOut = true;
            _fadeElapsed = 0f;
            _fadeDuration = Mathf.Max(0.10f, duration);
            _fadeStartDesat = _desat;
            _fadeStartBw = _bw;
            _fadeStartVignette = _vignette;
            _fadeStartSplitShift = _splitShift;
        }

        return _fadeFinishedTcs.Task;
    }

    public void ForceDestroyImmediate()
    {
        if (_freed)
            return;

        _freed = true;
        SetProcess(false);
        _fadeFinishedTcs.TrySetResult();
        this.QueueFreeSafely();
    }

    /// <summary>
    /// 沿二次贝塞尔居合挥刀弧线构造高精度 30 点骨架、有机刃口起伏与旁侧剑风飞白丝。
    /// </summary>
    private void AddOrganicSlashScar(
        Vector2 localStart,
        Vector2 localEnd,
        Vector2 localAnchor,
        float arcBendPx,
        float peakU,
        Color glowColor,
        float flashHalfWidth,
        float darkHalfWidth,
        float glowHalfWidth,
        float coreHalfWidth,
        float wispWidth,
        bool isFinalHorizontal)
    {
        var chord = localEnd - localStart;
        var chordDir = chord.Normalized();
        var chordNormal = new Vector2(-chordDir.Y, chordDir.X);

        // 二次贝塞尔控制点：让曲线中段优雅穿过 localAnchor 附近并带出真实的挥刀弧弯
        var midChord = (localStart + localEnd) * 0.5f;
        var control = midChord + chordNormal * (arcBendPx * 2f);
        // 微调使曲线在 peakU 处精确贴近怪物中心点
        var sampleAtPeak = EvalQuadBezier(localStart, control, localEnd, peakU);
        var shift = (localAnchor - sampleAtPeak) * 0.85f;
        localStart += shift;
        control += shift;
        localEnd += shift;

        var count = CurveSampleCount + 1;
        var spine = new Vector2[count];
        var normals = new Vector2[count];
        var roughUpper = new float[count];
        var roughLower = new float[count];
        var seed = VarietyVfxMath.RandRange(0f, 100f);

        for (var i = 0; i < count; i++)
        {
            var u = i / (float)CurveSampleCount;
            spine[i] = EvalQuadBezier(localStart, control, localEnd, u);
            var tangent = EvalQuadBezierTangent(localStart, control, localEnd, u).Normalized();
            normals[i] = new Vector2(-tangent.Y, tangent.X);

            // 有机刀锋笔触起伏：中段略带撕裂肌理，两端平滑归 1 以保针尖利落
            var midMask = Mathf.Sin(u * Mathf.Pi);
            var waveA = Mathf.Sin(u * 19f + seed) * 0.14f + Mathf.Sin(u * 41f + seed * 1.7f) * 0.08f;
            var waveB = Mathf.Sin(u * 23f + seed * 2.3f) * 0.14f + Mathf.Cos(u * 37f + seed) * 0.08f;
            roughUpper[i] = 1f + waveA * midMask;
            roughLower[i] = 1f + waveB * midMask;
        }

        // 旁侧剑风飞白细丝（贴着主弧线一侧外甩出的一道极细剑气，增强拟真动感）
        var wispStartIdx = (int)(CurveSampleCount * 0.14f);
        var wispEndIdx = (int)(CurveSampleCount * 0.86f);
        var wispLen = wispEndIdx - wispStartIdx + 1;
        var wispPts = new Vector2[wispLen];
        var wispSide = arcBendPx >= 0f ? 1f : -1f;
        for (var i = 0; i < wispLen; i++)
        {
            var idx = wispStartIdx + i;
            var localFrac = i / (float)Math.Max(1, wispLen - 1);
            var offsetDist = (isFinalHorizontal ? 26f : 16f) * Mathf.Sin(localFrac * Mathf.Pi) + 5f;
            wispPts[i] = spine[idx] + normals[idx] * (wispSide * offsetDist);
        }

        var wispCurve = new Curve();
        wispCurve.AddPoint(new Vector2(0f, 0.0f));
        wispCurve.AddPoint(new Vector2(0.45f, 1.0f));
        wispCurve.AddPoint(new Vector2(1f, 0.0f));

        var darkPoly = new Polygon2D
        {
            Color = isFinalHorizontal ? Color.FromHtml("#060608") : Color.FromHtml("#0D0A10"),
            ZIndex = isFinalHorizontal ? 5 : 3,
        };
        var glowPoly = new Polygon2D
        {
            Color = glowColor,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            ZIndex = isFinalHorizontal ? 6 : 4,
        };
        var corePoly = new Polygon2D
        {
            Color = Colors.White,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            ZIndex = isFinalHorizontal ? 7 : 5,
        };
        var flashPoly = new Polygon2D
        {
            Color = Colors.White,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            ZIndex = isFinalHorizontal ? 9 : 8,
        };
        var wispLine = new Line2D
        {
            Width = wispWidth,
            WidthCurve = wispCurve,
            DefaultColor = glowColor.Lerp(Colors.White, 0.45f),
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            Visible = false,
            ZIndex = isFinalHorizontal ? 7 : 5,
        };

        AddChild(darkPoly);
        AddChild(glowPoly);
        AddChild(corePoly);
        AddChild(wispLine);
        AddChild(flashPoly);

        _scars.Add(new ScreenSlashScar
        {
            SpinePoints = spine,
            SpineNormals = normals,
            RoughnessUpper = roughUpper,
            RoughnessLower = roughLower,
            WispPoints = wispPts,
            FlashPoly = flashPoly,
            ScarDarkPoly = darkPoly,
            ScarGlowPoly = glowPoly,
            ScarCorePoly = corePoly,
            WispLine = wispLine,
            GlowColor = glowColor,
            PeakU = peakU,
            FlashHalfWidth = flashHalfWidth,
            DarkHalfWidth = darkHalfWidth,
            GlowHalfWidth = glowHalfWidth,
            CoreHalfWidth = coreHalfWidth,
            WispWidth = wispWidth,
            IsFinalHorizontal = isFinalHorizontal,
            Age = 0f,
            PhaseOffset = VarietyVfxMath.RandRange(0f, Mathf.Tau),
        });
    }

    private static Vector2 EvalQuadBezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        var inv = 1f - t;
        return inv * inv * p0 + 2f * inv * t * p1 + t * t * p2;
    }

    private static Vector2 EvalQuadBezierTangent(Vector2 p0, Vector2 p1, Vector2 p2, float t) =>
        2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1);

    /// <summary>
    /// 柳叶/居合武士刀宽窄包络：u=0 与 u=1 严格为 0（极致针尖），在 peakU（穿过目标处）最宽厚饱满。
    /// </summary>
    private static float EvalTaperEnvelope(float u, float peakU, float power)
    {
        if (u <= 0f || u >= 1f)
            return 0f;

        float remapped;
        if (u <= peakU)
            remapped = (u / Mathf.Max(0.05f, peakU)) * 0.5f;
        else
            remapped = 0.5f + ((u - peakU) / Mathf.Max(0.05f, 1f - peakU)) * 0.5f;

        var s = Mathf.Sin(Mathf.Clamp(remapped, 0f, 1f) * Mathf.Pi);
        return Mathf.Pow(s, power);
    }

    /// <summary>
    /// 按给定最大进度 maxIdx 生成两端针尖、中间饱满、边缘带手绘有机起伏的闭合刀锋多边形。
    /// </summary>
    private static Vector2[] BuildTaperedBladePolygon(
        ScreenSlashScar s,
        int maxIdx,
        float halfWidth,
        float taperPower,
        bool asymmetricSlash,
        bool applyRoughness)
    {
        if (maxIdx < 2)
            return [];

        var vertCount = (maxIdx + 1) * 2;
        var poly = new Vector2[vertCount];
        for (var i = 0; i <= maxIdx; i++)
        {
            // 按当前已挥出的局部进度 [0..1] 计算针尖，使划出过程中的刀尖永远像真实剑锋一样锐利
            var uGlobal = i / (float)CurveSampleCount;
            var uLocal = i / (float)maxIdx;
            var env = EvalTaperEnvelope(uLocal, Mathf.Lerp(0.55f, s.PeakU, maxIdx / (float)CurveSampleCount), taperPower);

            var upperScale = (asymmetricSlash ? 1.18f : 1.0f) * (applyRoughness ? s.RoughnessUpper[i] : 1f);
            var lowerScale = (asymmetricSlash ? 0.78f : 1.0f) * (applyRoughness ? s.RoughnessLower[i] : 1f);
            // 靠近屏幕两头略缩，保证即便划满整段也严格针尖收尾
            var endClamp = Mathf.Sin(uGlobal * Mathf.Pi);
            var w = halfWidth * env * Mathf.Lerp(0.65f, 1f, endClamp);

            var pt = s.SpinePoints[i];
            var n = s.SpineNormals[i];
            poly[i] = pt + n * (w * upperScale);
            poly[vertCount - 1 - i] = pt - n * (w * lowerScale);
        }

        return poly;
    }

    private void SpawnTargetHitSpark(Vector2 worldTargetPos, Color tintCol, bool isFinal)
    {
        if (GetParent() is not Node parent)
            return;

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = isFinal ? 0.28f : 0.24f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = isFinal ? 0.34f : 0.34f,
                StartScale = Vector2.One * (isFinal ? 1.50f : 0.88f),
                EndScale = Vector2.One * (isFinal ? 0.45f : 0.28f),
                StartRotationDeg = isFinal ? 0f : VarietyVfxMath.RandRange(-16f, 16f),
                EndRotationDeg = isFinal ? 0f : VarietyVfxMath.RandRange(-16f, 16f),
                StartColor = Colors.White,
                EndColor = tintCol,
                PeakAlpha = 0.98f,
                ZOrder = 9,
            },
            new()
            {
                TexturePath = isFinal ? AlchemyStarsAttackVfxAssets.SpaceShatter : AlchemyStarsAttackVfxAssets.RadialShatter,
                Duration = isFinal ? 0.32f : 0.28f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = isFinal ? 0.40f : 0.40f,
                StartScale = Vector2.One * (isFinal ? 0.50f : 0.32f),
                EndScale = Vector2.One * (isFinal ? 1.38f : 0.78f),
                StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                EndRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                StartColor = Colors.White,
                EndColor = tintCol,
                PeakAlpha = isFinal ? 0.94f : 0.84f,
                ZOrder = 8,
            },
        };

        if (isFinal)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.36f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.38f,
                StartScale = Vector2.One * 0.18f,
                EndScale = Vector2.One * 1.42f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#DCE6F0"),
                PeakAlpha = 0.90f,
                ZOrder = 7,
            });
        }

        var spark = new AlchemyStarsAttackVfxNode
        {
            GlobalPosition = worldTargetPos,
            ZIndex = ZIndex + 2,
        };
        spark.Configure(layers);
        parent.AddChildSafely(spark);
    }

    private void SpawnSlashPetals(Vector2 worldTargetPos, Vector2 slashDir, int count, bool isFinal)
    {
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.SakuraPetalsSheet);
        if (tex == null)
            return;

        var localOrigin = ToLocal(worldTargetPos);
        var perp = new Vector2(-slashDir.Y, slashDir.X);
        for (var i = 0; i < count; i++)
        {
            var along = VarietyVfxMath.RandRange(-160f, 160f);
            var side = VarietyVfxMath.RandRange(-42f, 42f);
            var sc = isFinal ? VarietyVfxMath.RandRange(0.32f, 0.58f) : VarietyVfxMath.RandRange(0.24f, 0.42f);
            var col = isFinal
                ? (i % 3 == 0 ? Color.FromHtml("#FF72AD") : Colors.White)
                : Color.FromHtml("#FFBCD8");

            var sprite = new Sprite2D
            {
                Texture = tex,
                Centered = true,
                Hframes = 2,
                Vframes = 2,
                Frame = i % 4,
                Position = localOrigin + slashDir * along + perp * side,
                Scale = Vector2.One * sc,
                RotationDegrees = VarietyVfxMath.RandRange(0f, 360f),
                Modulate = col,
                ZIndex = 10,
            };
            AddChild(sprite);

            var speed = isFinal ? VarietyVfxMath.RandRange(240f, 520f) : VarietyVfxMath.RandRange(140f, 320f);
            var vel = slashDir * speed + perp * VarietyVfxMath.RandRange(-180f, 180f) + new Vector2(0f, -45f);
            _petals.Add(new SlowMoPetal
            {
                Sprite = sprite,
                Velocity = vel,
                SwayAmplitude = VarietyVfxMath.RandRange(18f, 44f),
                SwayFreq = VarietyVfxMath.RandRange(4.0f, 7.5f),
                SwayPhase = VarietyVfxMath.RandRange(0f, Mathf.Tau),
                SpinDegPerSec = VarietyVfxMath.RandRange(140f, 360f) * (GD.Randf() > 0.5f ? 1f : -1f),
                Lifetime = isFinal ? VarietyVfxMath.RandRange(0.75f, 1.05f) : VarietyVfxMath.RandRange(0.45f, 0.72f),
                BaseAlpha = 0.94f,
                AffectedByBulletTime = isFinal,
            });
        }
    }

    /// <summary>
    /// 沿着最后一刀的横向挥刀方向（左 → 右），在全屏飘起大量错落的绯樱花瓣风暴。
    /// </summary>
    private void SpawnFinalSakuraStorm(Vector2 viewport, float slashWorldY)
    {
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.SakuraPetalsSheet);
        if (tex == null)
            return;

        const int petalCount = 44;
        for (var i = 0; i < petalCount; i++)
        {
            // 按挥刀方向（从左到右）铺满整条横斩风带，并伴随由左至右的微错峰生成，宛如刀风一路卷起樱吹雪
            var laneFrac = (i + VarietyVfxMath.RandRange(0f, 0.85f)) / petalCount;
            var worldX = Mathf.Lerp(-viewport.X * 0.04f, viewport.X * 0.96f, laneFrac);
            // 75% 紧贴横斩主风带，25% 扩散到上下全屏形成纵深感
            var ySpread = i % 4 == 0
                ? VarietyVfxMath.RandRange(-viewport.Y * 0.36f, viewport.Y * 0.36f)
                : VarietyVfxMath.RandRange(-135f, 135f);
            var worldPos = new Vector2(worldX, Mathf.Clamp(slashWorldY + ySpread, 40f, viewport.Y - 40f));

            // 远中近三层尺寸与速度，营造唯美纵深樱吹雪
            var depthTier = i % 3;
            var sc = depthTier switch
            {
                0 => VarietyVfxMath.RandRange(0.24f, 0.38f), // 远景细瓣
                1 => VarietyVfxMath.RandRange(0.40f, 0.56f), // 中景主瓣
                _ => VarietyVfxMath.RandRange(0.58f, 0.78f), // 近景大瓣
            };
            var col = (i % 5) switch
            {
                0 => Color.FromHtml("#FF6EA8"),
                1 => Color.FromHtml("#FFA6CC"),
                2 => Color.FromHtml("#FFD4E8"),
                3 => Color.FromHtml("#FFF2F8"),
                _ => Color.FromHtml("#FF88BC"),
            };

            var delay = laneFrac * 0.14f + VarietyVfxMath.RandRange(0f, 0.05f);
            var sprite = new Sprite2D
            {
                Texture = tex,
                Centered = true,
                Hframes = 2,
                Vframes = 2,
                Frame = i % 4,
                Position = ToLocal(worldPos),
                Scale = Vector2.One * sc,
                RotationDegrees = VarietyVfxMath.RandRange(0f, 360f),
                Modulate = new Color(col.R, col.G, col.B, 0f),
                Visible = delay <= 0.001f,
                ZIndex = 10 + depthTier,
            };
            AddChild(sprite);

            // 严格沿最后一刀的横向方向（向右为主，伴轻微上扬/飘落摇曳）飞舞
            var vx = depthTier switch
            {
                0 => VarietyVfxMath.RandRange(240f, 400f),
                1 => VarietyVfxMath.RandRange(380f, 620f),
                _ => VarietyVfxMath.RandRange(540f, 820f),
            };
            var vy = VarietyVfxMath.RandRange(-95f, 75f);

            _petals.Add(new SlowMoPetal
            {
                Sprite = sprite,
                Velocity = new Vector2(vx, vy),
                SwayAmplitude = VarietyVfxMath.RandRange(28f, 76f),
                SwayFreq = VarietyVfxMath.RandRange(3.6f, 6.8f),
                SwayPhase = VarietyVfxMath.RandRange(0f, Mathf.Tau),
                SpinDegPerSec = VarietyVfxMath.RandRange(150f, 400f) * (i % 2 == 0 ? 1f : -1f),
                Lifetime = VarietyVfxMath.RandRange(0.95f, 1.38f),
                BaseAlpha = depthTier == 0 ? 0.78f : 0.96f,
                AffectedByBulletTime = true,
                Delay = delay,
            });
        }
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        var realDt = VarietyVfxMath.RealDelta(delta);
        _aliveRealSeconds += realDt;
        if (_aliveRealSeconds >= MaxSafetyLifetimeSeconds)
        {
            ForceDestroyImmediate();
            return;
        }

        SyncFilterRectBounds();

        // 计算子弹时间缓滞系数（0.09x 极慢停滞 → 指数恢复至 1.0x）
        var simScale = 1f;
        if (_bulletTimeActive)
        {
            _bulletTimeElapsed += realDt;
            if (_bulletTimeElapsed < BulletTimeHoldSeconds)
            {
                simScale = 0.09f;
            }
            else if (_bulletTimeElapsed < BulletTimeHoldSeconds + BulletTimeRecoverSeconds)
            {
                var p = (_bulletTimeElapsed - BulletTimeHoldSeconds) / BulletTimeRecoverSeconds;
                simScale = Mathf.Lerp(0.09f, 1.0f, p * p);
            }
            else
            {
                _bulletTimeActive = false;
                simScale = 1.0f;
            }
        }

        // 更新屏幕滤镜参数
        if (_fadingOut)
        {
            _fadeElapsed += realDt;
            var t = Mathf.Clamp(_fadeElapsed / _fadeDuration, 0f, 1f);
            // 缓慢淡出采用柔和缓出曲线，让黑白水墨世界优雅地褪回彩色
            var inv = _keepPetalsBrightDuringFade
                ? 1f - VarietyVfxMath.EaseOutCubic(t)
                : 1f - t * t;
            _globalAlpha = _keepPetalsBrightDuringFade ? 1f : inv;
            _desat = _fadeStartDesat * inv;
            _bw = _fadeStartBw * inv;
            _vignette = _fadeStartVignette * inv;
            _splitShift = _fadeStartSplitShift * Mathf.Max(0f, 1f - t * 4f);
            _invertFlash = 0f;

            // 滤镜淡完且樱花全部飘散后再销毁节点，绝不拦腰截断满屏樱花
            if (t >= 1f && (!_keepPetalsBrightDuringFade || _petals.Count == 0))
            {
                ForceDestroyImmediate();
                return;
            }
        }
        else
        {
            if (_desatLerpDuration > 0f && _desatLerpElapsed < _desatLerpDuration)
            {
                _desatLerpElapsed = Mathf.Min(_desatLerpDuration, _desatLerpElapsed + realDt);
                var p = VarietyVfxMath.EaseOutCubic(_desatLerpElapsed / _desatLerpDuration);
                _desat = Mathf.Lerp(_desatStart, _desatTarget, p);
            }
            else
            {
                _desat = Mathf.MoveToward(_desat, _desatTarget, realDt * 4f);
            }

            _bw = Mathf.MoveToward(_bw, _bwTarget, realDt * 14f);
            _vignette = Mathf.MoveToward(_vignette, _vignetteTarget, realDt * 3.2f);
            _invertFlash = Mathf.MoveToward(_invertFlash, 0f, realDt * 18f);
            _splitShift = Mathf.MoveToward(_splitShift, _splitShiftTarget, realDt * 0.055f);
        }

        ApplyFilterUniforms();
        UpdateScars(realDt, simScale);
        UpdatePetals(realDt, simScale);
    }

    private void SyncFilterRectBounds()
    {
        if (_filterRect == null)
            return;

        var viewport = GetViewportRect().Size;
        if (viewport.X <= 1f || viewport.Y <= 1f)
            viewport = new Vector2(1920f, 1080f);

        const float pad = 260f;
        var topLeft = ToLocal(Vector2.Zero) - new Vector2(pad, pad);
        _filterRect.Position = topLeft;
        _filterRect.Size = viewport + new Vector2(pad * 2f, pad * 2f);
    }

    private void ApplyFilterUniforms()
    {
        if (_filterRect == null || _filterMat == null)
            return;

        var active = _desat > 0.001f || _bw > 0.001f || _invertFlash > 0.001f || _vignette > 0.001f || Math.Abs(_splitShift) > 0.00005f;
        _filterRect.Visible = active;
        if (!active)
            return;

        _filterMat.SetShaderParameter("desaturate", _desat);
        _filterMat.SetShaderParameter("bw_amount", _bw);
        _filterMat.SetShaderParameter("invert_flash", _invertFlash);
        _filterMat.SetShaderParameter("vignette", _vignette);
        _filterMat.SetShaderParameter("split_y", _splitY);
        _filterMat.SetShaderParameter("split_shift", _splitShift);
    }

    private void UpdateScars(float realDt, float simScale)
    {
        for (var i = _scars.Count - 1; i >= 0; i--)
        {
            var s = _scars[i];

            // 1) 最后一刀砍出时触发的旧刀痕立刻淡出；以及最后一刀自身在 0.07s 划过后立刻进入迅速淡出（告别呆板停滞！）
            if (s.IsFinalHorizontal && !s.QuickFading && s.Age >= 0.075f)
            {
                s.QuickFading = true;
                s.QuickFadeElapsed = 0f;
                s.QuickFadeDuration = 0.20f;
            }

            var scarFadeAlpha = 1f;
            var scarShrink = 1f;
            if (s.QuickFading)
            {
                s.QuickFadeElapsed += realDt;
                var qt = Mathf.Clamp(s.QuickFadeElapsed / Mathf.Max(0.05f, s.QuickFadeDuration), 0f, 1f);
                scarFadeAlpha = 1f - qt * qt;
                scarShrink = Mathf.Lerp(1f, 0.25f, qt);
                if (qt >= 1f)
                {
                    s.FlashPoly.QueueFreeSafely();
                    s.ScarDarkPoly.QueueFreeSafely();
                    s.ScarGlowPoly.QueueFreeSafely();
                    s.ScarCorePoly.QueueFreeSafely();
                    s.WispLine.QueueFreeSafely();
                    _scars.RemoveAt(i);
                    continue;
                }
            }

            // 最后一刀划屏本身保持干脆利落（轻微缓滞 0.55x 而非死僵停住），让它迅速劈开并迅速收刃
            var dt = s.IsFinalHorizontal && s.Age >= 0.040f ? realDt * Mathf.Lerp(simScale, 1f, 0.65f) : realDt;
            s.Age += dt;

            var drawDur = s.IsFinalHorizontal ? 0.075f : 0.055f;
            var flashTotal = s.IsFinalHorizontal ? 0.19f : 0.17f;
            var drawT = Mathf.Clamp(s.Age / drawDur, 0f, 1f);
            var easedDraw = VarietyVfxMath.EaseOutCubic(drawT);

            var maxIdx = Mathf.Clamp((int)Mathf.Round(easedDraw * CurveSampleCount), 2, CurveSampleCount);
            var combinedAlpha = _globalAlpha * scarFadeAlpha;

            // 瞬间斩屏柳叶刀光（动态收窄消失）
            if (s.Age < flashTotal)
            {
                var ft = s.Age / flashTotal;
                var flashAlpha = ft < 0.22f ? 1f : 1f - Mathf.Pow((ft - 0.22f) / 0.78f, 1.55f);
                var flashW = s.FlashHalfWidth * Mathf.Lerp(1.18f, 0.10f, ft);
                s.FlashPoly.Visible = true;
                s.FlashPoly.Polygon = BuildTaperedBladePolygon(s, maxIdx, flashW, taperPower: 1.45f, asymmetricSlash: true, applyRoughness: false);
                s.FlashPoly.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(flashAlpha * combinedAlpha, 0f, 1f));
            }
            else
            {
                s.FlashPoly.Visible = false;
            }

            // 拟真弧形刀痕主体
            var breath = 0.90f + 0.10f * Mathf.Sin(_aliveRealSeconds * 9.0f + s.PhaseOffset);
            var fadeFrac = _fadingOut && !_keepPetalsBrightDuringFade ? Mathf.Clamp(_fadeElapsed / _fadeDuration, 0f, 1f) : 0f;

            if (maxIdx != s.LastBuiltStep || s.QuickFading || fadeFrac > 0f)
            {
                s.LastBuiltStep = maxIdx;
                var darkW = s.DarkHalfWidth * scarShrink * (1f - fadeFrac * 0.45f);
                var glowW = s.GlowHalfWidth * Mathf.Lerp(1f, 0.45f, 1f - scarShrink) * Mathf.Lerp(1f, 1.35f, fadeFrac);
                var coreW = s.CoreHalfWidth * scarShrink * (1f - fadeFrac * 0.35f);

                s.ScarDarkPoly.Polygon = BuildTaperedBladePolygon(s, maxIdx, darkW, taperPower: 1.75f, asymmetricSlash: true, applyRoughness: true);
                s.ScarGlowPoly.Polygon = BuildTaperedBladePolygon(s, maxIdx, glowW, taperPower: 1.55f, asymmetricSlash: true, applyRoughness: true);
                s.ScarCorePoly.Polygon = BuildTaperedBladePolygon(s, maxIdx, coreW, taperPower: 2.05f, asymmetricSlash: false, applyRoughness: false);

                if (maxIdx >= (int)(CurveSampleCount * 0.28f))
                {
                    var wispCount = Mathf.Clamp((int)((easedDraw - 0.14f) / 0.72f * s.WispPoints.Length), 2, s.WispPoints.Length);
                    if (wispCount >= 2)
                    {
                        var slice = new Vector2[wispCount];
                        Array.Copy(s.WispPoints, slice, wispCount);
                        s.WispLine.Visible = true;
                        s.WispLine.Points = slice;
                    }
                }
            }

            var glowCol = _bw > 0.5f
                ? s.GlowColor.Lerp(Colors.White, 0.78f)
                : s.GlowColor;

            s.ScarDarkPoly.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(0.95f * combinedAlpha, 0f, 1f));
            s.ScarGlowPoly.Modulate = new Color(glowCol.R, glowCol.G, glowCol.B, Mathf.Clamp(0.84f * breath * combinedAlpha, 0f, 1f));
            s.ScarCorePoly.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(0.96f * combinedAlpha, 0f, 1f));
            s.WispLine.Width = s.WispWidth * scarShrink;
            s.WispLine.Modulate = new Color(glowCol.R, glowCol.G, glowCol.B, Mathf.Clamp(0.72f * breath * combinedAlpha, 0f, 1f));
        }
    }

    private void UpdatePetals(float realDt, float simScale)
    {
        for (var i = _petals.Count - 1; i >= 0; i--)
        {
            var p = _petals[i];
            if (p.Delay > 0f)
            {
                p.Delay -= realDt;
                if (p.Delay > 0f)
                    continue;
                p.Sprite.Visible = true;
            }

            // 樱花在子弹时间短暂缓滞后顺风恢复流畅飘舞，展现唯美樱吹雪
            var dt = p.AffectedByBulletTime ? realDt * Mathf.Lerp(simScale, 1f, 0.22f) : realDt;
            p.Age += dt;
            if (p.Age >= p.Lifetime)
            {
                p.Sprite.QueueFreeSafely();
                _petals.RemoveAt(i);
                continue;
            }

            var t = p.Age / p.Lifetime;
            var drag = Mathf.Lerp(1f, 0.34f, t);
            var swayY = Mathf.Sin(p.Age * p.SwayFreq + p.SwayPhase) * p.SwayAmplitude;
            p.Sprite.Position += (p.Velocity * drag + new Vector2(0f, swayY)) * dt;
            p.Sprite.RotationDegrees += p.SpinDegPerSec * dt;

            var alpha = t < 0.12f ? (t / 0.12f) : (t > 0.60f ? 1f - Mathf.Pow((t - 0.60f) / 0.40f, 2f) : 1f);
            var stageAlpha = _keepPetalsBrightDuringFade ? 1f : _globalAlpha;
            p.Sprite.Modulate = new Color(p.Sprite.Modulate.R, p.Sprite.Modulate.G, p.Sprite.Modulate.B, Mathf.Clamp(alpha * p.BaseAlpha * stageAlpha, 0f, 1f));
        }
    }
}
