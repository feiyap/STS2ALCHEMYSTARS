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
/// - 每一刀均为斜贯/横贯整屏的凌厉砍屏斩击，并在屏幕上持续残留暗墨发光刀痕；
/// - 支持平滑褪色为水墨灰阶（第 1 刀停顿后）、瞬切高对比黑白 + 反色冲击闪 + 沿横斩线上下错位撕裂（最后一刀）；
/// - 最后一刀横向斩中目标时触发原生 NHitStop 子弹时间缓滞 + 刀光/樱花同步慢动作悬停；
/// - 演出结束后统一崩散淡出还原，全路径安全兜底绝不残留滤镜。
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

    private sealed class ScreenSlashScar
    {
        public required Vector2 LocalStart { get; init; }
        public required Vector2 LocalEnd { get; init; }
        public required Vector2 LocalTarget { get; init; }
        public required Line2D FlashLine { get; init; }
        public required Line2D ScarDarkLine { get; init; }
        public required Line2D ScarGlowLine { get; init; }
        public required Line2D ScarCoreLine { get; init; }
        public required Color GlowColor { get; init; }
        public required float FlashWidth { get; init; }
        public required float DarkWidth { get; init; }
        public required float GlowWidth { get; init; }
        public required float CoreWidth { get; init; }
        public required bool IsFinalHorizontal { get; init; }
        public float Age;
        public float PhaseOffset;
    }

    private sealed class SlowMoPetal
    {
        public required Sprite2D Sprite { get; init; }
        public required Vector2 Velocity { get; init; }
        public required float SpinDegPerSec { get; init; }
        public required float Lifetime { get; init; }
        public required float BaseAlpha { get; init; }
        public required bool AffectedByBulletTime { get; init; }
        public float Age;
    }

    private static Shader? _screenShader;

    private ColorRect? _filterRect;
    private ShaderMaterial? _filterMat;
    private readonly List<ScreenSlashScar> _scars = [];
    private readonly List<SlowMoPetal> _petals = [];

    // 滤镜状态（全部用真实墙钟驱动，确保过渡平滑且不受子弹时间卡顿）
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

    // 最后一刀子弹时间缓滞计时（真实时间）
    private bool _bulletTimeActive;
    private float _bulletTimeElapsed;
    private const float BulletTimeHoldSeconds = 0.44f;
    private const float BulletTimeRecoverSeconds = 0.18f;

    // 整体收尾淡出控制
    private bool _fadingOut;
    private float _fadeElapsed;
    private float _fadeDuration = 0.28f;
    private float _globalAlpha = 1f;
    private float _fadeStartDesat;
    private float _fadeStartBw;
    private float _fadeStartVignette;
    private float _fadeStartSplitShift;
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
    /// 斩出一道斜贯全屏的居合砍屏斩击，并在屏幕上永久残留刀痕（直到整体演出结束）。
    /// </summary>
    public void TriggerScreenSlash(Vector2 worldTargetPos, float angleDeg, bool isGrayPhase, bool strongShake = false)
    {
        if (_freed || _fadingOut)
            return;

        var viewport = GetViewportRect().Size;
        if (viewport.X <= 1f || viewport.Y <= 1f)
            viewport = new Vector2(1920f, 1080f);

        var dir = Vector2.FromAngle(Mathf.DegToRad(angleDeg));
        var halfLen = viewport.Length() * 0.95f;
        var worldStart = worldTargetPos - dir * halfLen;
        var worldEnd = worldTargetPos + dir * halfLen;

        var glowCol = isGrayPhase
            ? Color.FromHtml("#FF72AD")   // 灰阶画面上那一抹冷艳绯樱红边
            : Color.FromHtml("#FF86BA");

        AddSlashScarInternal(
            ToLocal(worldStart),
            ToLocal(worldEnd),
            ToLocal(worldTargetPos),
            glowCol,
            flashWidth: 58f,
            darkWidth: 8.5f,
            glowWidth: 20f,
            coreWidth: 3.0f,
            isFinalHorizontal: false);

        SpawnTargetHitSpark(worldTargetPos, glowCol, isFinal: false);
        SpawnSlashPetals(worldTargetPos, dir, count: isGrayPhase ? 5 : 7, isFinal: false);
        NGame.Instance?.ScreenShake(strongShake ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
    }

    /// <summary>
    /// 最后一刀：瞬间切换高对比黑白水墨 + 反色闪帧 + 严格水平横向贯屏斩过目标 + 屏幕沿刀口错位 + 子弹时间缓滞！
    /// </summary>
    public void TriggerFinalHorizontalSlash(Vector2 worldTargetPos)
    {
        if (_freed || _fadingOut)
            return;

        var viewport = GetViewportRect().Size;
        if (viewport.X <= 1f || viewport.Y <= 1f)
            viewport = new Vector2(1920f, 1080f);

        // 1) 屏幕瞬间切为高对比黑白 + 反色冲击帧 + 沿目标 Y 坐标上下错位撕裂
        _desat = 1.0f;
        _desatTarget = 1.0f;
        _bw = 1.0f;
        _bwTarget = 1.0f;
        _vignette = 1.0f;
        _vignetteTarget = 1.0f;
        _invertFlash = 0.88f;
        _splitY = Mathf.Clamp(worldTargetPos.Y / viewport.Y, 0.12f, 0.88f);
        _splitShift = 0.0125f;       // 约 24px 的清晰水平错位撕裂
        _splitShiftTarget = 0.0085f; // 子弹时间中保持清晰错位张力

        // 2) 严格水平横向贯屏一刀（左 → 右精确劈过怪物胸口）
        var halfLen = viewport.X * 1.15f;
        var worldStart = new Vector2(worldTargetPos.X - halfLen, worldTargetPos.Y);
        var worldEnd = new Vector2(worldTargetPos.X + halfLen, worldTargetPos.Y);

        AddSlashScarInternal(
            ToLocal(worldStart),
            ToLocal(worldEnd),
            ToLocal(worldTargetPos),
            Color.FromHtml("#FFFFFF"),
            flashWidth: 96f,
            darkWidth: 16f,
            glowWidth: 42f,
            coreWidth: 5.5f,
            isFinalHorizontal: true);

        // 3) 启动明显子弹时间缓滞：STS2 原生 NHitStop (0.1x 缓滞 0.6s 指数弹回) + 节点内樱花/刀光同步慢放
        _bulletTimeActive = true;
        _bulletTimeElapsed = 0f;
        NGame.Instance?.DoHitStop(ShakeStrength.TooMuch, ShakeDuration.Long);
        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal);

        // 4) 目标处高对比黑白冲击星闪 + 14 片子弹时间慢动作悬停樱花
        SpawnTargetHitSpark(worldTargetPos, Colors.White, isFinal: true);
        SpawnSlashPetals(worldTargetPos, Vector2.Right, count: 14, isFinal: true);
    }

    /// <summary>
    /// 演出结束：所有屏幕残留刀痕、错位撕裂与灰阶/黑白滤镜一齐平滑消散并销毁自身。
    /// </summary>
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

    private void AddSlashScarInternal(
        Vector2 localStart,
        Vector2 localEnd,
        Vector2 localTarget,
        Color glowColor,
        float flashWidth,
        float darkWidth,
        float glowWidth,
        float coreWidth,
        bool isFinalHorizontal)
    {
        // 笔锋宽窄曲线：屏幕边缘极细锐利，穿过怪物处最宽最有力量感
        var taperCurve = new Curve();
        taperCurve.AddPoint(new Vector2(0f, 0.22f));
        taperCurve.AddPoint(new Vector2(0.5f, 1.0f));
        taperCurve.AddPoint(new Vector2(1f, 0.22f));

        var darkLine = new Line2D
        {
            Width = darkWidth,
            WidthCurve = taperCurve,
            DefaultColor = isFinalHorizontal ? Color.FromHtml("#050507") : Color.FromHtml("#0D0A10"),
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            ZIndex = isFinalHorizontal ? 5 : 3,
        };
        var glowLine = new Line2D
        {
            Width = glowWidth,
            WidthCurve = taperCurve,
            DefaultColor = glowColor,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            ZIndex = isFinalHorizontal ? 6 : 4,
        };
        var coreLine = new Line2D
        {
            Width = coreWidth,
            WidthCurve = taperCurve,
            DefaultColor = Colors.White,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            ZIndex = isFinalHorizontal ? 7 : 5,
        };
        var flashLine = new Line2D
        {
            Width = flashWidth,
            WidthCurve = taperCurve,
            DefaultColor = Colors.White,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            ZIndex = isFinalHorizontal ? 9 : 8,
        };

        AddChild(darkLine);
        AddChild(glowLine);
        AddChild(coreLine);
        AddChild(flashLine);

        _scars.Add(new ScreenSlashScar
        {
            LocalStart = localStart,
            LocalEnd = localEnd,
            LocalTarget = localTarget,
            FlashLine = flashLine,
            ScarDarkLine = darkLine,
            ScarGlowLine = glowLine,
            ScarCoreLine = coreLine,
            GlowColor = glowColor,
            FlashWidth = flashWidth,
            DarkWidth = darkWidth,
            GlowWidth = glowWidth,
            CoreWidth = coreWidth,
            IsFinalHorizontal = isFinalHorizontal,
            Age = 0f,
            PhaseOffset = VarietyVfxMath.RandRange(0f, Mathf.Tau),
        });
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
                Duration = isFinal ? 0.56f : 0.24f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = isFinal ? 0.52f : 0.34f,
                StartScale = Vector2.One * (isFinal ? 1.55f : 0.88f),
                EndScale = Vector2.One * (isFinal ? 0.65f : 0.28f),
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
                Duration = isFinal ? 0.62f : 0.28f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = isFinal ? 0.56f : 0.40f,
                StartScale = Vector2.One * (isFinal ? 0.52f : 0.32f),
                EndScale = Vector2.One * (isFinal ? 1.48f : 0.78f),
                StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                EndRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                StartColor = Colors.White,
                EndColor = tintCol,
                PeakAlpha = isFinal ? 0.96f : 0.84f,
                ZOrder = 8,
            },
        };

        if (isFinal)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.64f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.48f,
                StartScale = Vector2.One * 0.18f,
                EndScale = Vector2.One * 1.45f,
                StartColor = Colors.White,
                EndColor = Color.FromHtml("#DCE6F0"),
                PeakAlpha = 0.92f,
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
                SpinDegPerSec = VarietyVfxMath.RandRange(140f, 360f) * (GD.Randf() > 0.5f ? 1f : -1f),
                Lifetime = isFinal ? VarietyVfxMath.RandRange(0.68f, 0.92f) : VarietyVfxMath.RandRange(0.45f, 0.72f),
                BaseAlpha = 0.94f,
                AffectedByBulletTime = isFinal,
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

        // 计算子弹时间缓滞系数（0.08x 极慢停滞 → 指数恢复至 1.0x）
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
            var inv = 1f - t * t;
            _globalAlpha = inv;
            _desat = _fadeStartDesat * inv;
            _bw = _fadeStartBw * inv;
            _vignette = _fadeStartVignette * inv;
            _splitShift = _fadeStartSplitShift * inv;
            _invertFlash = 0f;

            if (t >= 1f)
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
            _invertFlash = Mathf.MoveToward(_invertFlash, 0f, realDt * 16f); // 约 0.055s 快速反色闪退
            _splitShift = Mathf.MoveToward(_splitShift, _splitShiftTarget, realDt * 0.015f);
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
        for (var i = 0; i < _scars.Count; i++)
        {
            var s = _scars[i];
            // 最后一刀横向斩击：0..0.045s 闪电斩至怪物胸口，随后在子弹时间缓滞中缓缓劈穿右半屏幕
            var dt = s.IsFinalHorizontal && s.Age >= 0.045f ? realDt * Mathf.Lerp(simScale, 1f, 0.22f) : realDt;
            s.Age += dt;

            // 1) 瞬间斩屏闪光：前 drawDur 高速贯屏划出，随后收束成屏幕刀痕
            var drawDur = s.IsFinalHorizontal ? 0.11f : 0.050f;
            var flashTotal = s.IsFinalHorizontal ? 0.32f : 0.16f;
            var drawT = Mathf.Clamp(s.Age / drawDur, 0f, 1f);
            var easedDraw = s.IsFinalHorizontal
                ? (drawT < 0.42f ? Mathf.Lerp(0f, 0.52f, drawT / 0.42f) : Mathf.Lerp(0.52f, 1f, VarietyVfxMath.EaseOutCubic((drawT - 0.42f) / 0.58f)))
                : VarietyVfxMath.EaseOutCubic(drawT);
            var tip = s.LocalStart.Lerp(s.LocalEnd, easedDraw);
            var mid = s.LocalStart.Lerp(tip, 0.5f);

            if (s.Age < flashTotal)
            {
                s.FlashLine.Visible = true;
                s.FlashLine.Points = [s.LocalStart, mid, tip];
                var ft = s.Age / flashTotal;
                var flashAlpha = ft < 0.25f ? 1f : 1f - Mathf.Pow((ft - 0.25f) / 0.75f, 1.6f);
                s.FlashLine.Width = s.FlashWidth * Mathf.Lerp(1.18f, 0.12f, ft);
                s.FlashLine.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(flashAlpha * _globalAlpha, 0f, 1f));
            }
            else
            {
                s.FlashLine.Visible = false;
            }

            // 2) 永久屏幕残留刀痕（避免未过目标点前出现折返）
            var scarPts = easedDraw < 0.52f
                ? new[] { s.LocalStart, mid, tip }
                : new[] { s.LocalStart, s.LocalTarget, tip };
            s.ScarDarkLine.Points = scarPts;
            s.ScarGlowLine.Points = scarPts;
            s.ScarCoreLine.Points = scarPts;

            var breath = 0.88f + 0.12f * Mathf.Sin(_aliveRealSeconds * 9.5f + s.PhaseOffset);
            var finalBoost = s.IsFinalHorizontal && _bulletTimeActive ? 1.32f : 1.0f;
            // 收尾淡出时所有残留刀痕略微扩亮崩散后消失
            var fadeSpread = _fadingOut ? Mathf.Lerp(1f, 1.55f, Mathf.Clamp(_fadeElapsed / _fadeDuration, 0f, 1f)) : 1f;

            s.ScarDarkLine.Width = s.DarkWidth * finalBoost * (_fadingOut ? (1f - Mathf.Clamp(_fadeElapsed / _fadeDuration, 0f, 1f) * 0.5f) : 1f);
            s.ScarGlowLine.Width = s.GlowWidth * breath * finalBoost * fadeSpread;
            s.ScarCoreLine.Width = s.CoreWidth * finalBoost;

            // 黑白阶段将旧刀痕也统一收敛成冷冽雪白微泛绯红，让画面极具枯山水统一美感
            var glowCol = _bw > 0.5f
                ? s.GlowColor.Lerp(Colors.White, 0.78f)
                : s.GlowColor;

            s.ScarDarkLine.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(0.94f * _globalAlpha, 0f, 1f));
            s.ScarGlowLine.Modulate = new Color(glowCol.R, glowCol.G, glowCol.B, Mathf.Clamp(0.86f * breath * _globalAlpha, 0f, 1f));
            s.ScarCoreLine.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(0.96f * _globalAlpha, 0f, 1f));
        }
    }

    private void UpdatePetals(float realDt, float simScale)
    {
        for (var i = _petals.Count - 1; i >= 0; i--)
        {
            var p = _petals[i];
            var dt = p.AffectedByBulletTime ? realDt * simScale : realDt;
            p.Age += dt;
            if (p.Age >= p.Lifetime)
            {
                p.Sprite.QueueFreeSafely();
                _petals.RemoveAt(i);
                continue;
            }

            var t = p.Age / p.Lifetime;
            // 空气阻力减速 + 轻盈下落飘浮
            var drag = Mathf.Lerp(1f, 0.22f, t);
            p.Sprite.Position += p.Velocity * drag * dt;
            p.Sprite.RotationDegrees += p.SpinDegPerSec * dt;
            var alpha = t < 0.10f ? (t / 0.10f) : (t > 0.58f ? 1f - Mathf.Pow((t - 0.58f) / 0.42f, 2f) : 1f);
            p.Sprite.Modulate = new Color(p.Sprite.Modulate.R, p.Sprite.Modulate.G, p.Sprite.Modulate.B, Mathf.Clamp(alpha * p.BaseAlpha * _globalAlpha, 0f, 1f));
        }
    }
}
