using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace BridgeOne;

/// <summary>
/// Das Bild oben im Fenster: links Claude, rechts ChatGPT, dazwischen eine Hängebrücke aus zwei feinen Linien.
/// Eine Seite bekommt Farbe, sobald sie verbunden ist. Ist BridgeOne an, wandern Punkte in beide Richtungen.
/// </summary>
sealed class BridgeView : Border
{
    const double W = 392, H = 158, Tile = 68, Left = 78, Right = W - Left, Top = 22, Deck = Top + Tile / 2 + 12;
    readonly Canvas scene = new() { Width = W, Height = H, HorizontalAlignment = HorizontalAlignment.Center };

    public BridgeView()
    {
        Height = H; ClipToBounds = true; Child = scene;
        Set(false, false);
    }

    public void Set(bool claude, bool gpt, bool open = false)
    {
        scene.Children.Clear();
        open &= claude && gpt;
        double from = Left + Tile / 2 + 8, to = Right - Tile / 2 - 8, high = Top + 12;
        Brush line = open ? new LinearGradientBrush(Ui.Claude.Color, Ui.Gpt.Color, 0) : Ui.Track;
        for (var i = 1; i <= 9; i++)
        {
            var t = i / 10.0;
            var x = from + (to - from) * t;
            Add(new Line { X1 = x, X2 = x, Y1 = high + (Deck - 4 - high) * 4 * t * (1 - t), Y2 = Deck, Stroke = Ui.Track, StrokeThickness = 1 });
        }
        Add(new Path { Data = new PathGeometry([new PathFigure(new Point(from, high), [new QuadraticBezierSegment(new Point((from + to) / 2, 2 * (Deck - 4) - high), new Point(to, high), true)], false)]),
            Stroke = line, StrokeThickness = 2 });
        Add(new Rectangle { Width = to - from, Height = 2.5, RadiusX = 1.25, RadiusY = 1.25, Fill = line }, from, Deck);
        if (open && SystemParameters.ClientAreaAnimation)
        {
            Dot(Ui.Claude, from, to, 0); Dot(Ui.Gpt, to, from, 1.6);
        }
        Side("Claude", AppLogo.Claude, "\uE8BD", Left, claude, Ui.Claude);
        Side("ChatGPT", AppLogo.ChatGpt, "\uE8F2", Right, gpt, Ui.Gpt);
        AutomationProperties.SetName(this, $"Claude: {State(claude)}, ChatGPT: {State(gpt)}");
    }

    static string State(bool on) => on ? "Verbunden" : "Nicht verbunden";

    void Add(UIElement e, double x = 0, double y = 0)
    {
        Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
        scene.Children.Add(e);
    }

    /// <summary>Das echte App-Logo, unverändert in Form und Farbe. Ist die Seite nicht verbunden, ist es nur blasser.</summary>
    void Logo(AppLogo logo, double x, bool on)
    {
        var size = logo.Tile ? Tile : Tile * .64;
        var image = new Image { Source = logo.Image, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        Add(new Border { Width = Tile, Height = Tile, CornerRadius = new CornerRadius(16), Child = image, Opacity = on ? 1 : .38,
            Background = logo.Tile ? null : logo.Light ? Brushes.Black : Brushes.White }, x - Tile / 2, Top);
        if (!logo.Tile) Add(new Border { Width = Tile, Height = Tile, CornerRadius = new CornerRadius(16), BorderBrush = Ui.Rim, BorderThickness = new Thickness(1) }, x - Tile / 2, Top);
    }

    void Side(string name, AppLogo? logo, string glyph, double x, bool on, SolidColorBrush color)
    {
        if (logo is not null) Logo(logo, x, on);
        else
        {
            var icon = Ui.Icon(glyph, 30, on ? Brushes.White : Ui.Soft);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            Add(new Border { Width = Tile, Height = Tile, CornerRadius = new CornerRadius(19), Background = on ? color : Ui.Fill, Opacity = on && Ui.Glass ? .88 : 1 }, x - Tile / 2, Top);
            // Lichtkante und ein Schimmer von oben, wie bei gewölbtem Glas
            var shine = new LinearGradientBrush(Color.FromArgb(0x59, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
            Add(new Border { Width = Tile, Height = Tile, CornerRadius = new CornerRadius(19), BorderBrush = Ui.Rim, BorderThickness = new Thickness(Ui.Glass ? 1.2 : 0), Background = Ui.Glass ? shine : null, Child = icon }, x - Tile / 2, Top);
        }
        void Label(string text, double size, Brush brush, bool bold, double y)
        {
            var label = Ui.Text(text, size, brush, bold);
            label.Width = 140; label.TextAlignment = TextAlignment.Center;
            Add(label, x - 70, y);
        }
        Label(name, 14, Ui.Ink, true, Top + Tile + 9);
        Label(State(on), 12, Ui.Soft, false, Top + Tile + 29);
    }

    /// <summary>Ein Punkt, der ruhig über die Brücke wandert und an beiden Enden ausblendet.</summary>
    void Dot(SolidColorBrush color, double from, double to, double delay)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Fill = color, Opacity = 0 };
        Add(dot, from - 4, Deck - 2.75);
        var time = new Duration(TimeSpan.FromSeconds(3.2));
        var begin = TimeSpan.FromSeconds(delay);
        dot.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(from - 4, to - 4, time)
            { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        dot.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames { Duration = time, BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever, KeyFrames =
            [new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)), new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.18)), new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.82)), new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1))] });
    }
}
