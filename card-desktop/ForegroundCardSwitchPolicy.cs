using System;

namespace CardDesk;

/// <summary>
/// Maps a real foreground application window to the card that owns it.
/// Only apps explicitly stored in a card's BoundApps are candidates, so
/// ordinary unbound windows never get pulled into a card just by gaining focus.
/// </summary>
public static class ForegroundCardSwitchPolicy
{
    public static int FindHomeSlot(DeskSettings settings, WindowCandidate candidate, out string boundKey)
    {
        boundKey = "";
        if (settings?.Cards is null || candidate is null)
        {
            return -1;
        }
        var bestScore = ApplicationWindowResolver.MinimumMatchScore - 1;
        var bestSlot = -1;
        for (var i = 0; i < settings.Cards.Count; i++)
        {
            var card = settings.Cards[i];
            if (card?.BoundApps is null)
            {
                continue;
            }
            foreach (var raw in card.BoundApps)
            {
                var target = AppCatalog.Get(raw);
                if (target is null || target.IsLocalPet)
                {
                    continue;
                }
                var score = ApplicationWindowResolver.Score(target, candidate);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSlot = i;
                    boundKey = raw;
                }
            }
        }
        return bestSlot;
    }
}
