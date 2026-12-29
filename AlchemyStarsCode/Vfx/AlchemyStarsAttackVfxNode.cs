using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace AlchemyStars.Vfx;

/// <summary>
/// 单层 2D 攻击特效动画配置（支持静态贴图、固定切片或整张序列帧播放）。
/// </summary>
internal sealed class AttackVfxLayerSpec
{
    public required string TexturePath { get; init; }

    public bool Additive { get; init; } = true;

    public int Hframes { get; init; } = 1;

    public int Vframes { get; init; } = 1;

    /// <summary>
    /// 播放帧数；为 0 且为多格图集时默认播完全部帧；若设置了 FixedFrame 则固定显示指定单帧。
    /// </summary>
    public int FrameCount { get; init; }

    public int? FixedFrame { get; init; }

    public float Delay { get; init; }

    public float Duration { get; init; } = 0.32f;

    public float FadeInRatio { get; init; } = 0.12f;

    public float FadeOutStartRatio { get; init; } = 0.58f;

    public Vector2 StartOffset { get; init; } = Vector2.Zero;

    public Vector2 EndOffset { get; init; } = Vector2.Zero;

    public Vector2 StartScale { get; init; } = Vector2.One;

    public Vector2 EndScale { get; init; } = Vector2.One;

    public float StartRotationDeg { get; init; }

    public float EndRotationDeg { get; init; }

    public bool FlipH { get; init; }

    public bool FlipV { get; init; }

    public Color StartColor { get; init; } = Colors.White;

    public Color EndColor { get; init; } = Colors.White;

    public float PeakAlpha { get; init; } = 1f;

    public int ZOrder { get; init; }
}

/// <summary>
/// 自管理生命周期的多层 2D 攻击特效节点，播放完毕后自动销毁。
/// </summary>
public partial class AlchemyStarsAttackVfxNode : Node2D
{
    private sealed class LayerRuntime
    {
        public required Sprite2D Sprite { get; init; }
        public required AttackVfxLayerSpec Spec { get; init; }
        public required int EffectiveFrames { get; init; }
    }

    private readonly List<LayerRuntime> _layers = [];
    private float _elapsed;
    private float _totalLifetime;
    private bool _freed;

    internal void Configure(IEnumerable<AttackVfxLayerSpec> specs)
    {
        foreach (var spec in specs)
        {
            var texture = AlchemyStarsAttackVfxAssets.LoadTexture(spec.TexturePath);
            if (texture == null)
                continue;

            var hframes = Mathf.Max(1, spec.Hframes);
            var vframes = Mathf.Max(1, spec.Vframes);
            var totalSheetFrames = hframes * vframes;
            var effectiveFrames = spec.FixedFrame.HasValue
                ? 1
                : spec.FrameCount > 0
                    ? Mathf.Clamp(spec.FrameCount, 1, totalSheetFrames)
                    : totalSheetFrames;

            var sprite = new Sprite2D
            {
                Texture = texture,
                Centered = true,
                Hframes = hframes,
                Vframes = vframes,
                Frame = spec.FixedFrame.HasValue
                    ? Mathf.Clamp(spec.FixedFrame.Value, 0, totalSheetFrames - 1)
                    : 0,
                FlipH = spec.FlipH,
                FlipV = spec.FlipV,
                ZIndex = spec.ZOrder,
                Visible = spec.Delay <= 0f,
                Position = spec.StartOffset,
                Scale = spec.StartScale,
                RotationDegrees = spec.StartRotationDeg,
                Modulate = new Color(spec.StartColor.R, spec.StartColor.G, spec.StartColor.B, 0f),
                Material = spec.Additive ? AlchemyStarsAttackVfxAssets.AdditiveMaterial : null,
            };

            AddChild(sprite);
            _layers.Add(new LayerRuntime
            {
                Sprite = sprite,
                Spec = spec,
                EffectiveFrames = effectiveFrames,
            });

            var endTime = spec.Delay + Mathf.Max(0.05f, spec.Duration);
            if (endTime > _totalLifetime)
                _totalLifetime = endTime;
        }
    }

    public override void _Ready()
    {
        if (_layers.Count == 0 || _totalLifetime <= 0f)
        {
            ReleaseSelf();
            return;
        }

        UpdateLayers(0f);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_freed)
            return;

        // 使用真实墙钟步进，避免快速模式 / 倍速将特效压成 1 帧闪没（节点非阻塞，不拖慢出牌）。
        var scale = Engine.TimeScale > 0.01 ? Engine.TimeScale : 1.0;
        var realDelta = (float)Math.Clamp(delta / scale, 0.001, 0.05);
        _elapsed += realDelta;
        UpdateLayers(_elapsed);

        if (_elapsed >= _totalLifetime)
            ReleaseSelf();
    }

    private void UpdateLayers(float time)
    {
        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            var spec = layer.Spec;
            var localTime = time - spec.Delay;
            if (localTime < 0f || localTime >= spec.Duration)
            {
                layer.Sprite.Visible = false;
                continue;
            }

            layer.Sprite.Visible = true;
            var t = Mathf.Clamp(localTime / Mathf.Max(0.01f, spec.Duration), 0f, 1f);
            var eased = 1f - Mathf.Pow(1f - t, 3f);

            layer.Sprite.Position = spec.StartOffset.Lerp(spec.EndOffset, eased);
            layer.Sprite.Scale = spec.StartScale.Lerp(spec.EndScale, eased);
            layer.Sprite.RotationDegrees = Mathf.Lerp(spec.StartRotationDeg, spec.EndRotationDeg, eased);

            if (!spec.FixedFrame.HasValue && layer.EffectiveFrames > 1)
            {
                var frameIndex = Mathf.Clamp((int)(t * layer.EffectiveFrames), 0, layer.EffectiveFrames - 1);
                layer.Sprite.Frame = frameIndex;
            }

            var alphaFactor = 1f;
            if (spec.FadeInRatio > 0f && t < spec.FadeInRatio)
            {
                alphaFactor = t / spec.FadeInRatio;
            }
            else if (spec.FadeOutStartRatio < 1f && t > spec.FadeOutStartRatio)
            {
                var fadeT = (t - spec.FadeOutStartRatio) / Mathf.Max(0.01f, 1f - spec.FadeOutStartRatio);
                alphaFactor = 1f - fadeT * fadeT;
            }

            var tint = spec.StartColor.Lerp(spec.EndColor, t);
            layer.Sprite.Modulate = new Color(
                tint.R,
                tint.G,
                tint.B,
                Mathf.Clamp(spec.PeakAlpha * alphaFactor, 0f, 1f));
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
