namespace Meridian;

/// <summary>
/// Game-wide events any mod can subscribe to. All are raised on the main thread.
/// A handler that throws is logged and skipped; the others still run.
/// </summary>
public static class Events
{
    /// <summary>The game's main screen is ready. Fired once per run.</summary>
    public static event Action? GameReady;

    /// <summary>Every frame, once the game is ready. Keep handlers cheap.</summary>
    public static event Action? Frame;

    /// <summary>A journey was loaded or left, or the player's character changed (e.g. rebirth).</summary>
    public static event Action? JourneyChanged;

    /// <summary>The game saved the current journey.</summary>
    public static event Action? Saved;

    internal static void RaiseGameReady() => Raise(GameReady, nameof(GameReady));
    internal static void RaiseFrame() => Raise(Frame, nameof(Frame));
    internal static void RaiseJourneyChanged() => Raise(JourneyChanged, nameof(JourneyChanged));
    internal static void RaiseSaved() => Raise(Saved, nameof(Saved));

    private static readonly HashSet<Delegate> reported = new();

    private static void Raise(Action? handlers, string name)
    {
        if (handlers == null)
            return;
        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception e)
            {
                // Frame handlers would flood the log: report each failing handler once.
                if (reported.Add(handler))
                    Log.Error($"A {name} handler from {handler.Method.DeclaringType?.Assembly.GetName().Name} failed.", e);
            }
        }
    }
}
