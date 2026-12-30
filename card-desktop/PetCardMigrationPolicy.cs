namespace CardDesk;

/// <summary>
/// Startup pet-card migration must add the resident desktop pet to the centre
/// card without overriding an active app the user already selected from that
/// card's fixed bindings and saved in an earlier session.
/// </summary>
public static class PetCardMigrationPolicy
{
    public static bool ShouldPreserveUserTop(CardConfig central)
    {
        var bound = central.BoundApps ?? new List<string>();
        var top = (central.AppKey ?? "").Trim();
        return top.Length > 0
            && !string.Equals(top, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase)
            && bound.Contains(DesktopPetService.AppKey, StringComparer.OrdinalIgnoreCase)
            && bound.Contains(top, StringComparer.OrdinalIgnoreCase);
    }
}
