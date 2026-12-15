using System.Collections.Generic;
using System.Linq;
using AlchemyStars.Relics.Ancients;
using Godot;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace AlchemyStars.Events;

/// <summary>
/// 先古之民泽塔（第二层 / Hive）。
/// 运行时 Id.Entry 为 <c>ALCHEMY_STARS_EVENT_ALCHEMY_STARS_ZETA</c>；
/// ModAnalyzers 会误推为 ANCIENT 前缀，故 ancients.json 对两套 key 均保留。
/// </summary>
[RegisterActAncient(typeof(Hive))]
public sealed class AlchemyStarsZeta : ModAncientEventTemplate
{
    public const string PortraitPath = $"{Entry.ResPath}/images/events/AlchemyStarsZeta.png";

    /// <summary>对话、顶栏与跑局记录用的先古头像。</summary>
    public const string SpeakerIconPath = $"{Entry.ResPath}/images/ancients/AlchemyStarsZetaIcon.png";

    /// <summary>地图先古节点图标。描边已烘焙在贴图里。</summary>
    public new const string MapIconPath = $"{Entry.ResPath}/images/ancients/AlchemyStarsZetaMap.png";

    /// <summary>轮廓层留空，避免引擎再用章节色盖住已烘焙的主题色描边。</summary>
    private const string EmptyOutlinePath = $"{Entry.ResPath}/images/ancients/AlchemyStarsAncientEmptyOutline.png";

    public override Color ButtonColor => new(0.85f, 0.45f, 0.15f, 0.45f);
    public override Color DialogueColor => new("C46A2B");

    public override EventAssetProfile AssetProfile => new(InitialPortraitPath: PortraitPath);

    public override AncientEventPresentationAssetProfile AncientPresentationAssetProfile => new(
        StageProcedural: AncientEventStageProceduralVisualSetBuilder.Create()
            .Background(cues => cues.Single("loop", PortraitPath))
            .Build(),
        MapIconPath: MapIconPath,
        MapIconOutlinePath: EmptyOutlinePath,
        RunHistoryIconPath: SpeakerIconPath,
        RunHistoryIconOutlinePath: EmptyOutlinePath);

    private IReadOnlyList<EventOption> PoolA =>
    [
        Relic<AlchemyStarsLogisticsLicense>(),
        Relic<AlchemyStarsDemonEye>(),
        Relic<AlchemyStarsWeirdCandy>(),
    ];

    private IReadOnlyList<EventOption> PoolB =>
    [
        Relic<AlchemyStarsZetaCandyJar>(),
        Relic<AlchemyStarsOddGameCard>(),
        Relic<AlchemyStarsSweetMicrophone>(),
    ];

    private IReadOnlyList<EventOption> PoolC =>
    [
        Relic<AlchemyStarsRoysRules>(),
        Relic<AlchemyStarsRoysReward>(),
        Relic<AlchemyStarsSmoothCompass>(),
        Relic<AlchemyStarsRallyTrophy>(),
    ];

    /// <summary>先古遗物选项：按钮保留遗物图标，悬停同时显示遗物效果。</summary>
    private EventOption Relic<T>() where T : RelicModel
    {
        var option = CreateModRelicOption<T>();
        option.HoverTips = HoverTipFactory.FromRelic<T>();
        return option;
    }

    public override IEnumerable<EventOption> AllPossibleOptions =>
        PoolA.Concat(PoolB).Concat(PoolC);

    protected override IReadOnlyList<EventOption> GenerateInitialOptions() =>
    [
        Rng.NextItem(PoolA)!,
        Rng.NextItem(PoolB)!,
        Rng.NextItem(PoolC)!,
    ];
}
