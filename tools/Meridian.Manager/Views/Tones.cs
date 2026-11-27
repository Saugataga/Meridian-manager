using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Meridian.Manager.ViewModels;

namespace Meridian.Manager.Views;

/// <summary>
/// <c>views:Tones.Tone="{Binding SomeTone}"</c> colours a control's text from the theme tokens.
/// The brush is a live resource reference, so it follows Light/Dark switches like DynamicResource does.
/// </summary>
public static class Tones
{
    public static readonly AttachedProperty<Tone> ToneProperty =
        AvaloniaProperty.RegisterAttached<Control, Tone>("Tone", typeof(Tones), Tone.Text);

    private static readonly AttachedProperty<IDisposable?> SubscriptionProperty =
        AvaloniaProperty.RegisterAttached<Control, IDisposable?>("Subscription", typeof(Tones));

    static Tones()
    {
        ToneProperty.Changed.AddClassHandler<Control>((control, e) => Apply(control, (Tone)e.NewValue!));
    }

    public static Tone GetTone(Control control) => control.GetValue(ToneProperty);
    public static void SetTone(Control control, Tone value) => control.SetValue(ToneProperty, value);

    public static string Key(Tone tone) => tone switch
    {
        Tone.Muted => "MutedBrush",
        Tone.Faint => "FaintBrush",
        Tone.Primary => "PrimaryBrush",
        Tone.Healthy => "HealthyBrush",
        Tone.Attention => "AttentionBrush",
        Tone.Error => "ErrorBrush",
        _ => "TextBrush",
    };

    private static void Apply(Control control, Tone tone)
    {
        control.GetValue(SubscriptionProperty)?.Dispose();
        IDisposable binding = control.Bind(TextElement.ForegroundProperty, control.GetResourceObservable(Key(tone)));
        control.SetValue(SubscriptionProperty, binding);
    }
}
