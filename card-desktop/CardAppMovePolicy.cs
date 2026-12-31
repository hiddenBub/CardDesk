using System;
using System.Collections.Generic;
using System.Linq;

namespace CardDesk;

public sealed record CardAppMoveOutcome(
    bool Moved,
    int SourceSlot,
    string AppKey,
    string SourceTop,
    string DestinationTop,
    string Message);

/// <summary>
/// Moves a bound application between cards as one atomic operation. The app
/// keeps its single fixed ownership: it is removed from the source card and
/// appended/activated on the destination card, so normalization can never see
/// the same app owned by two cards. The resident desktop pet stays pinned to
/// its centre card.
/// </summary>
public static class CardAppMovePolicy
{
    public static CardAppMoveOutcome Move(
        IReadOnlyList<CardConfig> cards,
        int sourceSlot,
        string appKey,
        int targetSlot,
        int appLimit = CardPlacementPlanner.AppsPerCard)
    {
        if (sourceSlot < 0 || sourceSlot >= cards.Count)
            return Fail(sourceSlot, appKey, Loc.T("源卡片不存在"));
        if (targetSlot < 0 || targetSlot >= cards.Count)
            return Fail(sourceSlot, appKey, Loc.T("目标卡片不存在"));
        if (sourceSlot == targetSlot)
            return Fail(sourceSlot, appKey, Loc.T("应用已经在这张卡片中"));

        var normalized = (appKey ?? "").Trim().ToLowerInvariant();
        if (normalized.Length == 0)
            return Fail(sourceSlot, appKey, Loc.T("应用标识为空"));
        var source = cards[sourceSlot];
        var destination = cards[targetSlot];
        var boundKey = source.BoundApps?.FirstOrDefault(item =>
            string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase));
        if (boundKey is null)
            return Fail(sourceSlot, appKey, Loc.T("应用不在源卡片中"));
        if (string.Equals(boundKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase))
            return Fail(sourceSlot, boundKey, Loc.T("桌宠固定在中央卡，不能移动"));

        var existing = destination.BoundApps?.FirstOrDefault(item =>
            string.Equals(item, boundKey, StringComparison.OrdinalIgnoreCase));
        if (existing is null && (destination.BoundApps?.Count ?? 0) >= appLimit)
            return Fail(sourceSlot, boundKey, Loc.F("目标卡片已满（最多 {0} 个应用）", appLimit));

        source.BoundApps!.RemoveAll(item =>
            string.Equals(item, boundKey, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(source.AppKey, boundKey, StringComparison.OrdinalIgnoreCase))
        {
            source.AppKey = source.BoundApps.LastOrDefault() ?? "";
        }

        destination.BoundApps ??= new List<string>();
        if (existing is null)
        {
            destination.BoundApps.Add(boundKey);
            existing = boundKey;
        }
        destination.AppKey = existing;
        return new CardAppMoveOutcome(
            true,
            sourceSlot,
            existing,
            source.AppKey,
            destination.AppKey,
            "");
    }

    private static CardAppMoveOutcome Fail(int sourceSlot, string? appKey, string message)
    {
        return new CardAppMoveOutcome(false, sourceSlot, appKey ?? "", "", "", message);
    }
}
