using System;
using System.Collections.Generic;
using System.Linq;

namespace CardDesk;

public sealed record CardPlacement(int Page, int Slot, bool NeedsNewPage, int PageCountAfter, string Reason);

/// <summary>
/// Pure routing policy for opening a new application into a card.
/// - fewer than three occupied cards on the page => new empty card slot;
/// - three occupied cards => preferred card if it has capacity (<3 apps);
/// - non-highlight add full => highlighted card if it has capacity;
/// - otherwise first available card in card 1..3 order;
/// - all three full => next screen (existing later screen with room, else append up to limit).
/// </summary>
public static class CardPlacementPlanner
{
    public const int AppsPerCard = 3;
    public const int CardsPerPage = 3;
    public const int MaxPages = 4;

    public static CardPlacement? Plan(IReadOnlyList<CardConfig> cards, int currentPage, int highlightedSlot, int? buttonSlot, int maxPages = MaxPages)
    {
        var pageCount = Math.Max(1, (cards.Count + CardsPerPage - 1) / CardsPerPage);
        currentPage = Math.Clamp(currentPage, 0, pageCount - 1);
        var baseSlot = currentPage * CardsPerPage;
        var occupied = Enumerable.Range(baseSlot, CardsPerPage).Count(slot => Count(cards, slot) > 0);
        if (occupied < CardsPerPage)
        {
            var firstEmpty = Enumerable.Range(baseSlot, CardsPerPage).FirstOrDefault(slot => Count(cards, slot) == 0, -1);
            if (firstEmpty < 0 || firstEmpty >= cards.Count) return null;
            return new CardPlacement(currentPage, firstEmpty, false, pageCount, "new-card-under-3");
        }

        int highlighted = highlightedSlot >= baseSlot && highlightedSlot < baseSlot + CardsPerPage ? highlightedSlot : baseSlot;
        var preferred = buttonSlot.HasValue && buttonSlot >= baseSlot && buttonSlot < baseSlot + CardsPerPage ? buttonSlot.Value : highlighted;
        if (Count(cards, preferred) < AppsPerCard)
        {
            return new CardPlacement(currentPage, preferred, false, pageCount,
                buttonSlot.HasValue && preferred != highlighted ? "button-card" : "highlighted-or-recent");
        }
        if (buttonSlot.HasValue && preferred != highlighted && Count(cards, highlighted) < AppsPerCard)
        {
            return new CardPlacement(currentPage, highlighted, false, pageCount, "fallback-highlighted");
        }
        var firstAvailable = Enumerable.Range(baseSlot, CardsPerPage).FirstOrDefault(slot => Count(cards, slot) < AppsPerCard, -1);
        if (firstAvailable >= 0)
        {
            return new CardPlacement(currentPage, firstAvailable, false, pageCount, "first-available-card");
        }

        // The current page is completely full (3 cards x 3 apps). Move forward
        // to the next existing screen that can take the application, otherwise
        // append a fresh screen within the page limit.
        for (var page = currentPage + 1; page < pageCount; page++)
        {
            var nextBase = page * CardsPerPage;
            var nextOccupied = Enumerable.Range(nextBase, CardsPerPage).Count(slot => Count(cards, slot) > 0);
            if (nextOccupied < CardsPerPage)
            {
                var slot = Enumerable.Range(nextBase, CardsPerPage).FirstOrDefault(i => Count(cards, i) == 0, -1);
                if (slot >= 0 && slot < cards.Count)
                    return new CardPlacement(page, slot, false, pageCount, "next-screen-new-card");
            }
            var available = Enumerable.Range(nextBase, CardsPerPage).FirstOrDefault(slot => Count(cards, slot) < AppsPerCard, -1);
            if (available >= 0 && available < cards.Count)
                return new CardPlacement(page, available, false, pageCount, "next-screen-available-card");
        }
        if (pageCount >= maxPages) return null;
        var newPage = pageCount;
        return new CardPlacement(newPage, newPage * CardsPerPage, true, newPage + 1, "next-screen-new-page");
    }

    public static int Count(IReadOnlyList<CardConfig> cards, int slot)
    {
        if (slot < 0 || slot >= cards.Count) return 0;
        var card = cards[slot];
        return card.BoundCount() > 0 ? card.BoundCount() : (string.IsNullOrWhiteSpace(card.AppKey) ? 0 : 1);
    }
}
