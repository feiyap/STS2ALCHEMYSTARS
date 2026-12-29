using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace AlchemyStars.Vfx;

internal static class VarietyVfxMath
{
    public static float RealDelta(double delta)
    {
        var scale = Engine.TimeScale > 0.01 ? Engine.TimeScale : 1.0;
        return (float)Math.Clamp(delta / scale, 0.001, 0.05);
    }

    public static float RandRange(float min, float max) => (float)GD.RandRange(min, max);

    public static float EaseOutCubic(float t)
    {
        var inv = 1f - Mathf.Clamp(t, 0f, 1f);
        return 1f - inv * inv * inv;
    }

    public static float EaseOutBack(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var p = t - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    public static Vector2[] BuildJaggedPath(Vector2 start, Vector2 end, int segments, float jitterPx)
    {
        var pts = new Vector2[segments + 1];
        var delta = end - start;
        var len = Mathf.Max(delta.Length(), 1f);
        var perp = new Vector2(-delta.Y, delta.X) / len;
        pts[0] = start;
        pts[segments] = end;
        for (var i = 1; i < segments; i++)
        {
            var frac = i / (float)segments;
            // 两端收敛到 0，中段振幅最大，形成自然闪电折线
            var envelope = Mathf.Sin(frac * Mathf.Pi);
            var offset = RandRange(-jitterPx, jitterPx) * envelope;
            pts[i] = start.Lerp(end, frac) + perp * offset;
        }
        return pts;
    }

    public static Vector2[] BuildStarPolygon(float outerR, float innerR, int points = 5)
    {
        var verts = new Vector2[points * 2];
        for (var i = 0; i < points * 2; i++)
        {
            var r = i % 2 == 0 ? outerR : innerR;
            var ang = -Mathf.Pi * 0.5f + i * Mathf.Pi / points;
            verts[i] = new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r);
        }
        return verts;
    }
}

/// <summary>
/// 1. 动态分叉锯齿真落雷 & 高压跳电电弧节点（Line2D 多层分形折线 + 高频抖动 + 落地辐射电纹）。
/// </summary>
public partial class AlchemyStarsLightningBoltVfxNode : Node2D
{
    private sealed class BoltEntry
    {
        public required Vector2 Start { get; init; }
        public required Vector2 End { get; init; }
        public required Color OuterCol { get; init; }
        public required Color CoreCol { get; init; }
        public required float Delay { get; init; }
        public required float Duration { get; init; }
        public required float Width { get; init; }
        public required float Jitter { get; init; }
        public required int Segments { get; init; }
        public required bool SpawnGroundImpact { get; init; }
        public required Line2D OuterLine { get; init; }
        public required Line2D MidLine { get; init; }
        public required Line2D CoreLine { get; init; }
        public required List<Line2D> Branches { get; init; }
        public float NextRebuildTime;
        public bool ImpactSpawned;
    }

    private readonly List<BoltEntry> _bolts = [];
    private float _elapsed;
    private float _totalLifetime;
    private bool _freed;

    internal void AddSkyStrike(
        Vector2 targetPos,
        Color outerCol,
        Color coreCol,
        float delay = 0f,
        float duration = 0.52f,
        float width = 22f,
        float skyHeight = 620f)
    {
        var topOffset = new Vector2(VarietyVfxMath.RandRange(-115f, 115f), -skyHeight);
        AddBoltInternal(targetPos + topOffset, targetPos, outerCol, coreCol, delay, duration, width, jitter: 52f, segments: 11, branchCount: 3, spawnGround: true);
    }

    internal void AddChainArc(
        Vector2 startPos,
        Vector2 endPos,
        Color outerCol,
        Color coreCol,
        float delay = 0f,
        float duration = 0.48f,
        float width = 18f)
    {
        var dist = startPos.DistanceTo(endPos);
        var segs = Mathf.Clamp((int)(dist / 52f), 6, 13);
        var jitter = Mathf.Clamp(dist * 0.14f, 26f, 64f);
        AddBoltInternal(startPos, endPos, outerCol, coreCol, delay, duration, width, jitter, segs, branchCount: 2, spawnGround: true);
    }

    private void AddBoltInternal(
        Vector2 start,
        Vector2 end,
        Color outerCol,
        Color coreCol,
        float delay,
        float duration,
        float width,
        float jitter,
        int segments,
        int branchCount,
        bool spawnGround)
    {
        var outer = CreateLine(width * 2.5f, outerCol, 3);
        var mid = CreateLine(width * 1.15f, outerCol.Lerp(Colors.White, 0.35f), 4);
        var core = CreateLine(width * 0.42f, coreCol, 5);
        var branches = new List<Line2D>(branchCount);
        for (var i = 0; i < branchCount; i++)
            branches.Add(CreateLine(width * 0.48f, outerCol.Lerp(coreCol, 0.45f), 4));

        var entry = new BoltEntry
        {
            Start = start,
            End = end,
            OuterCol = outerCol,
            CoreCol = coreCol,
            Delay = delay,
            Duration = Mathf.Max(0.32f, duration),
            Width = width,
            Jitter = jitter,
            Segments = segments,
            SpawnGroundImpact = spawnGround,
            OuterLine = outer,
            MidLine = mid,
            CoreLine = core,
            Branches = branches,
            NextRebuildTime = 0f,
        };
        _bolts.Add(entry);
        _totalLifetime = Mathf.Max(_totalLifetime, delay + entry.Duration + 0.10f);
    }

    private Line2D CreateLine(float width, Color col, int z)
    {
        var line = new Line2D
        {
            Width = width,
            DefaultColor = col,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            Visible = false,
            ZIndex = z,
        };
        AddChild(line);
        return line;
    }

    public override void _Ready()
    {
        if (_bolts.Count == 0)
        {
            ReleaseSelf();
            return;
        }
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        _elapsed += VarietyVfxMath.RealDelta(delta);
        for (var i = 0; i < _bolts.Count; i++)
        {
            var b = _bolts[i];
            var local = _elapsed - b.Delay;
            if (local < 0f || local >= b.Duration)
            {
                SetBoltVisible(b, false);
                continue;
            }

            SetBoltVisible(b, true);
            if (!b.ImpactSpawned && b.SpawnGroundImpact)
            {
                b.ImpactSpawned = true;
                SpawnLightningImpact(b.End, b.OuterCol, b.CoreCol);
            }

            if (local >= b.NextRebuildTime)
            {
                b.NextRebuildTime = local + 0.055f;
                RebuildBoltGeometry(b);
            }

            var t = Mathf.Clamp(local / b.Duration, 0f, 1f);
            // 高频电光闪烁：前 25% 刺眼全亮，之后脉动衰减
            var flicker = 0.78f + 0.22f * Mathf.Sin(local * 72f);
            var env = t < 0.14f ? (t / 0.14f) : (1f - Mathf.Pow((t - 0.14f) / 0.86f, 1.55f));
            var alpha = Mathf.Clamp(env * flicker, 0f, 1f);
            var wMul = Mathf.Lerp(1.22f, 0.28f, t);

            b.OuterLine.Width = b.Width * 2.5f * wMul;
            b.MidLine.Width = b.Width * 1.15f * wMul;
            b.CoreLine.Width = b.Width * 0.42f * wMul;
            b.OuterLine.Modulate = new Color(b.OuterCol.R, b.OuterCol.G, b.OuterCol.B, alpha * 0.56f);
            b.MidLine.Modulate = new Color(b.OuterCol.R, b.OuterCol.G, b.OuterCol.B, alpha * 0.92f);
            b.CoreLine.Modulate = new Color(b.CoreCol.R, b.CoreCol.G, b.CoreCol.B, alpha);

            for (var k = 0; k < b.Branches.Count; k++)
            {
                b.Branches[k].Width = b.Width * 0.44f * wMul;
                b.Branches[k].Modulate = new Color(b.OuterCol.R, b.OuterCol.G, b.OuterCol.B, alpha * 0.78f);
            }
        }

        if (_elapsed >= _totalLifetime)
            ReleaseSelf();
    }

    private void RebuildBoltGeometry(BoltEntry b)
    {
        var mainPts = VarietyVfxMath.BuildJaggedPath(ToLocal(b.Start), ToLocal(b.End), b.Segments, b.Jitter);
        b.OuterLine.Points = mainPts;
        b.MidLine.Points = mainPts;
        b.CoreLine.Points = mainPts;

        var mainDir = (ToLocal(b.End) - ToLocal(b.Start)).Normalized();
        var len = ToLocal(b.Start).DistanceTo(ToLocal(b.End));
        for (var i = 0; i < b.Branches.Count; i++)
        {
            var anchorIdx = Mathf.Clamp(2 + i * Math.Max(1, (mainPts.Length - 4) / Math.Max(1, b.Branches.Count)), 1, mainPts.Length - 2);
            var anchor = mainPts[anchorIdx];
            var side = i % 2 == 0 ? 1f : -1f;
            var branchDir = mainDir.Rotated(side * VarietyVfxMath.RandRange(0.42f, 0.92f));
            var branchLen = len * VarietyVfxMath.RandRange(0.22f, 0.40f);
            b.Branches[i].Points = VarietyVfxMath.BuildJaggedPath(anchor, anchor + branchDir * branchLen, 4, 20f);
        }
    }

