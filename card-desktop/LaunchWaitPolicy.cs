namespace CardDesk;

/// <summary>
/// Decides which card slots an ApplyConfiguration pass must keep polling for
/// after launching missing applications. Only launches attempted by the current
/// pass may delay it: a pre-existing missing window (for example an app that
/// cannot be embedded) or a card this pass was not asked to launch must never
/// block unrelated switches and removals.
/// </summary>
public static class LaunchWaitPolicy
{
    public static int[] PendingLaunches(IEnumerable<int> launchedSlots, IReadOnlyList<IntPtr> handles)
    {
        return launchedSlots
            .Where(slot => slot >= 0 && slot < handles.Count && handles[slot] == IntPtr.Zero)
            .Distinct()
            .OrderBy(slot => slot)
            .ToArray();
    }
}
