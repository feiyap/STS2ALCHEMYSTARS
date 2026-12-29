using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace AlchemyStars.Vfx;

/// <summary>
/// 跨战场流动能量光束 / 连锁雷链 / 贯穿射线节点（起点到终点自动拉伸旋转并高速滚动流光）。
/// </summary>
public partial class AlchemyStarsBeamVfxNode : Node2D
{
    private readonly List<(Sprite2D Sprite, ShaderMaterial Mat, float BaseScaleY, float PeakAlpha, Color StartCol, Color EndCol)> _beams = [];
    private Sprite2D? _startGlow;
    private Sprite2D? _endFlare;
    private Sprite2D? _endRing;
    private Color _accentColor = Colors.White;
    private float _duration = 0.34f;
    private float _extendTime = 0.09f;
    private float _elapsed;
    private bool _freed;

    internal void Configure(
        Vector2 startPos,
        Vector2 endPos,
        string primaryTexturePath,
        Color primaryColor,
        Color coreColor,
        float beamThickness = 110f,
        float duration = 0.34f,
        float scrollSpeed = 3.8f,
        bool showEndImpact = true)
    {
        GlobalPosition = startPos;
        var delta = endPos - startPos;
        var distance = Mathf.Max(delta.Length(), 40f);
        Rotation = delta.Angle();
        _duration = Mathf.Max(0.24f, duration);
        _extendTime = Mathf.Min(0.11f, _duration * 0.24f);
        _accentColor = primaryColor;

        var repeatX = Mathf.Clamp(distance / 280f, 1.0f, 4.2f);
        AddBeamLayer(primaryTexturePath, distance, beamThickness, scrollSpeed, repeatX, primaryColor, coreColor, 0.92f, 1);
        AddBeamLayer(AlchemyStarsAttackVfxAssets.BeamEnergy, distance, beamThickness * 0.44f, scrollSpeed * 1.35f, repeatX * 1.2f, Colors.White, coreColor, 0.88f, 2);

        // 起点蓄力光晕
        var glowTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.GlowSoft);
        if (glowTex != null)
        {
            _startGlow = new Sprite2D
            {
                Texture = glowTex,
                Centered = true,
                Position = Vector2.Zero,
                Scale = Vector2.One * 0.28f,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Modulate = new Color(primaryColor.R, primaryColor.G, primaryColor.B, 0f),
                ZIndex = 3,
            };
            AddChild(_startGlow);
        }

        if (showEndImpact)
        {
            var flareTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.DiamondFlare);
            if (flareTex != null)
            {
                _endFlare = new Sprite2D
                {
                    Texture = flareTex,
                    Centered = true,
                    Position = new Vector2(distance, 0f),
                    Scale = Vector2.One * 0.35f,
                    Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                    Modulate = new Color(coreColor.R, coreColor.G, coreColor.B, 0f),
                    ZIndex = 4,
                };
                AddChild(_endFlare);
            }