    private void SpawnLightningImpact(Vector2 worldPos, Color outerCol, Color coreCol)
    {
        if (GetParent() is not Node parent)
            return;

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ThunderGround,
                Duration = 0.44f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.48f,
                StartOffset = new Vector2(0f, 18f),
                EndOffset = new Vector2(0f, 18f),
                StartScale = new Vector2(0.45f, 0.25f),
                EndScale = new Vector2(1.15f, 0.62f),
                StartColor = coreCol,
                EndColor = outerCol,
                PeakAlpha = 0.95f,
                ZOrder = 1,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.36f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.16f,
                EndScale = Vector2.One * 0.78f,
                StartColor = Colors.White,
                EndColor = outerCol,
                PeakAlpha = 0.86f,
                ZOrder = 4,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = 0.24f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.32f,
                StartScale = Vector2.One * 0.82f,
                EndScale = Vector2.One * 0.30f,
                StartColor = Colors.White,
                EndColor = coreCol,
                PeakAlpha = 0.96f,
                ZOrder = 5,
            },
        };

        for (var i = 0; i < 6; i++)
        {
            var ang = (Mathf.Tau / 6f) * i + VarietyVfxMath.RandRange(-0.35f, 0.35f);
            var dir = Vector2.FromAngle(ang);
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SparkDotsSheet,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = i % 4,
                Duration = VarietyVfxMath.RandRange(0.28f, 0.42f),
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.42f,
                StartOffset = dir * 10f,
                EndOffset = dir * VarietyVfxMath.RandRange(85f, 165f) + new Vector2(0f, -25f),
                StartScale = Vector2.One * VarietyVfxMath.RandRange(0.32f, 0.50f),
                EndScale = Vector2.One * 0.14f,
                StartColor = Colors.White,
                EndColor = outerCol,
                PeakAlpha = 0.95f,
                ZOrder = 6,
            });
        }

        var impact = new AlchemyStarsAttackVfxNode { GlobalPosition = worldPos };
        impact.Configure(layers);
        parent.AddChildSafely(impact);
    }

    private static void SetBoltVisible(BoltEntry b, bool visible)
    {
        b.OuterLine.Visible = visible;
        b.MidLine.Visible = visible;
        b.CoreLine.Visible = visible;
        for (var i = 0; i < b.Branches.Count; i++)
            b.Branches[i].Visible = visible;
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 2. 天降弹幕 / 陨火轰炸 / 圣枪雨 / 冰晶雪暴节点（多枚实体投射物错峰斜坠 + 逐发独立砸地爆破与碎石飞溅）。
/// </summary>
public partial class AlchemyStarsSkyBarrageVfxNode : Node2D
{
    private sealed class ProjectileEntry
    {
        public required Vector2 StartPos { get; init; }
        public required Vector2 TargetPos { get; init; }
        public required Sprite2D Sprite { get; init; }
        public required Line2D Trail { get; init; }
        public required Color TrailCol { get; init; }
        public required Color ImpactPrimary { get; init; }
        public required Color ImpactAccent { get; init; }
        public required float Delay { get; init; }
        public required float FallDuration { get; init; }
        public required float BaseScale { get; init; }
        public required bool Spin { get; init; }
        public required string? BoomSheetPath { get; init; }
        public required int BoomHframes { get; init; }
        public required int BoomVframes { get; init; }
        public required string? DebrisSheet2x2 { get; init; }
        public required bool ShowCrater { get; init; }
        public bool Detonated;
    }

    private readonly List<ProjectileEntry> _projectiles = [];
    private float _elapsed;
    private float _totalLifetime;
    private bool _freed;

    internal void AddProjectile(
        Vector2 targetPos,
        string projectileTexPath,
        Color projectileTint,
        Color trailCol,
        Color impactPrimary,
        Color impactAccent,
        float delay = 0f,
        float fallDuration = 0.21f,
        float angleDeg = -66f,
        float startDistance = 580f,
        float projectileScale = 0.92f,
        int hframes = 1,
        int vframes = 1,
        int fixedFrame = 0,
        bool additiveProjectile = true,
        bool spinProjectile = false,
        string? boomSheetPath = null,
        int boomHframes = 4,
        int boomVframes = 2,
        string? debrisSheet2x2Path = null,
        bool showCrater = true)
    {
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(projectileTexPath);
        if (tex == null)
            return;

        var rad = Mathf.DegToRad(angleDeg);
        var fromOffset = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * startDistance;
        var startPos = targetPos + fromOffset;
        var flightAngle = (targetPos - startPos).Angle();

        var trail = new Line2D
        {
            Width = 24f * projectileScale,
            DefaultColor = trailCol,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            Visible = false,
            ZIndex = 4,
        };
        var widthCurve = new Curve();
        widthCurve.AddPoint(new Vector2(0f, 0.05f));
        widthCurve.AddPoint(new Vector2(1f, 1.0f));
        trail.WidthCurve = widthCurve;
        AddChild(trail);

        var sprite = new Sprite2D
        {
            Texture = tex,
            Centered = true,
            Hframes = Math.Max(1, hframes),
            Vframes = Math.Max(1, vframes),
            Frame = Math.Clamp(fixedFrame, 0, Math.Max(1, hframes * vframes) - 1),
            Rotation = flightAngle,
            Scale = Vector2.One * projectileScale,
            Modulate = projectileTint,
            Material = additiveProjectile ? AlchemyStarsAttackVfxAssets.AdditiveMaterial : null,
            Visible = false,
            ZIndex = 5,
        };
        AddChild(sprite);

        var entry = new ProjectileEntry
        {
            StartPos = startPos,
            TargetPos = targetPos,
            Sprite = sprite,
            Trail = trail,
            TrailCol = trailCol,
            ImpactPrimary = impactPrimary,
            ImpactAccent = impactAccent,
            Delay = delay,
            FallDuration = Mathf.Max(0.14f, fallDuration),
            BaseScale = projectileScale,
            Spin = spinProjectile,
            BoomSheetPath = boomSheetPath,
            BoomHframes = boomHframes,
            BoomVframes = boomVframes,
            DebrisSheet2x2 = debrisSheet2x2Path,
            ShowCrater = showCrater,
        };
        _projectiles.Add(entry);
        _totalLifetime = Mathf.Max(_totalLifetime, delay + entry.FallDuration + 0.16f);
    }

    public override void _Ready()
    {
        if (_projectiles.Count == 0)
        {
            ReleaseSelf();
            return;
        }
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        _elapsed += VarietyVfxMath.RealDelta(delta);
        for (var i = 0; i < _projectiles.Count; i++)
        {
            var p = _projectiles[i];
            var local = _elapsed - p.Delay;
            if (local < 0f)
            {
                p.Sprite.Visible = false;
                p.Trail.Visible = false;
                continue;
            }

            if (local < p.FallDuration)
            {
                var t = local / p.FallDuration;
                // 加速坠落曲线（重力俯冲感）
                var accel = t * t * 0.65f + t * 0.35f;
                var cur = p.StartPos.Lerp(p.TargetPos, accel);
                var tailT = Mathf.Max(0f, accel - 0.38f);
                var tail = p.StartPos.Lerp(p.TargetPos, tailT);

                p.Sprite.Visible = true;
                p.Sprite.GlobalPosition = cur;
                if (p.Spin)
                    p.Sprite.Rotation += VarietyVfxMath.RealDelta(delta) * 14f;
                p.Sprite.Scale = Vector2.One * (p.BaseScale * Mathf.Lerp(0.76f, 1.12f, accel));

                p.Trail.Visible = true;
                p.Trail.Points = [ToLocal(tail), ToLocal(cur)];
                p.Trail.Modulate = new Color(p.TrailCol.R, p.TrailCol.G, p.TrailCol.B, Mathf.Clamp(t * 2.4f, 0f, 0.92f));
            }
            else
            {
                p.Sprite.Visible = false;
                if (!p.Detonated)
                {
                    p.Detonated = true;
                    Detonate(p);
                }
                // 残余拖尾快速消退
                var fadeT = (local - p.FallDuration) / 0.11f;
                if (fadeT < 1f)
                {
                    p.Trail.Visible = true;
                    var tail = p.StartPos.Lerp(p.TargetPos, Mathf.Lerp(0.62f, 1f, fadeT));
                    p.Trail.Points = [ToLocal(tail), ToLocal(p.TargetPos)];
                    p.Trail.Modulate = new Color(p.TrailCol.R, p.TrailCol.G, p.TrailCol.B, (1f - fadeT) * 0.72f);
                }
                else
                {
                    p.Trail.Visible = false;
                }
            }
        }

        if (_elapsed >= _totalLifetime)
            ReleaseSelf();
    }

    private void Detonate(ProjectileEntry p)
    {
        if (GetParent() is not Node parent)
            return;

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.34f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.34f,
                StartScale = new Vector2(0.18f, 0.11f),
                EndScale = new Vector2(0.92f, 0.52f),
                StartOffset = new Vector2(0f, 16f),
                EndOffset = new Vector2(0f, 16f),
                StartColor = Colors.White,
                EndColor = p.ImpactPrimary,
                PeakAlpha = 0.88f,
                ZOrder = 3,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = 0.24f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.30f,
                StartScale = Vector2.One * 0.78f,
                EndScale = Vector2.One * 0.28f,
                StartColor = Colors.White,
                EndColor = p.ImpactAccent,
                PeakAlpha = 0.94f,
                ZOrder = 5,
            },
        };

        if (p.ShowCrater)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.ImpactCrater,
                Additive = false,
                Duration = 0.46f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.56f,
                StartOffset = new Vector2(0f, 22f),
                EndOffset = new Vector2(0f, 22f),
                StartScale = new Vector2(0.45f, 0.24f),
                EndScale = new Vector2(0.95f, 0.50f),
                StartColor = p.ImpactPrimary.Lerp(Colors.White, 0.25f),
                EndColor = p.ImpactPrimary,
                PeakAlpha = 0.84f,
                ZOrder = 0,
            });
        }

        if (!string.IsNullOrEmpty(p.BoomSheetPath))
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = p.BoomSheetPath,
                Additive = p.BoomSheetPath != AlchemyStarsAttackVfxAssets.SmokeBoomSheet,
                Hframes = p.BoomHframes,
                Vframes = p.BoomVframes,
                FrameCount = p.BoomHframes * p.BoomVframes,
                Duration = 0.40f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.58f,
                StartOffset = new Vector2(0f, -18f),
                EndOffset = new Vector2(0f, -44f),
                StartScale = Vector2.One * 0.82f,
                EndScale = Vector2.One * 1.18f,
                StartColor = p.ImpactAccent,
                EndColor = p.ImpactPrimary,
                PeakAlpha = 0.94f,
                ZOrder = 4,
            });
        }

        if (!string.IsNullOrEmpty(p.DebrisSheet2x2))
        {
            for (var i = 0; i < 5; i++)
            {
                var ang = VarietyVfxMath.RandRange(-Mathf.Pi * 0.88f, -Mathf.Pi * 0.12f);
                var dir = Vector2.FromAngle(ang);
                var sc = VarietyVfxMath.RandRange(0.28f, 0.52f);
                layers.Add(new AttackVfxLayerSpec
                {
                    TexturePath = p.DebrisSheet2x2,
                    Additive = false,
                    Hframes = 2,
                    Vframes = 2,
                    FixedFrame = i % 4,
                    Duration = VarietyVfxMath.RandRange(0.36f, 0.52f),
                    FadeInRatio = 0.05f,
                    FadeOutStartRatio = 0.55f,
                    StartOffset = new Vector2(VarietyVfxMath.RandRange(-16f, 16f), 8f),
                    EndOffset = dir * VarietyVfxMath.RandRange(95f, 185f) + new Vector2(0f, 38f),
                    StartScale = Vector2.One * sc,
                    EndScale = Vector2.One * (sc * 0.65f),
                    StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                    EndRotationDeg = VarietyVfxMath.RandRange(-240f, 240f),
                    StartColor = p.ImpactAccent,
                    EndColor = p.ImpactPrimary,
                    PeakAlpha = 0.96f,
                    ZOrder = 6,
                });
            }
        }

        var node = new AlchemyStarsAttackVfxNode { GlobalPosition = p.TargetPos };
        node.Configure(layers);
        parent.AddChildSafely(node);
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

