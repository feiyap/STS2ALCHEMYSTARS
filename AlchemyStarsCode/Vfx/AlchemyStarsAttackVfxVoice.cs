using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace AlchemyStars.Vfx;

/// <summary>
/// 大招 Cut-in 同步角色语音播放器：加载 PCK 内导入的语音资源并遵循游戏音量滑条，后播自动顶掉前一句避免串音。
/// </summary>
internal static class AlchemyStarsAttackVfxVoice
{
    private static readonly Dictionary<string, AudioStream?> StreamCache = new(StringComparer.Ordinal);
    private static AudioStreamPlayer? _activePlayer;
    private static string? _lastPlayedPath;

    public static void PlayRandom(IReadOnlyList<string>? clipPaths)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive || clipPaths == null || clipPaths.Count == 0)
            return;

        var volumeDb = ResolveVolumeDb(out var muted);
        if (muted)
            return;

        var selectedPath = PickClip(clipPaths);
        if (string.IsNullOrWhiteSpace(selectedPath))
            return;

        try
        {
            var stream = LoadStream(selectedPath);
            if (stream == null)
                return;

            if (Engine.GetMainLoop() is not SceneTree tree || tree.Root == null)
                return;

            StopCurrent();
            var player = new AudioStreamPlayer
            {
                Name = "AlchemyStarsCutinVoicePlayer",
                Stream = stream,
                Bus = "Master",
                VolumeDb = volumeDb,
            };
            player.Finished += () => Release(player);
            tree.Root.AddChild(player);
            _activePlayer = player;
            _lastPlayedPath = selectedPath;
            player.Play();
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"播放 Cut-in 语音 {selectedPath} 失败：{ex.Message}");
        }
    }

    public static void StopCurrent()
    {
        if (_activePlayer == null || !GodotObject.IsInstanceValid(_activePlayer))
        {
            _activePlayer = null;
            return;
        }

        var current = _activePlayer;
        _activePlayer = null;
        current.Stop();
        current.QueueFree();
    }

    private static string? PickClip(IReadOnlyList<string> clipPaths)
    {
        if (clipPaths.Count == 1)
            return clipPaths[0];

        // 双句/多句时优先避免连续两次抽到同一句，听感更丰富
        var index = (int)(GD.Randi() % (uint)clipPaths.Count);
        var chosen = clipPaths[index];
        if (string.Equals(chosen, _lastPlayedPath, StringComparison.Ordinal))
            chosen = clipPaths[(index + 1) % clipPaths.Count];

        return chosen;
    }

    private static AudioStream? LoadStream(string path)
    {
        if (StreamCache.TryGetValue(path, out var cached))
            return cached;

        AudioStream? stream = null;
        if (ResourceLoader.Exists(path))
            stream = ResourceLoader.Load<AudioStream>(path);

        if (stream == null)
        {
            var globalPath = ProjectSettings.GlobalizePath(path);
            if (!string.IsNullOrWhiteSpace(globalPath) && System.IO.File.Exists(globalPath))
                stream = AudioStreamWav.LoadFromFile(globalPath);
        }

        StreamCache[path] = stream;
        return stream;
    }

    private static float ResolveVolumeDb(out bool muted)
    {
        var settings = SaveManager.Instance?.SettingsSave;
        var master = Mathf.Clamp(settings?.VolumeMaster ?? 0.5f, 0f, 1f);
        var sfx = Mathf.Clamp(settings?.VolumeSfx ?? 0.5f, 0f, 1f);
        var linear = Mathf.Pow(master * sfx, 0.72f);
        if (linear <= 0.001f)
        {
            muted = true;
            return -80f;
        }

        muted = false;
        return Mathf.Clamp(Mathf.LinearToDb(linear) + 1.5f, -45f, 0f);
    }

    private static void Release(AudioStreamPlayer player)
    {
        if (ReferenceEquals(_activePlayer, player))
            _activePlayer = null;

        if (GodotObject.IsInstanceValid(player))
            player.QueueFree();
    }
}
