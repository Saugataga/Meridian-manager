using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace Meridian.LoaderApp;

/// <summary>
/// Views in Ascension Sandbox's own colours (the game's UiTheme palette, as in Meridian.UI.UiColors):
/// ink background, dark panels in thin gold frames with gold corners, EB Garamond headings in gold,
/// parchment text, square buttons. No italics.
/// </summary>
internal sealed class Ui
{
    public static readonly Color Ink = Color.ParseColor("#07060A");
    public static readonly Color PanelColor = Color.ParseColor("#14111B");
    public static readonly Color Hover = Color.ParseColor("#2A2336");
    public static readonly Color Parchment = Color.ParseColor("#D9C9A3");
    public static readonly Color Dim = Color.ParseColor("#8A8070");
    public static readonly Color Disabled = Color.ParseColor("#4A4352");
    public static readonly Color Gold = Color.ParseColor("#E8C66E");
    public static readonly Color GoldDark = Color.ParseColor("#B8913F");
    public static readonly Color GoldDeep = Color.ParseColor("#5A4520");
    public static readonly Color Jade = Color.ParseColor("#8FDECC");
    public static readonly Color Blood = Color.ParseColor("#D0573F");

    private readonly Context ctx;
    public Typeface Title { get; }
    public Typeface Body { get; } = Typeface.Create("sans-serif", TypefaceStyle.Normal)!;

    public Ui(Context ctx)
    {
        this.ctx = ctx;
        Typeface? title = null;
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                title = new Typeface.Builder(ctx.Assets!, "fonts/EBGaramond.ttf").SetFontVariationSettings("'wght' 600")!.Build();
            title ??= Typeface.CreateFromAsset(ctx.Assets, "fonts/EBGaramond.ttf");
        }
        catch (Exception)
        {
        }
        Title = title ?? Typeface.Serif!;
    }

    public int Dp(float v) => (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, v, ctx.Resources!.DisplayMetrics);

    public TextView Text(string text, Color? color = null, float sp = 16)
    {
        var t = new TextView(ctx) { Text = text };
        t.SetTextColor(color ?? Parchment);
        t.SetTextSize(ComplexUnitType.Sp, sp);
        t.Typeface = Body;
        t.SetLineSpacing(0, 1.15f);
        return t;
    }

    public TextView Heading(string text, float sp = 24)
    {
        TextView t = Text(text, Gold, sp);
        t.Typeface = Title;
        t.LetterSpacing = 0.02f;
        return t;
    }

    /// <summary>A thin gold rule under a heading, as the game draws under its titles.</summary>
    public View Rule()
    {
        var v = new View(ctx);
        v.SetBackgroundColor(GoldDeep);
        v.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Math.Max(1, Dp(1))) { TopMargin = Dp(6), BottomMargin = Dp(10) };
        return v;
    }

    /// <summary>A framed panel: dark fill, thin frame, gold corners.</summary>
    public LinearLayout Panel()
    {
        var p = new LinearLayout(ctx) { Orientation = Android.Widget.Orientation.Vertical };
        p.Background = new FrameDrawable(this, PanelColor);
        p.SetPadding(Dp(18), Dp(16), Dp(18), Dp(18));
        p.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(16) };
        return p;
    }

    /// <summary>A square button with a gold frame; <paramref name="primary"/> ones are larger and brighter.</summary>
    public TextView Button(string text, Action onClick, bool primary = false)
    {
        TextView b = Text(text, Gold, primary ? 19 : 16);
        if (primary)
            b.Typeface = Title;
        b.Gravity = GravityFlags.Center;
        b.SetPadding(Dp(14), Dp(primary ? 14 : 10), Dp(14), Dp(primary ? 14 : 10));
        b.Clickable = true;
        b.Focusable = true;
        b.Background = ButtonBackground(primary ? GoldDark : GoldDeep, primary ? Dp(1.5f) : Dp(1));
        b.SetTextColor(new ColorStateList(
            [[-Android.Resource.Attribute.StateEnabled], []],
            [Disabled.ToArgb(), (primary ? Gold : Parchment).ToArgb()]));
        b.Click += (_, _) => onClick();
        b.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(10) };
        return b;
    }

    private StateListDrawable ButtonBackground(Color frame, int width)
    {
        GradientDrawable Fill(Color fill, Color stroke)
        {
            var d = new GradientDrawable();
            d.SetColor(fill.ToArgb());
            d.SetStroke(Math.Max(1, width), stroke);
            d.SetCornerRadius(0);
            return d;
        }
        var s = new StateListDrawable();
        s.AddState([-Android.Resource.Attribute.StateEnabled], Fill(Ink, Disabled));
        s.AddState([Android.Resource.Attribute.StatePressed], Fill(Hover, Gold));
        s.AddState([], Fill(Ink, frame));
        return s;
    }

    /// <summary>An On/Off toggle button, as the game's own settings use.</summary>
    public TextView Toggle(bool on, Action<bool> changed)
    {
        TextView t = Text("", null, 15);
        t.Gravity = GravityFlags.Center;
        t.SetMinWidth(Dp(64));
        t.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
        t.Clickable = true;
        bool state = on;
        void Show()
        {
            t.Text = state ? "On" : "Off";
            t.SetTextColor(state ? Gold : Dim);
            var d = new GradientDrawable();
            d.SetColor((state ? Hover : Ink).ToArgb());
            d.SetStroke(Math.Max(1, Dp(1)), state ? GoldDark : GoldDeep);
            t.Background = d;
        }
        Show();
        t.Click += (_, _) =>
        {
            state = !state;
            Show();
            changed(state);
        };
        return t;
    }

    /// <summary>Panel frame: fill, a thin dark-gold outline, and short bright corners.</summary>
    private sealed class FrameDrawable(Ui ui, Color fill) : Drawable
    {
        private readonly Paint paint = new(PaintFlags.AntiAlias);

        public override void Draw(Canvas canvas)
        {
            Rect b = Bounds;
            paint.SetStyle(Paint.Style.Fill);
            paint.Color = fill;
            canvas.DrawRect(b, paint);

            float w = Math.Max(1, ui.Dp(1));
            float h = w / 2;
            paint.SetStyle(Paint.Style.Stroke);
            paint.StrokeWidth = w;
            paint.Color = GoldDeep;
            canvas.DrawRect(b.Left + h, b.Top + h, b.Right - h, b.Bottom - h, paint);

            float len = ui.Dp(14), cw = ui.Dp(2), c = cw / 2;
            paint.StrokeWidth = cw;
            paint.Color = GoldDark;
            float l = b.Left + c, t = b.Top + c, r = b.Right - c, btm = b.Bottom - c;
            canvas.DrawLine(l, t, l + len, t, paint); canvas.DrawLine(l, t, l, t + len, paint);
            canvas.DrawLine(r, t, r - len, t, paint); canvas.DrawLine(r, t, r, t + len, paint);
            canvas.DrawLine(l, btm, l + len, btm, paint); canvas.DrawLine(l, btm, l, btm - len, paint);
            canvas.DrawLine(r, btm, r - len, btm, paint); canvas.DrawLine(r, btm, r, btm - len, paint);
        }

        public override void SetAlpha(int alpha) => paint.Alpha = alpha;
        public override void SetColorFilter(ColorFilter? colorFilter) => paint.SetColorFilter(colorFilter);
        public override int Opacity => (int)Format.Opaque;
    }
}