internal enum GroundEruptionStyle
{
    IceSpikes = 0,
    Thorns = 1,
    MagmaGeyser = 2,
}

/// <summary>
/// 3. 破土突刺 / 冰锥林 / 暗紫荆棘丛 / 熔岩喷泉节点（从目标脚下高速顶出立体尖刺或喷发岩浆并爆碎）。
/// </summary>
public partial class AlchemyStarsGroundEruptionVfxNode : Node2D
{
    private sealed class SpikeRuntime
    {
        public required Node2D Pivot { get; init; }
        public required float Delay { get; init; }
        public required float TargetScaleY { get; init; }
        public required float TargetScaleX { get; init; }
        public required float PeakHoldEnd { get; init; }
    }

    private readonly List<SpikeRuntime> _spikes = [];
    private float _elapsed;
    private float _duration = 0.64f;
    private bool _burstSpawned;
    private GroundEruptionStyle _style;
    private Color _primaryCol;
    private Color _accentCol;
    private bool _freed;

    internal void Configure(
        Vector2 origin,
        GroundEruptionStyle style,
        Color primaryCol,
        Color accentCol,
        Color shadowCol,
        int spikeCount = 6,
        float spreadWidth = 240f,
        float maxHeight = 250f,
        float duration = 0.64f)
    {
        GlobalPosition = origin + new Vector2(0f, 34f);
        _style = style;
        _primaryCol = primaryCol;
        _accentCol = accentCol;
        _duration = Mathf.Max(0.48f, duration);

        // 地面预兆法阵/裂痕
        var groundTex = style switch
        {
            GroundEruptionStyle.IceSpikes => AlchemyStarsAttackVfxAssets.IceCrack,
            GroundEruptionStyle.Thorns => AlchemyStarsAttackVfxAssets.GroundFissure,
            _ => AlchemyStarsAttackVfxAssets.FlameTotemCircle,
        };
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(groundTex);
        if (tex != null)
        {
            var g = new Sprite2D
            {
                Texture = tex,
                Centered = true,
                Scale = new Vector2(1.05f, 0.48f),
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Modulate = new Color(primaryCol.R, primaryCol.G, primaryCol.B, 0.85f),
                ZIndex = 0,
            };
            AddChild(g);
        }

        for (var i = 0; i < spikeCount; i++)
        {
            var frac = spikeCount == 1 ? 0.5f : i / (float)(spikeCount - 1);
            var x = (frac - 0.5f) * spreadWidth + VarietyVfxMath.RandRange(-14f, 14f);
            var centerWeight = 1f - Math.Abs(frac - 0.5f) * 1.15f;
            var h = maxHeight * Mathf.Clamp(centerWeight + VarietyVfxMath.RandRange(-0.12f, 0.16f), 0.48f, 1.12f);
            var halfW = style == GroundEruptionStyle.Thorns ? h * 0.12f : h * 0.19f;
            var tiltDeg = (frac - 0.5f) * (style == GroundEruptionStyle.Thorns ? 38f : 26f) + VarietyVfxMath.RandRange(-6f, 6f);

            var pivot = new Node2D
            {
                Position = new Vector2(x, VarietyVfxMath.RandRange(-8f, 10f)),
                RotationDegrees = tiltDeg,
                Scale = new Vector2(0.8f, 0.02f),
                ZIndex = 2 + (i % 3),
            };

            if (style == GroundEruptionStyle.IceSpikes)
                BuildIceSpike(pivot, halfW, h, primaryCol, accentCol, shadowCol);
            else if (style == GroundEruptionStyle.Thorns)
                BuildThornSpike(pivot, halfW, h, primaryCol, accentCol, shadowCol);
            else
                BuildMagmaPillar(pivot, halfW, h, primaryCol, accentCol, shadowCol);

            AddChild(pivot);
            _spikes.Add(new SpikeRuntime
            {
                Pivot = pivot,
                Delay = Math.Abs(frac - 0.5f) * 0.09f + VarietyVfxMath.RandRange(0f, 0.03f),
                TargetScaleX = 1f,
                TargetScaleY = 1f,
                PeakHoldEnd = _duration * 0.62f,
            });
        }
    }

    private static void BuildIceSpike(Node2D pivot, float hw, float h, Color primary, Color accent, Color shadow)
    {
        // 主暗面
        pivot.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(-hw, 8f), new Vector2(-hw * 0.55f, -h * 0.55f), new Vector2(0f, -h), new Vector2(hw * 0.62f, -h * 0.48f), new Vector2(hw, 8f)],
            Color = shadow,
        });
        // 右侧亮晶切面
        pivot.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(-hw * 0.08f, 8f), new Vector2(0f, -h), new Vector2(hw * 0.62f, -h * 0.48f), new Vector2(hw * 0.92f, 8f)],
            Color = primary,
        });
        // 纯白发光中脊棱线
        pivot.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(-hw * 0.14f, 0f), new Vector2(0f, -h * 0.98f), new Vector2(hw * 0.18f, -h * 0.25f), new Vector2(hw * 0.06f, 0f)],
            Color = accent,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
        });
    }

    private static void BuildThornSpike(Node2D pivot, float hw, float h, Color primary, Color accent, Color shadow)
    {
        var bend = VarietyVfxMath.RandRange(-26f, 26f);
        // 弯曲藤蔓荆棘主体（带左右倒刺）
        pivot.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(-hw, 8f),
                new Vector2(-hw * 0.85f + bend * 0.25f, -h * 0.28f),
                new Vector2(-hw * 1.9f + bend * 0.35f, -h * 0.34f), // 左倒刺
                new Vector2(-hw * 0.65f + bend * 0.45f, -h * 0.44f),
                new Vector2(-hw * 0.42f + bend * 0.72f, -h * 0.70f),
                new Vector2(bend, -h),
                new Vector2(hw * 0.35f + bend * 0.72f, -h * 0.66f),
                new Vector2(hw * 1.8f + bend * 0.55f, -h * 0.58f),  // 右倒刺
                new Vector2(hw * 0.68f + bend * 0.40f, -h * 0.46f),
                new Vector2(hw, 8f),
            ],
            Color = shadow,
        });
        // 翠绿/暗紫荧光边刃
        pivot.AddChild(new Line2D
        {
            Points = [new Vector2(0f, 4f), new Vector2(bend * 0.4f, -h * 0.45f), new Vector2(bend, -h)],
            Width = Mathf.Max(5f, hw * 0.45f),
            DefaultColor = accent,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
        });
    }

    private static void BuildMagmaPillar(Node2D pivot, float hw, float h, Color primary, Color accent, Color shadow)
    {
        // 炽热岩浆尖峰 + 发光核心
        pivot.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(-hw * 1.1f, 10f), new Vector2(-hw * 0.72f, -h * 0.42f), new Vector2(-hw * 0.22f, -h * 0.82f), new Vector2(0f, -h), new Vector2(hw * 0.32f, -h * 0.74f), new Vector2(hw * 0.82f, -h * 0.35f), new Vector2(hw * 1.1f, 10f)],
            Color = shadow.Lerp(primary, 0.55f),
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
        });
        pivot.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(-hw * 0.48f, 6f), new Vector2(0f, -h * 0.90f), new Vector2(hw * 0.48f, 6f)],
            Color = accent,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
        });
    }

    public override void _Ready()
    {
        if (_spikes.Count == 0)
        {
            ReleaseSelf();
            return;
        }
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        _elapsed += VarietyVfxMath.RealDelta(delta);
        if (!_burstSpawned && _elapsed >= 0.08f)
        {
            _burstSpawned = true;
            SpawnEruptionDebris();
        }

        for (var i = 0; i < _spikes.Count; i++)
        {
            var s = _spikes[i];
            var local = _elapsed - s.Delay;
            if (local < 0f)
            {
                s.Pivot.Visible = false;
                continue;
            }

            s.Pivot.Visible = true;
            const float riseTime = 0.14f;
            if (local < riseTime)
            {
                var p = VarietyVfxMath.EaseOutBack(local / riseTime);
                s.Pivot.Scale = new Vector2(Mathf.Lerp(0.55f, s.TargetScaleX, Mathf.Clamp(p, 0f, 1.15f)), Mathf.Max(0.02f, p * s.TargetScaleY));
                s.Pivot.Modulate = Colors.White;
            }
            else if (local < s.PeakHoldEnd)
            {
                s.Pivot.Scale = new Vector2(s.TargetScaleX, s.TargetScaleY);
                s.Pivot.Modulate = Colors.White;
            }
            else
            {
                var fadeT = Mathf.Clamp((local - s.PeakHoldEnd) / Mathf.Max(0.08f, _duration - s.PeakHoldEnd), 0f, 1f);
                s.Pivot.Scale = new Vector2(s.TargetScaleX * (1f + fadeT * 0.18f), s.TargetScaleY * (1f - fadeT * 0.25f));
                s.Pivot.Modulate = new Color(1f, 1f, 1f, 1f - fadeT * fadeT);
            }
        }

        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void SpawnEruptionDebris()
    {
        if (GetParent() is not Node parent)
            return;

        var layers = new List<AttackVfxLayerSpec>();
        var debrisTex = _style switch
        {
            GroundEruptionStyle.IceSpikes => AlchemyStarsAttackVfxAssets.CrystalShardsSheet,
            GroundEruptionStyle.Thorns => AlchemyStarsAttackVfxAssets.ForestPetalsSheet,
            _ => AlchemyStarsAttackVfxAssets.RockShardsSheet,
        };

        if (_style == GroundEruptionStyle.MagmaGeyser)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.FireworkSheet,
                Hframes = 4,
                Vframes = 2,
                FrameCount = 8,
                Duration = 0.48f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.56f,
                StartOffset = new Vector2(0f, -65f),
                EndOffset = new Vector2(0f, -130f),
                StartScale = Vector2.One * 1.35f,
                EndScale = Vector2.One * 1.85f,
                StartColor = _accentCol,
                EndColor = _primaryCol,
                PeakAlpha = 0.96f,
                ZOrder = 5,
            });
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SmokeBoomSheet,
                Additive = false,
                Hframes = 3,
                Vframes = 2,
                FrameCount = 6,
                Delay = 0.04f,
                Duration = 0.48f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.52f,
                StartOffset = new Vector2(0f, -24f),
                EndOffset = new Vector2(0f, -68f),
                StartScale = Vector2.One * 0.92f,
                EndScale = Vector2.One * 1.38f,
                StartColor = Color.FromHtml("#FF9E66"),
                EndColor = Color.FromHtml("#66362C"),
                PeakAlpha = 0.78f,
                ZOrder = 4,
            });
        }

        for (var i = 0; i < 10; i++)
        {
            var ang = VarietyVfxMath.RandRange(-Mathf.Pi * 0.88f, -Mathf.Pi * 0.12f);
            var dir = Vector2.FromAngle(ang);
            var sc = VarietyVfxMath.RandRange(0.32f, 0.56f);
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = debrisTex,
                Additive = false,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = i % 4,
                Delay = VarietyVfxMath.RandRange(0f, 0.08f),
                Duration = VarietyVfxMath.RandRange(0.42f, 0.60f),
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.54f,
                StartOffset = new Vector2(VarietyVfxMath.RandRange(-75f, 75f), -10f),
                EndOffset = dir * VarietyVfxMath.RandRange(110f, 235f) + new Vector2(0f, 20f),
                StartScale = Vector2.One * sc,
                EndScale = Vector2.One * (sc * 0.65f),
                StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                EndRotationDeg = VarietyVfxMath.RandRange(-260f, 260f),
                StartColor = _accentCol,
                EndColor = _primaryCol,
                PeakAlpha = 0.96f,
                ZOrder = 6,
            });
        }

        var node = new AlchemyStarsAttackVfxNode { GlobalPosition = GlobalPosition };
        node.Configure(layers);
        parent.AddChildSafely(node);
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 4. 准星连点狙杀 / 弹孔连爆 / P5R 总攻击星爆节点（独立靶点逐个锁焦引爆，节奏利落，绝不拉激光）。
/// </summary>
public partial class AlchemyStarsMultiLockBurstVfxNode : Node2D
{
    private sealed class ShotEntry
    {
        public required Vector2 Pos { get; init; }
        public required Sprite2D Reticle { get; init; }
        public required Color PrimaryCol { get; init; }
        public required Color AccentCol { get; init; }
        public required float Delay { get; init; }
        public required float LockDuration { get; init; }
        public required bool P5Star { get; init; }
        public required bool ShowSmoke { get; init; }
        public bool Fired;
    }