            var ringTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.RingHd);
            if (ringTex != null)
            {
                _endRing = new Sprite2D
                {
                    Texture = ringTex,
                    Centered = true,
                    Position = new Vector2(distance, 0f),
                    Scale = Vector2.One * 0.12f,
                    Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                    Modulate = new Color(primaryColor.R, primaryColor.G, primaryColor.B, 0f),
                    ZIndex = 3,
                };
                AddChild(_endRing);
            }
        }
    }

    private void AddBeamLayer(
        string texturePath,
        float distance,
        float thickness,
        float scrollSpeed,
        float repeatX,
        Color startCol,
        Color endCol,
        float peakAlpha,
        int zOrder)
    {
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(texturePath);
        if (tex == null)
            return;

        var texSize = tex.GetSize();
        if (texSize.X <= 0f || texSize.Y <= 0f)
            return;

        var mat = AlchemyStarsAttackVfxAssets.CreateBeamMaterial(scrollSpeed, repeatX, 0.10f);
        var scaleX = distance / texSize.X;
        var scaleY = thickness / texSize.Y;

        var sprite = new Sprite2D
        {
            Texture = tex,
            Centered = false,
            Offset = new Vector2(0f, -texSize.Y * 0.5f),
            Scale = new Vector2(scaleX, scaleY * 0.2f),
            Material = mat,
            Modulate = new Color(startCol.R, startCol.G, startCol.B, 0f),
            ZIndex = zOrder,
        };
        AddChild(sprite);
        _beams.Add((sprite, mat, scaleY, peakAlpha, startCol, endCol));
    }

    public override void _Ready()
    {
        if (_beams.Count == 0)
        {
            ReleaseSelf();
            return;
        }

        UpdateFrame(0f);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        var scale = Engine.TimeScale > 0.01 ? Engine.TimeScale : 1.0;
        _elapsed += (float)Math.Clamp(delta / scale, 0.001, 0.05);
        UpdateFrame(_elapsed);
        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void UpdateFrame(float time)
    {
        var t = Mathf.Clamp(time / _duration, 0f, 1f);
        var extendT = Mathf.Clamp(time / Mathf.Max(0.01f, _extendTime), 0f, 1f);
        var head = 1f - Mathf.Pow(1f - extendT, 2f);

        float widthFactor;
        float alpha;
        if (t < 0.18f)
        {
            var p = t / 0.18f;
            widthFactor = Mathf.Lerp(0.35f, 1.15f, 1f - Mathf.Pow(1f - p, 2f));
            alpha = p;
        }
        else if (t < 0.52f)
        {
            var p = (t - 0.18f) / 0.34f;
            widthFactor = Mathf.Lerp(1.15f, 0.92f, p);
            alpha = 1f;
        }
        else
        {
            var p = (t - 0.52f) / 0.48f;
            widthFactor = Mathf.Lerp(0.92f, 0.08f, p * p);
            alpha = 1f - p * p;
        }

        for (var i = 0; i < _beams.Count; i++)
        {
            var (sprite, mat, baseScaleY, peakAlpha, startCol, endCol) = _beams[i];
            mat.SetShaderParameter("head_progress", head * 1.15f);
            sprite.Scale = new Vector2(sprite.Scale.X, baseScaleY * widthFactor);
            var col = startCol.Lerp(endCol, t);
            sprite.Modulate = new Color(col.R, col.G, col.B, Mathf.Clamp(alpha * peakAlpha, 0f, 1f));
        }

        if (_startGlow != null)
        {
            var sgAlpha = Mathf.Clamp(alpha * 0.72f, 0f, 1f);
            _startGlow.Scale = Vector2.One * Mathf.Lerp(0.24f, 0.46f, 1f - Mathf.Pow(1f - t, 3f));
            _startGlow.Modulate = new Color(_accentColor.R, _accentColor.G, _accentColor.B, sgAlpha);
        }

        if (_endFlare != null)
        {
            var hitT = Mathf.Clamp((time - _extendTime * 0.6f) / Mathf.Max(0.05f, _duration - _extendTime * 0.6f), 0f, 1f);
            var efAlpha = hitT <= 0f ? 0f : (hitT < 0.18f ? hitT / 0.18f : 1f - Mathf.Pow((hitT - 0.18f) / 0.82f, 2f));
            _endFlare.Scale = Vector2.One * Mathf.Lerp(0.42f, 0.16f, hitT);
            _endFlare.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(efAlpha * 0.88f, 0f, 1f));
        }

        if (_endRing != null)
        {
            var hitT = Mathf.Clamp((time - _extendTime * 0.6f) / Mathf.Max(0.05f, _duration - _extendTime * 0.6f), 0f, 1f);
            var erAlpha = hitT <= 0f ? 0f : (1f - hitT) * (1f - hitT);
            _endRing.Scale = Vector2.One * Mathf.Lerp(0.14f, 0.62f, 1f - Mathf.Pow(1f - hitT, 3f));
            _endRing.Modulate = new Color(_accentColor.R, _accentColor.G, _accentColor.B, Mathf.Clamp(erAlpha * 0.75f, 0f, 1f));
        }
    }

    private void ReleaseSelf()
    {
        if (_freed)
            return;

        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 极坐标弯曲弧形月牙大斩节点（支持单道 210° 月牙斩或 X 型双月交错大斩）。
/// </summary>
public partial class AlchemyStarsArcSlashVfxNode : Node2D
{
    private sealed class ArcLayer
    {
        public required Sprite2D Sprite { get; init; }
        public required ShaderMaterial Mat { get; init; }
        public required float BaseScaleX { get; init; }
        public required float BaseScaleY { get; init; }
        public required float Delay { get; init; }
        public required float Duration { get; init; }
        public required float StartScale { get; init; }
        public required float EndScale { get; init; }
        public required Color StartColor { get; init; }
        public required Color EndColor { get; init; }
        public required float PeakAlpha { get; init; }
    }

    private readonly List<ArcLayer> _arcs = [];
    private float _elapsed;
    private float _totalLifetime;
    private bool _freed;

    internal void AddArc(
        Color startColor,
        Color endColor,
        float radiusPx = 190f,
        float rotationDeg = -25f,
        bool reverse = false,
        float delay = 0f,
        float duration = 0.46f,
        float arcSpanDeg = 215f,
        float innerRadius = 0.18f,
        float peakAlpha = 0.96f,
        bool softOuter = false)
    {
        var texPath = softOuter
            ? AlchemyStarsAttackVfxAssets.ArcSlashSoft
            : AlchemyStarsAttackVfxAssets.ArcSlashHd;
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(texPath);
        if (tex == null)
            return;

        var texSize = tex.GetSize();
        if (texSize.X <= 0f || texSize.Y <= 0f)
            return;

        // 极坐标 Shader 要求正方形渲染区域，按半径统一缩放成正方形。
        var diameter = radiusPx * 2f;
        var baseScaleX = diameter / texSize.X;
        var baseScaleY = diameter / texSize.Y;

        var mat = AlchemyStarsAttackVfxAssets.CreatePolarArcMaterial(arcSpanDeg, innerRadius, 0.49f, reverse);
        var sprite = new Sprite2D
        {
            Texture = tex,
            Centered = true,
            RotationDegrees = rotationDeg,
            Scale = new Vector2(baseScaleX * 0.85f, baseScaleY * 0.85f),
            Material = mat,
            Visible = delay <= 0f,
            Modulate = new Color(startColor.R, startColor.G, startColor.B, 0f),
            ZIndex = softOuter ? 2 : 3,
        };
        AddChild(sprite);

        _arcs.Add(new ArcLayer
        {
            Sprite = sprite,
            Mat = mat,
            BaseScaleX = baseScaleX,
            BaseScaleY = baseScaleY,
            Delay = delay,
            Duration = Mathf.Max(0.42f, duration),
            StartScale = 0.86f,
            EndScale = 1.12f,
            StartColor = startColor,
            EndColor = endColor,
            PeakAlpha = peakAlpha,
        });

        var end = delay + duration;
        if (end > _totalLifetime)
            _totalLifetime = end;
    }

    public override void _Ready()
    {
        if (_arcs.Count == 0)
        {
            ReleaseSelf();
            return;
        }

        UpdateArcs(0f);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        var scale = Engine.TimeScale > 0.01 ? Engine.TimeScale : 1.0;
        _elapsed += (float)Math.Clamp(delta / scale, 0.001, 0.05);
        UpdateArcs(_elapsed);
        if (_elapsed >= _totalLifetime)
            ReleaseSelf();
    }

    private void UpdateArcs(float time)
    {
        for (var i = 0; i < _arcs.Count; i++)
        {
            var arc = _arcs[i];
            var local = time - arc.Delay;
            if (local < 0f || local >= arc.Duration)
            {
                arc.Sprite.Visible = false;
                continue;
            }

            arc.Sprite.Visible = true;
            var t = Mathf.Clamp(local / arc.Duration, 0f, 1f);

            // 前 50% 利落挥开整道 215° 大月牙，后 50% 完整光弧滞留发光并优雅收尾消散，杜绝一帧闪过。
            float sweep;
            float trail;
            float alpha;
            if (t < 0.48f)
            {
                var p = t / 0.48f;
                var slashEase = 1f - Mathf.Pow(1f - p, 2f);
                sweep = Mathf.Lerp(0.18f, 1.08f, slashEase);
                trail = Mathf.Lerp(0.65f, 1.05f, slashEase);
                alpha = p < 0.18f ? p / 0.18f : 1f;
            }
            else
            {
                var p = (t - 0.48f) / 0.52f;
                sweep = Mathf.Lerp(1.08f, 1.55f, p * p);
                trail = Mathf.Lerp(1.05f, 0.55f, p);
                alpha = 1f - p * p;
            }

            arc.Mat.SetShaderParameter("sweep_progress", sweep);
            arc.Mat.SetShaderParameter("trail_length", trail);

            var eased = 1f - Mathf.Pow(1f - t, 2f);
            var sFactor = Mathf.Lerp(arc.StartScale, arc.EndScale, eased);
            arc.Sprite.Scale = new Vector2(arc.BaseScaleX * sFactor, arc.BaseScaleY * sFactor);

            var col = arc.StartColor.Lerp(arc.EndColor, t);
            arc.Sprite.Modulate = new Color(col.R, col.G, col.B, Mathf.Clamp(alpha * arc.PeakAlpha, 0f, 1f));
        }
    }

    private void ReleaseSelf()
    {
        if (_freed)
            return;

        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 白夜极光大招 Cut-in 眼神横条闪影节点（约 0.72s 真实时间运镜，支持在攻击前 await 等待播完）。
/// </summary>
public partial class AlchemyStarsCutinVfxNode : Node2D
{
    private Node2D? _bandRoot;
    private ColorRect? _bgBand;
    private ColorRect? _topEdge;
    private ColorRect? _bottomEdge;
    private Sprite2D? _speedLines;
    private Sprite2D? _portrait;
    private Sprite2D? _flare;
    private float _viewportWidth = 1920f;
    private float _elapsed;
    private const float TotalDuration = 0.72f;
    private const float ReleaseWaitRatio = 0.92f;
    private bool _freed;
    private readonly TaskCompletionSource _finishTcs = new();

    public Task WaitForFinishAsync() => _finishTcs.Task;

    internal void Configure(
        Vector2 viewportSize,
        string portraitPath,
        bool isWideStrip,
        Color primaryColor,
        Color accentColor)
    {
        _viewportWidth = Mathf.Max(viewportSize.X, 1280f);
        // 上移到屏幕 17% 高度（顶栏下方），避开居中飞出的卡牌主体。
        var bandY = viewportSize.Y * 0.17f;
        const float bandHeight = 168f;

        GlobalPosition = new Vector2(viewportSize.X * 0.5f, bandY);
        ZIndex = 40;

        _bandRoot = new Node2D { Name = "CutinBandRoot" };
        AddChild(_bandRoot);

        // 通透明亮的属性底带（避免死暗酒红）
        _bgBand = new ColorRect
        {
            Position = new Vector2(-_viewportWidth * 0.55f, -bandHeight * 0.5f),
            Size = new Vector2(_viewportWidth * 1.1f, bandHeight),
            Color = new Color(
                Mathf.Lerp(0.08f, primaryColor.R, 0.42f),
                Mathf.Lerp(0.09f, primaryColor.G, 0.42f),
                Mathf.Lerp(0.14f, primaryColor.B, 0.42f),
                0.76f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _bandRoot.AddChild(_bgBand);

        // 高速横向流动能量速度线（用流光条纹替代原椭圆斑点）
        var speedTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.BeamHelix);
        if (speedTex != null)
        {
            var sSize = speedTex.GetSize();
            var beamMat = AlchemyStarsAttackVfxAssets.CreateBeamMaterial(4.6f, 2.8f, 0.04f);
            beamMat.SetShaderParameter("head_progress", 2.0f);
            _speedLines = new Sprite2D
            {
                Texture = speedTex,
                Centered = true,
                Scale = new Vector2((_viewportWidth * 1.05f) / Mathf.Max(1f, sSize.X), (bandHeight * 0.96f) / Mathf.Max(1f, sSize.Y)),
                Material = beamMat,
                Modulate = new Color(accentColor.R, accentColor.G, accentColor.B, 0.58f),
                ZIndex = 1,
            };
            _bandRoot.AddChild(_speedLines);
        }

        // 上下高亮霓虹边线
        _topEdge = new ColorRect
        {
            Position = new Vector2(-_viewportWidth * 0.55f, -bandHeight * 0.5f),
            Size = new Vector2(_viewportWidth * 1.1f, 4f),
            Color = new Color(accentColor.R, accentColor.G, accentColor.B, 0.98f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 3,
        };
        _bottomEdge = new ColorRect
        {
            Position = new Vector2(-_viewportWidth * 0.55f, bandHeight * 0.5f - 4f),
            Size = new Vector2(_viewportWidth * 1.1f, 4f),
            Color = new Color(accentColor.R, accentColor.G, accentColor.B, 0.98f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 3,
        };
        _bandRoot.AddChild(_topEdge);
        _bandRoot.AddChild(_bottomEdge);

        // 角色斜切特写立绘（宽屏原版眼神条严格保 4:1 等比，清晰鲜明）
        var portraitTex = AlchemyStarsAttackVfxAssets.LoadTexture(portraitPath);
        if (portraitTex != null)
        {
            var pSize = portraitTex.GetSize();
            var targetHeight = bandHeight * 1.04f;
            var aspect = pSize.X / Mathf.Max(1f, pSize.Y);
            var targetWidth = isWideStrip
                ? Mathf.Min(targetHeight * aspect, _viewportWidth * 0.58f)
                : 460f;
            _portrait = new Sprite2D
            {
                Texture = portraitTex,
                Centered = true,
                Scale = new Vector2(targetWidth / Mathf.Max(1f, pSize.X), targetHeight / Mathf.Max(1f, pSize.Y)),
                Material = AlchemyStarsAttackVfxAssets.CreateCutinPortraitMaterial(isWideStrip),
                Modulate = Colors.White,
                ZIndex = 2,
            };
            _bandRoot.AddChild(_portrait);
        }

        // 切入瞬间高光十字闪光
        var flareTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.CrossFlare);
        if (flareTex != null)
        {
            _flare = new Sprite2D
            {
                Texture = flareTex,
                Centered = true,
                Position = new Vector2(210f, 0f),
                Scale = Vector2.One * 0.48f,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Modulate = new Color(accentColor.R, accentColor.G, accentColor.B, 0f),
                ZIndex = 4,
            };
            _bandRoot.AddChild(_flare);
        }
    }

    public override void _Ready()
    {
        if (_bandRoot == null)
        {
            ReleaseSelf();
            return;
        }

        UpdateCutin(0f);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        var scale = Engine.TimeScale > 0.01 ? Engine.TimeScale : 1.0;
        _elapsed += (float)Math.Clamp(delta / scale, 0.001, 0.05);
        UpdateCutin(_elapsed);
        if (_elapsed >= TotalDuration * ReleaseWaitRatio)
            _finishTcs.TrySetResult();

        if (_elapsed >= TotalDuration)
            ReleaseSelf();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        _finishTcs.TrySetResult();
    }

    private void UpdateCutin(float time)
    {
        if (_bandRoot == null)
            return;

        var t = Mathf.Clamp(time / TotalDuration, 0f, 1f);
        float bandScaleY;
        float overallAlpha;
        float portraitX;

        if (t < 0.16f)
        {
            // 0.12s 极速切入展开
            var p = t / 0.16f;
            var ease = 1f - Mathf.Pow(1f - p, 3f);
            bandScaleY = Mathf.Lerp(0.08f, 1.0f, ease);
            overallAlpha = ease;
            portraitX = Mathf.Lerp(280f, 38f, ease);
        }
        else if (t < 0.74f)
        {
            // 0.45s 清晰定格缓慢左移，让眼神特写一览无余
            var p = (t - 0.16f) / 0.58f;
            bandScaleY = 1.0f;
            overallAlpha = 1.0f;
            portraitX = Mathf.Lerp(38f, -28f, p);
        }
        else
        {
            // 0.20s 向左加速滑出收窄消散
            var p = (t - 0.74f) / 0.26f;
            var easeIn = p * p;
            bandScaleY = Mathf.Lerp(1.0f, 0.06f, easeIn);
            overallAlpha = 1f - easeIn;
            portraitX = Mathf.Lerp(-28f, -320f, easeIn);
        }

        _bandRoot.Scale = new Vector2(1f, bandScaleY);
        _bandRoot.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(overallAlpha, 0f, 1f));

        if (_portrait != null)
            _portrait.Position = new Vector2(portraitX, 0f);

        if (_flare != null)
        {
            var fAlpha = t < 0.14f ? t / 0.14f : Mathf.Max(0f, 1f - (t - 0.14f) / 0.26f);
            _flare.Position = new Vector2(portraitX + 120f, 0f);
            _flare.Scale = Vector2.One * Mathf.Lerp(0.52f, 0.24f, t);
            _flare.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(fAlpha * 0.85f, 0f, 1f));
        }
    }

    private void ReleaseSelf()
    {
        _finishTcs.TrySetResult();
        if (_freed)
            return;

        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 极光虹光 / 终极技能短暂全屏压暗聚光遮罩（0.34s 轻柔和聚光，不遮黑 UI）。
/// </summary>
public partial class AlchemyStarsScreenDimVfxNode : Node2D
{
    private ColorRect? _overlay;
    private Color _tint;
    private float _peakAlpha;
    private float _duration;
    private float _elapsed;
    private bool _freed;

    internal void Configure(Vector2 viewportSize, Color tint, float peakAlpha = 0.28f, float duration = 0.36f)
    {
        GlobalPosition = Vector2.Zero;
        ZIndex = -5;
        _tint = tint;
        _peakAlpha = peakAlpha;
        _duration = Mathf.Max(0.15f, duration);

        _overlay = new ColorRect
        {
            Position = Vector2.Zero,
            Size = viewportSize,
            Color = new Color(tint.R, tint.G, tint.B, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_overlay);
    }

    public override void _Ready()
    {
        if (_overlay == null)
        {
            ReleaseSelf();
            return;
        }
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed || _overlay == null)
            return;

        var scale = Engine.TimeScale > 0.01 ? Engine.TimeScale : 1.0;
        _elapsed += (float)Math.Clamp(delta / scale, 0.001, 0.05);
        var t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);
        var a = t < 0.22f
            ? (t / 0.22f) * _peakAlpha
            : (1f - Mathf.Pow((t - 0.22f) / 0.78f, 2f)) * _peakAlpha;
        _overlay.Color = new Color(_tint.R, _tint.G, _tint.B, Mathf.Clamp(a, 0f, 0.45f));

        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void ReleaseSelf()
    {
        if (_freed)
            return;

        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}
