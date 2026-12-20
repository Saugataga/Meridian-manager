namespace Meridian.Patcher;

/// <summary>A failure with a message meant for the player.</summary>
public sealed class PatcherException(string message) : Exception(message);