    private readonly List<ShotEntry> _shots = [];
    private float _elapsed;
    private float _totalLifetime;
    private bool _freed;

    internal void AddShot(
        Vector2 pos,
        Color primaryCol,
        Color accentCol,
        float delay,
        bool useTechRadar = false,
        bool p5StarBurst = false,
        bool showSmoke = true,
        float lockDuration = 0.11f)
    {
        var texPath = useTechRadar
            ? AlchemyStarsAttackVfxAssets.TechRadar
            : AlchemyStarsAttackVfxAssets.SniperCrosshair;
        var tex = AlchemyStarsAttackVfxAssets.LoadTexture(texPath);
        if (tex == null)
            return;

        var reticle = new Sprite2D
        {
            Texture = tex,
            Centered = true,
            GlobalPosition = pos,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            Modulate = new Color(primaryCol.R, primaryCol.G, primaryCol.B, 0f),
            Visible = false,
            ZIndex = 6,
        };
        AddChild(reticle);

        var entry = new ShotEntry
        {
            Pos = pos,
            Reticle = reticle,
            PrimaryCol = primaryCol,
            AccentCol = accentCol,
            Delay = delay,
            LockDuration = Mathf.Max(0.07f, lockDuration),
            P5Star = p5StarBurst,
            ShowSmoke = showSmoke,
        };
        _shots.Add(entry);
        _totalLifetime = Mathf.Max(_totalLifetime, delay + entry.LockDuration + 0.16f);
    }

    public override void _Ready()
    {
        if (_shots.Count == 0)
        {
            ReleaseSelf();
            return;
        }
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        _elapsed += VarietyVfxMath.RealDelta(delta);
        for (var i = 0; i < _shots.Count; i++)
        {
            var s = _shots[i];
            var local = _elapsed - s.Delay;
            if (local < 0f)
            {
                s.Reticle.Visible = false;
                continue;
            }

            if (local < s.LockDuration)
            {
                var t = local / s.LockDuration;
                var ease = VarietyVfxMath.EaseOutCubic(t);
                s.Reticle.Visible = true;
                s.Reticle.GlobalPosition = s.Pos;
                s.Reticle.Scale = Vector2.One * Mathf.Lerp(0.95f, 0.36f, ease);
                s.Reticle.RotationDegrees = Mathf.Lerp(-55f, 0f, ease);
                s.Reticle.Modulate = new Color(s.PrimaryCol.R, s.PrimaryCol.G, s.PrimaryCol.B, Mathf.Clamp(t * 2.2f, 0f, 0.95f));
            }
            else
            {
                if (!s.Fired)
                {
                    s.Fired = true;
                    FireShotImpact(s);
                }

                var after = (local - s.LockDuration) / 0.12f;
                if (after < 1f)
                {
                    s.Reticle.Visible = true;
                    s.Reticle.Scale = Vector2.One * Mathf.Lerp(0.36f, 0.56f, after);
                    s.Reticle.Modulate = new Color(1f, 1f, 1f, (1f - after) * 0.85f);
                }
                else
                {
                    s.Reticle.Visible = false;
                }
            }
        }

        if (_elapsed >= _totalLifetime)
            ReleaseSelf();
    }

    private void FireShotImpact(ShotEntry s)
    {
        if (GetParent() is not Node parent)
            return;

        var layers = new List<AttackVfxLayerSpec>
        {
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RadialShatter,
                Duration = 0.32f,
                FadeInRatio = 0.04f,
                FadeOutStartRatio = 0.42f,
                StartScale = Vector2.One * 0.35f,
                EndScale = Vector2.One * 0.92f,
                StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                EndRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                StartColor = Colors.White,
                EndColor = s.PrimaryCol,
                PeakAlpha = 0.96f,
                ZOrder = 5,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                Duration = 0.24f,
                FadeInRatio = 0.04f,
                FadeOutStartRatio = 0.30f,
                StartScale = Vector2.One * 0.95f,
                EndScale = Vector2.One * 0.28f,
                StartRotationDeg = VarietyVfxMath.RandRange(-16f, 16f),
                EndRotationDeg = VarietyVfxMath.RandRange(-16f, 16f),
                StartColor = Colors.White,
                EndColor = s.AccentCol,
                PeakAlpha = 0.98f,
                ZOrder = 6,
            },
            new()
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.34f,
                FadeInRatio = 0.04f,
                FadeOutStartRatio = 0.36f,
                StartScale = Vector2.One * 0.14f,
                EndScale = Vector2.One * 0.72f,
                StartColor = s.AccentCol,
                EndColor = s.PrimaryCol,
                PeakAlpha = 0.86f,
                ZOrder = 4,
            },
        };

        if (s.ShowSmoke)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SmokeBoomSheet,
                Additive = false,
                Hframes = 3,
                Vframes = 2,
                FrameCount = 6,
                Duration = 0.36f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.50f,
                StartScale = Vector2.One * 0.55f,
                EndScale = Vector2.One * 0.92f,
                StartColor = s.AccentCol,
                EndColor = s.PrimaryCol.Lerp(Colors.Black, 0.45f),
                PeakAlpha = 0.72f,
                ZOrder = 3,
            });
        }

        if (s.P5Star)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SpaceShatter,
                Duration = 0.36f,
                FadeInRatio = 0.04f,
                FadeOutStartRatio = 0.48f,
                StartScale = Vector2.One * 0.42f,
                EndScale = Vector2.One * 0.84f,
                StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                EndRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                StartColor = Color.FromHtml("#FF1E32"),
                EndColor = Color.FromHtml("#FFE875"),
                PeakAlpha = 0.92f,
                ZOrder = 4,
            });

            // P5R 标志性猩红黑边五芒星爆裂
            var starNode = new P5StarFlashNode();
            starNode.Configure(s.Pos, s.PrimaryCol, s.AccentCol);
            parent.AddChildSafely(starNode);
        }

        for (var i = 0; i < 5; i++)
        {
            var dir = Vector2.FromAngle(VarietyVfxMath.RandRange(0f, Mathf.Tau));
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.SparkDotsSheet,
                Hframes = 2,
                Vframes = 2,
                FixedFrame = i % 4,
                Duration = VarietyVfxMath.RandRange(0.24f, 0.38f),
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.40f,
                StartOffset = dir * 10f,
                EndOffset = dir * VarietyVfxMath.RandRange(75f, 155f),
                StartScale = Vector2.One * VarietyVfxMath.RandRange(0.28f, 0.46f),
                EndScale = Vector2.One * 0.12f,
                StartColor = Colors.White,
                EndColor = s.PrimaryCol,
                PeakAlpha = 0.95f,
                ZOrder = 7,
            });
        }

        var burst = new AlchemyStarsAttackVfxNode { GlobalPosition = s.Pos };
        burst.Configure(layers);
        parent.AddChildSafely(burst);
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// P5R 猩红星芒弹出辅助节点。
/// </summary>
public partial class P5StarFlashNode : Node2D
{
    private float _elapsed;
    private const float Duration = 0.34f;
    private bool _freed;

    internal void Configure(Vector2 pos, Color fillCol, Color rimCol)
    {
        GlobalPosition = pos;
        RotationDegrees = VarietyVfxMath.RandRange(-28f, 28f);
        Scale = Vector2.One * 0.25f;
        ZIndex = 7;

        AddChild(new Polygon2D
        {
            Polygon = VarietyVfxMath.BuildStarPolygon(74f, 28f),
            Color = Color.FromHtml("#14080C"),
        });
        AddChild(new Polygon2D
        {
            Polygon = VarietyVfxMath.BuildStarPolygon(62f, 23f),
            Color = fillCol,
        });
        AddChild(new Polygon2D
        {
            Polygon = VarietyVfxMath.BuildStarPolygon(36f, 14f),
            Color = rimCol,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
        });
    }

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += VarietyVfxMath.RealDelta(delta);
        var t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
        var sc = VarietyVfxMath.EaseOutBack(Mathf.Min(1f, t * 2.2f));
        Scale = Vector2.One * Mathf.Lerp(0.3f, 1.18f, sc);
        RotationDegrees += VarietyVfxMath.RealDelta(delta) * 90f;
        Modulate = new Color(1f, 1f, 1f, t < 0.45f ? 1f : 1f - Mathf.Pow((t - 0.45f) / 0.55f, 2f));
        if (_elapsed >= Duration)
        {
            _freed = true;
            SetProcess(false);
            this.QueueFreeSafely();
        }
    }
}

