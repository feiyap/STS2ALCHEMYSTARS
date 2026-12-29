using System;
using System.Collections.Generic;
using System.Linq;
using AlchemyStars.Mechanics;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace AlchemyStars.Commands;

internal static class LightMechanicConsoleHelper
{
    public static readonly string[] ElementCandidates = ["fire", "water", "thunder", "forest", "prismatic"];
    public static readonly string[] CellKindCandidates = ["normal", "enhanced", "dark", "prism"];

    public static bool TryValidateCombatPlayer(Player? player, out string error)
    {
        if (player == null)
        {
            error = "此指令仅在单局游戏中可用。";
            return false;
        }

        if (player.PlayerCombatState == null)
        {
            error = "此指令仅在战斗中可用。";
            return false;
        }

        if (!LightMechanic.ShouldEnableMechanic(player))
        {
            error = "当前角色未启用空裔光能/颜色格机制。";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static bool TryParseElement(string raw, out LightElement element)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "fire":
            case "f":
            case "red":
            case "火":
                element = LightElement.Fire;
                return true;
            case "water":
            case "w":
            case "blue":
            case "水":
                element = LightElement.Water;
                return true;
            case "thunder":
            case "t":
            case "lightning":
            case "yellow":
            case "雷":
                element = LightElement.Thunder;
                return true;
            case "forest":
            case "g":
            case "green":
            case "森":
                element = LightElement.Forest;
                return true;
            case "prismatic":
            case "p":
            case "rainbow":
            case "all":
            case "万色":
            case "彩虹":
                element = LightElement.Prismatic;
                return true;
            default:
                element = default;
                return false;
        }
    }

    public static bool TryParseCellKind(string raw, out AttributeCellKind kind)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "normal":
            case "n":
            case "普通":
                kind = AttributeCellKind.Normal;
                return true;
            case "enhanced":
            case "enh":
            case "e":
            case "强化":
                kind = AttributeCellKind.Enhanced;
                return true;
            case "dark":
            case "d":
            case "深色":
                kind = AttributeCellKind.Dark;
                return true;
            case "prism":
            case "棱镜":
                kind = AttributeCellKind.Prism;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    public static string FormatElementName(LightElement element) => element switch
    {
        LightElement.Fire => "火(fire)",
        LightElement.Water => "水(water)",
        LightElement.Thunder => "雷(thunder)",
        LightElement.Forest => "森(forest)",
        LightElement.Prismatic => "万色(prismatic)",
        _ => element.ToString(),
    };

    public static string FormatCellKindName(AttributeCellKind kind) => kind switch
    {
        AttributeCellKind.Normal => "普通",
        AttributeCellKind.Enhanced => "强化",
        AttributeCellKind.Dark => "深色",
        AttributeCellKind.Prism => "棱镜",
        _ => kind.ToString(),
    };
}

/// <summary>
/// 开发者控制台指令：在战斗中获得指定属性光能。
/// 用法：light &lt;fire|water|thunder|forest|prismatic&gt; [数量]
/// </summary>
public sealed class LightEnergyConsoleCmd : AbstractConsoleCmd
{
    private const int MaxGrantAmount = 99;

    public override string CmdName => "light";

    public override string Args => "<element:fire|water|thunder|forest|prismatic> [amount:int]";

    public override string Description => "获得指定属性的光能（支持中文/缩写，例如: light forest 3 / light prismatic 2）";

    public override bool IsNetworked => true;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (!LightMechanicConsoleHelper.TryValidateCombatPlayer(issuingPlayer, out var error))
            return new CmdResult(success: false, error);

        if (args.Length is < 1 or > 2)
            return new CmdResult(success: false, $"用法: {CmdName} {Args}");

        if (!LightMechanicConsoleHelper.TryParseElement(args[0], out var element))
            return new CmdResult(success: false, $"未知属性 '{args[0]}'，可选: fire / water / thunder / forest / prismatic（或 火/水/雷/森/万色）。");

