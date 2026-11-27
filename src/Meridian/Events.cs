namespace Meridian;

/// <summary>Game-wide events any mod can subscribe to. Handlers that throw are logged and skipped.</summary>
public static class Events
{
    /// <summary>The game's main screen is ready (main thread). Fired once per run.</summary>
    public static event Action? GameReady;

    internal static void RaiseGameReady() => Raise(GameReady, nameof(GameReady));

    private static void Raise(Action? handlers, string name)
    {
        if (handlers == null)
            return;
        foreach (Action handler in handlers.GetInvocationList().Cast<Action>())
        {
            try
            {
                handler();
            }
            catch (Exception e)
            {
                Log.Error($"A {name} handler from {handler.Method.DeclaringType?.Assembly.GetName().Name} failed.", e);
            }
        }
    }
}