/// <summary>
/// 5. 2.5D 透视法阵召唤 & 领域爆发节点（倾斜透视双层旋转法阵 + 成对羽翼/血蝠/祥云莲花升腾 + 中心爆裂）。
/// </summary>
public partial class AlchemyStarsRitualDomainVfxNode : Node2D
{
    private Node2D? _floorPivot;
    private Sprite2D? _outerRing;
    private Sprite2D? _innerRing;
    private Node2D? _wingPairRoot;
    private Sprite2D? _leftWing;
    private Sprite2D? _rightWing;
    private Color _primaryCol;
    private Color _accentCol;
    private float _elapsed;
    private float _duration = 0.68f;
    private bool _burstTriggered;
    private string? _risingTex;
    private int _risingCount;
    private bool _additiveRising;
    private bool _freed;

    internal void Configure(
        Vector2 center,
        string outerCircleTex,
        string? innerCircleTex,
        Color primaryCol,
        Color accentCol,
        float radiusPx = 225f,
        float duration = 0.68f,
        string? wingTexPath = null,
        float wingScale = 1.25f,
        string? risingTexPath = null,
        int risingCount = 8,
        bool additiveRising = true)
    {
        GlobalPosition = center;
        _primaryCol = primaryCol;
        _accentCol = accentCol;
        _duration = Mathf.Max(0.52f, duration);
        _risingTex = risingTexPath;
        _risingCount = risingCount;
        _additiveRising = additiveRising;

        // 2.5D 地面透视压扁父节点
        _floorPivot = new Node2D
        {
            Position = new Vector2(0f, 44f),
            Scale = new Vector2(1f, 0.44f),
            ZIndex = 1,
        };
        AddChild(_floorPivot);

        var outerTex = AlchemyStarsAttackVfxAssets.LoadTexture(outerCircleTex);
        if (outerTex != null)
        {
            var baseScale = (radiusPx * 2f) / Mathf.Max(1f, outerTex.GetSize().X);
            _outerRing = new Sprite2D
            {
                Texture = outerTex,
                Centered = true,
                Scale = Vector2.One * (baseScale * 0.25f),
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Modulate = primaryCol,
            };
            _floorPivot.AddChild(_outerRing);
        }

        if (!string.IsNullOrEmpty(innerCircleTex))
        {
            var innerTex = AlchemyStarsAttackVfxAssets.LoadTexture(innerCircleTex);
            if (innerTex != null)
            {
                var baseScale = (radiusPx * 1.48f) / Mathf.Max(1f, innerTex.GetSize().X);
                _innerRing = new Sprite2D
                {
                    Texture = innerTex,
                    Centered = true,
                    Scale = Vector2.One * (baseScale * 0.25f),
                    Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                    Modulate = accentCol,
                };
                _floorPivot.AddChild(_innerRing);
            }
        }

        // 成对巨翼展开（天使羽翼 / 血月恶魔翼 / 灵蝶双翼）
        if (!string.IsNullOrEmpty(wingTexPath))
        {
            var wingTex = AlchemyStarsAttackVfxAssets.LoadTexture(wingTexPath);
            if (wingTex != null)
            {
                _wingPairRoot = new Node2D
                {
                    Position = new Vector2(0f, -36f),
                    ZIndex = 4,
                };
                AddChild(_wingPairRoot);

                _rightWing = new Sprite2D
                {
                    Texture = wingTex,
                    Centered = true,
                    Position = new Vector2(72f * wingScale, 0f),
                    Scale = Vector2.One * wingScale,
                    Modulate = accentCol,
                };
                _leftWing = new Sprite2D
                {
                    Texture = wingTex,
                    Centered = true,
                    FlipH = true,
                    Position = new Vector2(-72f * wingScale, 0f),
                    Scale = Vector2.One * wingScale,
                    Modulate = accentCol,
                };
                _wingPairRoot.AddChild(_leftWing);
                _wingPairRoot.AddChild(_rightWing);
            }
        }
    }

    public override void _Ready()
    {
        SpawnRisingElements();
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        var dt = VarietyVfxMath.RealDelta(delta);
        _elapsed += dt;
        var t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);

        var openEase = VarietyVfxMath.EaseOutCubic(Mathf.Min(1f, t / 0.34f));
        var fade = t < 0.12f ? (t / 0.12f) : (t > 0.68f ? 1f - Mathf.Pow((t - 0.68f) / 0.32f, 2f) : 1f);

        if (_outerRing != null)
        {
            _outerRing.RotationDegrees += dt * 95f;
            var targetScale = (450f / Mathf.Max(1f, _outerRing.Texture.GetSize().X)) * Mathf.Lerp(0.32f, 1.08f, openEase);
            _outerRing.Scale = Vector2.One * targetScale;
            _outerRing.Modulate = new Color(_primaryCol.R, _primaryCol.G, _primaryCol.B, Mathf.Clamp(fade * 0.94f, 0f, 1f));
        }

        if (_innerRing != null)
        {
            _innerRing.RotationDegrees -= dt * 145f;
            var targetScale = (335f / Mathf.Max(1f, _innerRing.Texture.GetSize().X)) * Mathf.Lerp(0.28f, 1.04f, openEase);
            _innerRing.Scale = Vector2.One * targetScale;
            _innerRing.Modulate = new Color(_accentCol.R, _accentCol.G, _accentCol.B, Mathf.Clamp(fade * 0.88f, 0f, 1f));
        }

        if (_wingPairRoot != null && _leftWing != null && _rightWing != null)
        {
            var flap = Mathf.Sin(t * Mathf.Pi * 2.2f) * 14f;
            _leftWing.RotationDegrees = -18f + flap;
            _rightWing.RotationDegrees = 18f - flap;
            _wingPairRoot.Position = new Vector2(0f, Mathf.Lerp(10f, -68f, openEase));
            _wingPairRoot.Scale = Vector2.One * Mathf.Lerp(0.42f, 1.15f, openEase);
            _wingPairRoot.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(fade * 0.96f, 0f, 1f));
        }

        if (!_burstTriggered && t >= 0.34f)
        {
            _burstTriggered = true;
            SpawnDomainBurst();
        }

        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void SpawnRisingElements()
    {
        if (string.IsNullOrEmpty(_risingTex) || _risingCount <= 0 || GetParent() is not Node parent)
            return;

        var layers = new List<AttackVfxLayerSpec>(_risingCount);
        for (var i = 0; i < _risingCount; i++)
        {
            var frac = i / (float)_risingCount;
            var xStart = Mathf.Cos(frac * Mathf.Tau) * VarietyVfxMath.RandRange(95f, 195f);
            var yStart = 38f + Mathf.Sin(frac * Mathf.Tau) * 42f;
            var sc = VarietyVfxMath.RandRange(0.45f, 0.78f);
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = _risingTex,
                Additive = _additiveRising,
                Delay = VarietyVfxMath.RandRange(0f, 0.14f),
                Duration = VarietyVfxMath.RandRange(0.44f, 0.62f),
                FadeInRatio = 0.14f,
                FadeOutStartRatio = 0.56f,
                StartOffset = new Vector2(xStart, yStart),
                EndOffset = new Vector2(xStart * 1.28f, yStart - VarietyVfxMath.RandRange(150f, 260f)),
                StartScale = Vector2.One * (sc * 0.72f),
                EndScale = Vector2.One * (sc * 1.15f),
                StartRotationDeg = VarietyVfxMath.RandRange(-24f, 24f),
                EndRotationDeg = VarietyVfxMath.RandRange(-55f, 55f),
                FlipH = i % 2 == 1,
                StartColor = _accentCol,
                EndColor = _primaryCol,
                PeakAlpha = 0.94f,
                ZOrder = 5,
            });
        }

        var node = new AlchemyStarsAttackVfxNode { GlobalPosition = GlobalPosition };
        node.Configure(layers);
        parent.AddChildSafely(node);
    }

    private void SpawnDomainBurst()
    {
        if (GetParent() is not Node parent)
            return;

        var burst = new AlchemyStarsAttackVfxNode { GlobalPosition = GlobalPosition };
        burst.Configure(
        [
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RadialShatter,
                Duration = 0.36f,
                FadeInRatio = 0.05f,
                FadeOutStartRatio = 0.42f,
                StartScale = Vector2.One * 0.45f,
                EndScale = Vector2.One * 1.32f,
                StartColor = Colors.White,
                EndColor = _primaryCol,
                PeakAlpha = 0.92f,
                ZOrder = 5,
            },
            new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Duration = 0.40f,
                FadeInRatio = 0.06f,
                FadeOutStartRatio = 0.36f,
                StartOffset = new Vector2(0f, 40f),
                EndOffset = new Vector2(0f, 40f),
                StartScale = new Vector2(0.28f, 0.13f),
                EndScale = new Vector2(1.42f, 0.64f),
                StartColor = _accentCol,
                EndColor = _primaryCol,
                PeakAlpha = 0.88f,
                ZOrder = 3,
            },
        ]);
        parent.AddChildSafely(burst);
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 6. 螺旋漩涡 / 深海气泡水龙卷节点（大量实体沿对数螺旋卷向中心，再轰然炸裂）。
/// </summary>
public partial class AlchemyStarsVortexSwirlVfxNode : Node2D
{
    private sealed class OrbitalItem
    {
        public required Sprite2D Sprite { get; init; }
        public required float StartAngle { get; init; }
        public required float StartRadius { get; init; }
        public required float SpinDir { get; init; }
        public required float BaseScale { get; init; }
        public required float VerticalTilt { get; init; }
    }

    private readonly List<OrbitalItem> _orbitals = [];
    private Sprite2D? _nebulaCore;
    private Sprite2D? _outerRing;
    private Color _primaryCol;
    private Color _accentCol;
    private float _elapsed;
    private float _duration = 0.68f;
    private bool _exploded;
    private bool _explodeAtEnd = true;
    private bool _freed;

    internal void Configure(
        Vector2 center,
        Color primaryCol,
        Color accentCol,
        string orbitalTexPath,
        string? secondaryOrbitalTexPath = null,
        int orbitalCount = 16,
        float startRadius = 250f,
        float duration = 0.68f,
        bool additiveOrbitals = false,
        bool explodeAtEnd = true)
    {
        GlobalPosition = center;
        _primaryCol = primaryCol;
        _accentCol = accentCol;
        _duration = Mathf.Max(0.50f, duration);
        _explodeAtEnd = explodeAtEnd;

        var coreTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.VortexNebula);
        if (coreTex != null)
        {
            _nebulaCore = new Sprite2D
            {
                Texture = coreTex,
                Centered = true,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Modulate = primaryCol,
                ZIndex = 2,
            };
            AddChild(_nebulaCore);
        }