        var amount = 1;
        if (args.Length == 2)
        {
            if (!int.TryParse(args[1], out amount) || amount <= 0 || amount > MaxGrantAmount)
                return new CmdResult(success: false, $"数量必须是 1～{MaxGrantAmount} 之间的整数。");
        }

        LightMechanic.TryGrantLightEnergyMany(issuingPlayer!, element, amount);
        return new CmdResult(success: true, $"已获得 {amount} 点 {LightMechanicConsoleHelper.FormatElementName(element)} 光能。");
    }

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        if (args.Length <= 1)
        {
            var partial = args.Length == 1 ? args[0] : string.Empty;
            return CompleteArgument(LightMechanicConsoleHelper.ElementCandidates, [], partial);
        }

        return base.GetArgumentCompletions(player, args);
    }
}

/// <summary>
/// 开发者控制台指令：在战斗中向转色栏添加指定属性与类型的颜色格。
/// 用法：cell &lt;fire|water|thunder|forest|prismatic&gt; [数量] [normal|enhanced|dark|prism]（数量与类型顺序可互换）
/// </summary>
public sealed class AttributeCellConsoleCmd : AbstractConsoleCmd
{
    private const int MaxGrantAmount = 99;

    public override string CmdName => "cell";

    public override string Args => "<element:fire|water|thunder|forest|prismatic> [amount:int] [kind:normal|enhanced|dark|prism]";

    public override string Description => "获得指定颜色格（默认普通格，数量与类型顺序可互换，例如: cell forest 4 enhanced）";

    public override bool IsNetworked => true;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (!LightMechanicConsoleHelper.TryValidateCombatPlayer(issuingPlayer, out var error))
            return new CmdResult(success: false, error);

        if (args.Length is < 1 or > 3)
            return new CmdResult(success: false, $"用法: {CmdName} {Args}");

        if (!LightMechanicConsoleHelper.TryParseElement(args[0], out var element))
            return new CmdResult(success: false, $"未知属性 '{args[0]}'，可选: fire / water / thunder / forest / prismatic（或 火/水/雷/森/万色）。");

        var amount = 1;
        var hasAmount = false;
        var kind = AttributeCellKind.Normal;
        var hasKind = false;

        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];
            if (!hasAmount && int.TryParse(token, out var parsedAmount))
            {
                if (parsedAmount <= 0 || parsedAmount > MaxGrantAmount)
                    return new CmdResult(success: false, $"数量必须是 1～{MaxGrantAmount} 之间的整数。");
                amount = parsedAmount;
                hasAmount = true;
            }
            else if (!hasKind && LightMechanicConsoleHelper.TryParseCellKind(token, out var parsedKind))
            {
                kind = parsedKind;
                hasKind = true;
            }
            else
            {
                return new CmdResult(success: false, $"无法识别参数 '{token}'。用法: {CmdName} {Args}");
            }
        }

        var added = 0;
        for (var i = 0; i < amount; i++)
        {
            if (LightMechanic.TryAddAttributeCell(issuingPlayer!, element, kind))
                added++;
        }

        if (added <= 0)
            return new CmdResult(success: false, "添加颜色格失败（请确认战斗光能状态已初始化）。");

        return new CmdResult(
            success: true,
            $"已添加 {added} 个 {LightMechanicConsoleHelper.FormatElementName(element)} {LightMechanicConsoleHelper.FormatCellKindName(kind)}格。");
    }

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        if (args.Length <= 1)
        {
            var partial = args.Length == 1 ? args[0] : string.Empty;
            return CompleteArgument(LightMechanicConsoleHelper.ElementCandidates, [], partial);
        }

        // 支持第 2 或第 3 参数补全格子类型（normal / enhanced / dark / prism）
        var completed = args.Take(args.Length - 1).ToArray();
        var current = args[^1];
        var alreadyHasKind = completed.Skip(1).Any(a => LightMechanicConsoleHelper.TryParseCellKind(a, out _));
        if (!alreadyHasKind && (args.Length == 2 || args.Length == 3))
            return CompleteArgument(LightMechanicConsoleHelper.CellKindCandidates, completed, current);

        return base.GetArgumentCompletions(player, args);
    }
}