        var ringTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.RingHd);
        if (ringTex != null)
        {
            _outerRing = new Sprite2D
            {
                Texture = ringTex,
                Centered = true,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Modulate = accentCol,
                ZIndex = 3,
            };
            AddChild(_outerRing);
        }

        var tex1 = AlchemyStarsAttackVfxAssets.LoadTexture(orbitalTexPath);
        var tex2 = !string.IsNullOrEmpty(secondaryOrbitalTexPath)
            ? AlchemyStarsAttackVfxAssets.LoadTexture(secondaryOrbitalTexPath)
            : null;

        for (var i = 0; i < orbitalCount; i++)
        {
            var tex = (i % 3 == 0 && tex2 != null) ? tex2 : tex1;
            if (tex == null)
                continue;

            var sc = (68f / Mathf.Max(1f, tex.GetSize().X)) * VarietyVfxMath.RandRange(0.75f, 1.35f);
            var sprite = new Sprite2D
            {
                Texture = tex,
                Centered = true,
                Scale = Vector2.One * sc,
                Material = additiveOrbitals ? AlchemyStarsAttackVfxAssets.AdditiveMaterial : null,
                Modulate = i % 2 == 0 ? accentCol : primaryCol.Lerp(Colors.White, 0.3f),
                ZIndex = 5,
            };
            AddChild(sprite);

            _orbitals.Add(new OrbitalItem
            {
                Sprite = sprite,
                StartAngle = (Mathf.Tau / orbitalCount) * i + VarietyVfxMath.RandRange(-0.2f, 0.2f),
                StartRadius = startRadius * VarietyVfxMath.RandRange(0.76f, 1.18f),
                SpinDir = 1f,
                BaseScale = sc,
                VerticalTilt = VarietyVfxMath.RandRange(0.62f, 0.86f),
            });
        }
    }

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (_freed) return;
        var dt = VarietyVfxMath.RealDelta(delta);
        _elapsed += dt;
        var t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);

        const float collapseEnd = 0.62f;
        if (_nebulaCore != null)
        {
            _nebulaCore.RotationDegrees += dt * (t < collapseEnd ? 340f : 560f);
            var sc = t < collapseEnd
                ? Mathf.Lerp(1.6f, 2.55f, t / collapseEnd)
                : Mathf.Lerp(2.55f, 3.35f, (t - collapseEnd) / (1f - collapseEnd));
            var a = t < 0.14f ? t / 0.14f : (t > 0.66f ? 1f - Mathf.Pow((t - 0.66f) / 0.34f, 2f) : 0.92f);
            _nebulaCore.Scale = Vector2.One * sc;
            _nebulaCore.Modulate = new Color(_primaryCol.R, _primaryCol.G, _primaryCol.B, Mathf.Clamp(a, 0f, 1f));
        }

        if (_outerRing != null)
        {
            var ringScale = t < collapseEnd
                ? Mathf.Lerp(0.95f, 0.24f, VarietyVfxMath.EaseOutCubic(t / collapseEnd))
                : Mathf.Lerp(0.24f, 1.28f, VarietyVfxMath.EaseOutCubic((t - collapseEnd) / (1f - collapseEnd)));
            var a = t > 0.72f ? 1f - (t - 0.72f) / 0.28f : 0.80f;
            _outerRing.Scale = Vector2.One * ringScale;
            _outerRing.Modulate = new Color(_accentCol.R, _accentCol.G, _accentCol.B, Mathf.Clamp(a, 0f, 1f));
        }

        for (var i = 0; i < _orbitals.Count; i++)
        {
            var o = _orbitals[i];
            float r;
            float ang;
            float a;
            if (t < collapseEnd)
            {
                var p = t / collapseEnd;
                r = Mathf.Lerp(o.StartRadius, 18f, p * p);
                ang = o.StartAngle + o.SpinDir * (p * 5.2f + p * p * 3.8f);
                a = p < 0.15f ? p / 0.15f : 0.96f;
            }
            else
            {
                var p = (t - collapseEnd) / (1f - collapseEnd);
                r = Mathf.Lerp(18f, o.StartRadius * 1.25f, VarietyVfxMath.EaseOutCubic(p));
                ang = o.StartAngle + o.SpinDir * (9.0f + p * 2.4f);
                a = 1f - p * p;
            }

            o.Sprite.Position = new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r * o.VerticalTilt);
            o.Sprite.Rotation = ang + Mathf.Pi * 0.5f;
            o.Sprite.Scale = Vector2.One * (o.BaseScale * (t < collapseEnd ? Mathf.Lerp(0.85f, 1.15f, t / collapseEnd) : Mathf.Lerp(1.22f, 0.45f, (t - collapseEnd) / (1f - collapseEnd))));
            o.Sprite.Modulate = new Color(o.Sprite.Modulate.R, o.Sprite.Modulate.G, o.Sprite.Modulate.B, Mathf.Clamp(a, 0f, 1f));
        }

        if (_explodeAtEnd && !_exploded && t >= collapseEnd)
        {
            _exploded = true;
            if (GetParent() is Node parent)
            {
                var boom = new AlchemyStarsAttackVfxNode { GlobalPosition = GlobalPosition };
                boom.Configure(
                [
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.WaterSplashSheet,
                        Hframes = 4,
                        Vframes = 4,
                        FrameCount = 16,
                        Duration = 0.42f,
                        FadeInRatio = 0.06f,
                        FadeOutStartRatio = 0.58f,
                        StartScale = Vector2.One * 1.15f,
                        EndScale = Vector2.One * 1.85f,
                        StartColor = _accentCol,
                        EndColor = _primaryCol,
                        PeakAlpha = 0.92f,
                        ZOrder = 4,
                    },
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.CrossFlare,
                        Duration = 0.28f,
                        FadeInRatio = 0.05f,
                        FadeOutStartRatio = 0.34f,
                        StartScale = Vector2.One * 1.05f,
                        EndScale = Vector2.One * 0.35f,
                        StartColor = Colors.White,
                        EndColor = _accentCol,
                        PeakAlpha = 0.94f,
                        ZOrder = 6,
                    },
                ]);
                parent.AddChildSafely(boom);
            }
        }

        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 7. 铁链交叉束缚与崩断节点（平铺实体铁链从四面射出锁死绷紧后轰然崩碎）。
/// </summary>
public partial class AlchemyStarsChainBindVfxNode : Node2D
{
    private sealed class ChainStrand
    {
        public required Line2D ChainLine { get; init; }
        public required Line2D GlowLine { get; init; }
        public required Vector2 AnchorA { get; init; }
        public required Vector2 AnchorB { get; init; }
        public required float Delay { get; init; }
    }

    private readonly List<ChainStrand> _chains = [];
    private Color _tintCol;
    private Color _glowCol;
    private float _elapsed;
    private float _duration = 0.64f;
    private bool _shattered;
    private bool _freed;

    internal void Configure(
        Vector2 center,
        Color tintCol,
        Color glowCol,
        int chainCount = 4,
        float span = 440f,
        float duration = 0.64f)
    {
        GlobalPosition = center;
        _tintCol = tintCol;
        _glowCol = glowCol;
        _duration = Mathf.Max(0.50f, duration);

        var chainTex = AlchemyStarsAttackVfxAssets.LoadTexture(AlchemyStarsAttackVfxAssets.ChainStrip);
        float[] angles = [-32f, 32f, -12f, 16f, -52f, 52f];
        for (var i = 0; i < chainCount; i++)
        {
            var ang = Mathf.DegToRad(angles[i % angles.Length] + VarietyVfxMath.RandRange(-5f, 5f));
            var dir = Vector2.FromAngle(ang);
            var perp = new Vector2(-dir.Y, dir.X) * VarietyVfxMath.RandRange(-32f, 32f);
            var a = -dir * (span * 0.5f) + perp;
            var b = dir * (span * 0.5f) + perp;

            var glowLine = new Line2D
            {
                Width = 44f,
                DefaultColor = glowCol,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Visible = false,
                ZIndex = 4,
            };
            AddChild(glowLine);

            var chainLine = new Line2D
            {
                Width = 34f,
                Texture = chainTex,
                TextureMode = Line2D.LineTextureMode.Tile,
                TextureRepeat = TextureRepeatEnum.Enabled,
                DefaultColor = tintCol,
                Visible = false,
                ZIndex = 5,
            };
            AddChild(chainLine);

            _chains.Add(new ChainStrand
            {
                ChainLine = chainLine,
                GlowLine = glowLine,
                AnchorA = a,
                AnchorB = b,
                Delay = i * 0.045f,
            });
        }
    }

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += VarietyVfxMath.RealDelta(delta);
        var t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);
        const float shatterRatio = 0.62f;

        for (var i = 0; i < _chains.Count; i++)
        {
            var c = _chains[i];
            var local = _elapsed - c.Delay;
            if (local < 0f)
            {
                c.ChainLine.Visible = false;
                c.GlowLine.Visible = false;
                continue;
            }

            c.ChainLine.Visible = true;
            c.GlowLine.Visible = true;
            const float shootTime = 0.13f;
            if (local < shootTime)
            {
                var p = VarietyVfxMath.EaseOutCubic(local / shootTime);
                var tip = c.AnchorA.Lerp(c.AnchorB, p);
                c.ChainLine.Points = [c.AnchorA, tip];
                c.GlowLine.Points = [c.AnchorA, tip];
                c.ChainLine.Modulate = new Color(1f, 1f, 1f, 0.96f);
                c.GlowLine.Modulate = new Color(_glowCol.R, _glowCol.G, _glowCol.B, 0.45f);
            }
            else if (t < shatterRatio)
            {
                // 绷紧高频抖动蓄力
                var mid = (c.AnchorA + c.AnchorB) * 0.5f + new Vector2(VarietyVfxMath.RandRange(-5f, 5f), VarietyVfxMath.RandRange(-5f, 5f));
                c.ChainLine.Points = [c.AnchorA, mid, c.AnchorB];
                c.GlowLine.Points = [c.AnchorA, mid, c.AnchorB];
                var charge = (t - 0.25f) / Math.Max(0.1f, shatterRatio - 0.25f);
                c.GlowLine.Modulate = new Color(_glowCol.R, _glowCol.G, _glowCol.B, Mathf.Lerp(0.35f, 0.85f, Mathf.Clamp(charge, 0f, 1f)));
            }
            else
            {
                // 从中央崩断甩开消散
                var p = (t - shatterRatio) / (1f - shatterRatio);
                var breakGap = Mathf.Lerp(12f, 165f, VarietyVfxMath.EaseOutCubic(p));
                var dir = (c.AnchorB - c.AnchorA).Normalized();
                var mid = (c.AnchorA + c.AnchorB) * 0.5f;
                var endA = mid - dir * breakGap;
                c.ChainLine.Points = [c.AnchorA, endA];
                c.GlowLine.Points = [c.AnchorA, endA];
                var alpha = 1f - p * p;
                c.ChainLine.Modulate = new Color(1f, 1f, 1f, alpha);
                c.GlowLine.Modulate = new Color(_glowCol.R, _glowCol.G, _glowCol.B, alpha * 0.65f);
            }
        }

        if (!_shattered && t >= shatterRatio)
        {
            _shattered = true;
            if (GetParent() is Node parent)
            {
                var boom = new AlchemyStarsAttackVfxNode { GlobalPosition = GlobalPosition };
                boom.Configure(
                [
                    new AttackVfxLayerSpec
                    {
                        TexturePath = AlchemyStarsAttackVfxAssets.RadialShatter,
                        Duration = 0.34f,
                        FadeInRatio = 0.05f,
                        FadeOutStartRatio = 0.42f,
                        StartScale = Vector2.One * 0.42f,
                        EndScale = Vector2.One * 1.24f,
                        StartColor = Colors.White,
                        EndColor = _glowCol,
                        PeakAlpha = 0.94f,
                        ZOrder = 6,
                    },
                ]);
                parent.AddChildSafely(boom);
            }
        }

        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 8. 偶像舞台聚光灯 & 彩色音浪共振节点（3 道摇摆彩色聚光灯柱 + 同心音浪波纹 + 烟花/霓虹爱心/音符狂舞）。
/// </summary>
public partial class AlchemyStarsStageConcertVfxNode : Node2D
{
    private sealed class SpotlightBeam
    {
        public required Polygon2D Poly { get; init; }
        public required float BaseAngleDeg { get; init; }
        public required float SwingDeg { get; init; }
        public required float Phase { get; init; }
        public required Color Color { get; init; }
    }

    private readonly List<SpotlightBeam> _spotlights = [];
    private float _elapsed;
    private float _duration = 0.74f;
    private bool _freed;

    internal void Configure(Vector2 center, float spanWidth = 520f, float duration = 0.74f)
    {
        GlobalPosition = center;
        _duration = Mathf.Max(0.58f, duration);

        var half = Mathf.Max(220f, spanWidth * 0.5f);
        (Vector2 Origin, float Angle, float Swing, Color Col)[] spots =
        [
            (new Vector2(-half * 0.72f, -430f), 14f, 18f, Color.FromHtml("#36FF9C")),
            (new Vector2(0f, -460f), 0f, -15f, Color.FromHtml("#FF7AD4")),
            (new Vector2(half * 0.72f, -430f), -14f, 18f, Color.FromHtml("#FFE866")),
        ];

        for (var i = 0; i < spots.Length; i++)
        {
            var s = spots[i];
            var poly = new Polygon2D
            {
                Position = s.Origin,
                Polygon =
                [
                    new Vector2(-24f, 0f),
                    new Vector2(24f, 0f),
                    new Vector2(155f, 540f),
                    new Vector2(-155f, 540f),
                ],
                VertexColors =
                [
                    new Color(s.Col.R, s.Col.G, s.Col.B, 0.62f),
                    new Color(s.Col.R, s.Col.G, s.Col.B, 0.62f),
                    new Color(s.Col.R, s.Col.G, s.Col.B, 0.0f),
                    new Color(s.Col.R, s.Col.G, s.Col.B, 0.0f),
                ],
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                ZIndex = 2,
            };
            AddChild(poly);
            _spotlights.Add(new SpotlightBeam
            {
                Poly = poly,
                BaseAngleDeg = s.Angle,
                SwingDeg = s.Swing,
                Phase = i * 1.4f,
                Color = s.Col,
            });
        }
    }

    public override void _Ready()
    {
        SpawnStageLayers();
        SetProcess(true);
    }

    private void SpawnStageLayers()
    {
        if (GetParent() is not Node parent)
            return;

        Color[] ringCols = [Color.FromHtml("#38FF9B"), Color.FromHtml("#FF78D6"), Color.FromHtml("#FFE866")];
        var layers = new List<AttackVfxLayerSpec>();

        // 3 圈彩色同心音浪波纹
        for (var i = 0; i < 3; i++)
        {
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.RingHd,
                Delay = i * 0.08f,
                Duration = 0.48f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.42f,
                StartOffset = new Vector2(0f, 18f),
                EndOffset = new Vector2(0f, 18f),
                StartScale = new Vector2(0.18f, 0.10f),
                EndScale = new Vector2(1.48f, 0.72f),
                StartColor = Colors.White,
                EndColor = ringCols[i],
                PeakAlpha = 0.92f,
                ZOrder = 3,
            });
        }

        // 2 处彩色舞台烟花序列帧
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -115f : 115f;
            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = AlchemyStarsAttackVfxAssets.FireworkSheet,
                Hframes = 4,
                Vframes = 2,
                FrameCount = 8,
                Delay = 0.04f + i * 0.08f,
                Duration = 0.50f,
                FadeInRatio = 0.08f,
                FadeOutStartRatio = 0.58f,
                StartOffset = new Vector2(side, -45f),
                EndOffset = new Vector2(side, -95f),
                StartScale = Vector2.One * 0.95f,
                EndScale = Vector2.One * 1.42f,
                StartColor = i == 0 ? Color.FromHtml("#8EFFC8") : Color.FromHtml("#FFB5EC"),
                EndColor = i == 0 ? Color.FromHtml("#FF7AD4") : Color.FromHtml("#FFE866"),
                PeakAlpha = 0.94f,
                ZOrder = 4,
            });
        }

        // 霓虹粉爱心 + 高音谱号 + 彩色音符漫天飞舞
        for (var i = 0; i < 12; i++)
        {
            var ang = (Mathf.Tau / 12f) * i + VarietyVfxMath.RandRange(-0.25f, 0.25f);
            var dir = Vector2.FromAngle(ang);
            var kind = i % 3;
            var tex = kind == 0
                ? AlchemyStarsAttackVfxAssets.NeonHeart
                : kind == 1
                    ? AlchemyStarsAttackVfxAssets.TrebleClef
                    : AlchemyStarsAttackVfxAssets.MusicNotesSheet;
            var isSheet = kind == 2;
            var col = ringCols[i % ringCols.Length];
            var sc = kind == 0 ? VarietyVfxMath.RandRange(0.36f, 0.56f) : VarietyVfxMath.RandRange(0.38f, 0.62f);

            layers.Add(new AttackVfxLayerSpec
            {
                TexturePath = tex,
                Additive = true,
                Hframes = isSheet ? 2 : 1,
                Vframes = isSheet ? 2 : 1,
                FixedFrame = isSheet ? (i % 4) : null,
                Delay = VarietyVfxMath.RandRange(0f, 0.12f),
                Duration = VarietyVfxMath.RandRange(0.48f, 0.68f),
                FadeInRatio = 0.10f,
                FadeOutStartRatio = 0.54f,
                StartOffset = dir * VarietyVfxMath.RandRange(14f, 40f),
                EndOffset = dir * VarietyVfxMath.RandRange(145f, 275f) + new Vector2(0f, -55f),
                StartScale = Vector2.One * (sc * 0.65f),
                EndScale = Vector2.One * sc,
                StartRotationDeg = VarietyVfxMath.RandRange(-20f, 20f),
                EndRotationDeg = VarietyVfxMath.RandRange(-36f, 36f),
                StartColor = Colors.White.Lerp(col, 0.45f),
                EndColor = col,
                PeakAlpha = 0.96f,
                ZOrder = 6,
            });
        }

        var node = new AlchemyStarsAttackVfxNode { GlobalPosition = GlobalPosition };
        node.Configure(layers);
        parent.AddChildSafely(node);
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += VarietyVfxMath.RealDelta(delta);
        var t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);
        var fade = t < 0.14f ? t / 0.14f : (t > 0.66f ? 1f - Mathf.Pow((t - 0.66f) / 0.34f, 2f) : 1f);

        for (var i = 0; i < _spotlights.Count; i++)
        {
            var s = _spotlights[i];
            s.Poly.RotationDegrees = s.BaseAngleDeg + Mathf.Sin(_elapsed * 5.6f + s.Phase) * s.SwingDeg;
            s.Poly.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(fade, 0f, 1f));
        }

        if (_elapsed >= _duration)
            ReleaseSelf();
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}

/// <summary>
/// 9. 维度直切（停顿蓄力后沿切线崩裂）& 巨兽平行三爪撕裂节点（绝非弧形刀光！）。
/// </summary>
public partial class AlchemyStarsDimensionCutVfxNode : Node2D
{
    private sealed class StraightCutEntry
    {
        public required Vector2 Start { get; init; }
        public required Vector2 End { get; init; }
        public required Line2D OuterLine { get; init; }
        public required Line2D CoreLine { get; init; }
        public required Color OuterCol { get; init; }
        public required Color CoreCol { get; init; }
        public required float Delay { get; init; }
        public required float HoldEnd { get; init; }
        public required float Duration { get; init; }
        public required float Width { get; init; }
        public required bool ShatterAlongLine { get; init; }
        public bool Shattered;
    }

    private sealed class ClawTrackEntry
    {
        public required Node2D Root { get; init; }
        public required Vector2 WorldCenter { get; init; }
        public required Polygon2D OuterPoly { get; init; }
        public required Polygon2D CorePoly { get; init; }
        public required float Delay { get; init; }
        public required float Duration { get; init; }
        public required Color OuterCol { get; init; }
        public required Color CoreCol { get; init; }
    }

    private readonly List<StraightCutEntry> _cuts = [];
    private readonly List<ClawTrackEntry> _claws = [];
    private float _elapsed;
    private float _totalLifetime;
    private bool _freed;

    internal void AddStraightCut(
        Vector2 center,
        float length,
        float angleDeg,
        Color outerCol,
        Color coreCol,
        float delay = 0f,
        float holdDuration = 0.16f,
        float totalDuration = 0.56f,
        float width = 26f,
        bool shatterAlongLine = true)
    {
        var dir = Vector2.FromAngle(Mathf.DegToRad(angleDeg));
        var start = center - dir * (length * 0.5f);
        var end = center + dir * (length * 0.5f);
        AddSegmentCut(start, end, outerCol, coreCol, delay, holdDuration, totalDuration, width, shatterAlongLine);
    }

    internal void AddSegmentCut(
        Vector2 start,
        Vector2 end,
        Color outerCol,
        Color coreCol,
        float delay = 0f,
        float holdDuration = 0.15f,
        float totalDuration = 0.54f,
        float width = 24f,
        bool shatterAlongLine = true)
    {
        var outer = new Line2D
        {
            Width = width,
            DefaultColor = outerCol,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            Visible = false,
            ZIndex = 5,
        };
        var core = new Line2D
        {
            Width = width * 0.36f,
            DefaultColor = coreCol,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
            Visible = false,
            ZIndex = 6,
        };
        // 梭形尖端宽度曲线：两头锐利如针，中间粗亮
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 0.02f));
        curve.AddPoint(new Vector2(0.5f, 1.0f));
        curve.AddPoint(new Vector2(1f, 0.02f));
        outer.WidthCurve = curve;
        core.WidthCurve = curve;
        AddChild(outer);
        AddChild(core);

        var dur = Mathf.Max(0.42f, totalDuration);
        _cuts.Add(new StraightCutEntry
        {
            Start = start,
            End = end,
            OuterLine = outer,
            CoreLine = core,
            OuterCol = outerCol,
            CoreCol = coreCol,
            Delay = delay,
            HoldEnd = 0.07f + Mathf.Max(0.08f, holdDuration),
            Duration = dur,
            Width = width,
            ShatterAlongLine = shatterAlongLine,
        });
        _totalLifetime = Mathf.Max(_totalLifetime, delay + dur + 0.06f);
    }

    internal void AddDragonClaws(
        Vector2 center,
        float angleDeg,
        Color outerCol,
        Color coreCol,
        float delay = 0f,
        float duration = 0.54f,
        float scale = 1.0f)
    {
        var root = new Node2D
        {
            GlobalPosition = center,
            RotationDegrees = angleDeg,
            ZIndex = 5,
        };
        AddChild(root);

        // 3 道严格平行的巨龙利爪撕裂痕（中爪最长，两侧错落）
        (float OffsetY, float Len, float Thick, float SubDelay)[] specs =
        [
            (-44f * scale, 245f * scale, 22f * scale, 0.00f),
            (0f,           305f * scale, 28f * scale, 0.03f),
            (44f * scale,  245f * scale, 22f * scale, 0.06f),
        ];

        for (var i = 0; i < specs.Length; i++)
        {
            var sp = specs[i];
            var outerPts = BuildClawScratchPolygon(sp.Len, sp.Thick, sp.OffsetY);
            var corePts = BuildClawScratchPolygon(sp.Len * 0.92f, sp.Thick * 0.42f, sp.OffsetY);

            var outerPoly = new Polygon2D
            {
                Polygon = outerPts,
                Color = outerCol,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Visible = false,
            };
            var corePoly = new Polygon2D
            {
                Polygon = corePts,
                Color = coreCol,
                Material = AlchemyStarsAttackVfxAssets.AdditiveMaterial,
                Visible = false,
                ZIndex = 1,
            };
            root.AddChild(outerPoly);
            root.AddChild(corePoly);

            var dur = Mathf.Max(0.42f, duration);
            _claws.Add(new ClawTrackEntry
            {
                Root = root,
                WorldCenter = center,
                OuterPoly = outerPoly,
                CorePoly = corePoly,
                Delay = delay + sp.SubDelay,
                Duration = dur,
                OuterCol = outerCol,
                CoreCol = coreCol,
            });
            _totalLifetime = Mathf.Max(_totalLifetime, delay + sp.SubDelay + dur + 0.06f);
        }
    }

    private static Vector2[] BuildClawScratchPolygon(float length, float thickness, float offsetY)
    {
        var hl = length * 0.5f;
        var ht = thickness * 0.5f;
        // 略微拱起的锐利梭形爪痕（两头极细尖刺，中段凌厉撕开）
        return
        [
            new Vector2(-hl, offsetY + 8f),
            new Vector2(-hl * 0.45f, offsetY - ht * 0.85f),
            new Vector2(0f, offsetY - ht * 1.15f),
            new Vector2(hl * 0.52f, offsetY - ht * 0.65f),
            new Vector2(hl, offsetY + 10f),
            new Vector2(hl * 0.48f, offsetY + ht * 0.55f),
            new Vector2(0f, offsetY + ht * 0.85f),
            new Vector2(-hl * 0.45f, offsetY + ht * 0.55f),
        ];
    }

    public override void _Ready()
    {
        if (_cuts.Count == 0 && _claws.Count == 0)
        {
            ReleaseSelf();
            return;
        }
        for (var i = 0; i < _claws.Count; i++)
            _claws[i].Root.GlobalPosition = _claws[i].WorldCenter;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed) return;
        _elapsed += VarietyVfxMath.RealDelta(delta);

        // 1. 维度直切：闪电划出 → 刻意定格收细蓄力 → 沿切线瞬间爆裂
        for (var i = 0; i < _cuts.Count; i++)
        {
            var c = _cuts[i];
            var local = _elapsed - c.Delay;
            if (local < 0f || local >= c.Duration)
            {
                c.OuterLine.Visible = false;
                c.CoreLine.Visible = false;
                continue;
            }

            c.OuterLine.Visible = true;
            c.CoreLine.Visible = true;
            const float slashDraw = 0.07f;
            var pA = ToLocal(c.Start);
            var pB = ToLocal(c.End);

            if (local < slashDraw)
            {
                var p = VarietyVfxMath.EaseOutCubic(local / slashDraw);
                var tip = pA.Lerp(pB, p);
                var mid = pA.Lerp(tip, 0.5f);
                c.OuterLine.Points = [pA, mid, tip];
                c.CoreLine.Points = [pA, mid, tip];
                c.OuterLine.Width = c.Width * 0.9f;
                c.CoreLine.Width = c.Width * 0.4f;
                c.OuterLine.Modulate = Colors.White;
                c.CoreLine.Modulate = Colors.White;
            }
            else if (local < c.HoldEnd)
            {
                // 定格停顿蓄力：细如发丝却极亮并微抖
                var mid = pA.Lerp(pB, 0.5f);
                c.OuterLine.Points = [pA, mid, pB];
                c.CoreLine.Points = [pA, mid, pB];
                var pulse = 0.45f + 0.12f * Mathf.Sin(local * 95f);
                c.OuterLine.Width = c.Width * pulse;
                c.CoreLine.Width = c.Width * 0.22f;
                c.OuterLine.Modulate = new Color(c.OuterCol.R, c.OuterCol.G, c.OuterCol.B, 0.95f);
                c.CoreLine.Modulate = Colors.White;
            }
            else
            {
                if (!c.Shattered && c.ShatterAlongLine)
                {
                    c.Shattered = true;
                    SpawnCutShatter(c);
                }

                var burstT = (local - c.HoldEnd) / Mathf.Max(0.08f, c.Duration - c.HoldEnd);
                var mid = pA.Lerp(pB, 0.5f);
                c.OuterLine.Points = [pA, mid, pB];
                c.CoreLine.Points = [pA, mid, pB];
                // 裂开瞬间猛然扩张再骤然消散
                var expand = burstT < 0.22f ? Mathf.Lerp(0.6f, 2.25f, burstT / 0.22f) : Mathf.Lerp(2.25f, 0.1f, (burstT - 0.22f) / 0.78f);
                var alpha = burstT < 0.20f ? 1f : 1f - Mathf.Pow((burstT - 0.20f) / 0.80f, 1.8f);
                c.OuterLine.Width = c.Width * expand;
                c.CoreLine.Width = c.Width * 0.45f * expand;
                c.OuterLine.Modulate = new Color(c.OuterCol.R, c.OuterCol.G, c.OuterCol.B, Mathf.Clamp(alpha, 0f, 1f));
                c.CoreLine.Modulate = new Color(c.CoreCol.R, c.CoreCol.G, c.CoreCol.B, Mathf.Clamp(alpha, 0f, 1f));
            }
        }

        // 2. 平行巨龙爪痕
        for (var i = 0; i < _claws.Count; i++)
        {
            var cl = _claws[i];
            var local = _elapsed - cl.Delay;
            if (local < 0f || local >= cl.Duration)
            {
                cl.OuterPoly.Visible = false;
                cl.CorePoly.Visible = false;
                continue;
            }

            cl.OuterPoly.Visible = true;
            cl.CorePoly.Visible = true;
            var t = local / cl.Duration;
            var sx = t < 0.20f ? VarietyVfxMath.EaseOutCubic(t / 0.20f) : 1f + (t - 0.20f) * 0.15f;
            var sy = t < 0.24f ? Mathf.Lerp(0.25f, 1.15f, t / 0.24f) : Mathf.Lerp(1.15f, 0.32f, (t - 0.24f) / 0.76f);
            var a = t < 0.14f ? t / 0.14f : (t > 0.50f ? 1f - Mathf.Pow((t - 0.50f) / 0.50f, 1.7f) : 1f);
            cl.OuterPoly.Scale = new Vector2(sx, sy);
            cl.CorePoly.Scale = new Vector2(sx, sy);
            cl.OuterPoly.Modulate = new Color(cl.OuterCol.R, cl.OuterCol.G, cl.OuterCol.B, Mathf.Clamp(a * 0.96f, 0f, 1f));
            cl.CorePoly.Modulate = new Color(cl.CoreCol.R, cl.CoreCol.G, cl.CoreCol.B, Mathf.Clamp(a, 0f, 1f));
        }

        if (_elapsed >= _totalLifetime)
            ReleaseSelf();
    }

    private void SpawnCutShatter(StraightCutEntry c)
    {
        if (GetParent() is not Node parent)
            return;

        // 沿直切线的 3 个节点爆出空间碎裂与星芒
        float[] fracs = [0.22f, 0.50f, 0.78f];
        for (var i = 0; i < fracs.Length; i++)
        {
            var pos = c.Start.Lerp(c.End, fracs[i]);
            var node = new AlchemyStarsAttackVfxNode { GlobalPosition = pos };
            node.Configure(
            [
                new AttackVfxLayerSpec
                {
                    TexturePath = i == 1 ? AlchemyStarsAttackVfxAssets.SpaceShatter : AlchemyStarsAttackVfxAssets.RadialShatter,
                    Duration = 0.36f,
                    FadeInRatio = 0.04f,
                    FadeOutStartRatio = 0.44f,
                    StartScale = Vector2.One * (i == 1 ? 0.55f : 0.38f),
                    EndScale = Vector2.One * (i == 1 ? 1.15f : 0.82f),
                    StartRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                    EndRotationDeg = VarietyVfxMath.RandRange(0f, 360f),
                    StartColor = Colors.White,
                    EndColor = c.OuterCol,
                    PeakAlpha = 0.92f,
                    ZOrder = 5,
                },
            ]);
            parent.AddChildSafely(node);
        }
    }

    private void ReleaseSelf()
    {
        if (_freed) return;
        _freed = true;
        SetProcess(false);
        this.QueueFreeSafely();
    }
}
