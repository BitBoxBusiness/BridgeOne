using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace BridgeOne;

/// <summary>
/// Das Bild oben im Fenster: eine Hängebrücke am Abend. Der linke Pfeiler gehört Claude, der rechte ChatGPT.
/// Ein Pfeiler leuchtet, sobald seine Seite verbunden ist. Ist BridgeOne an, fahren Lichter in beide Richtungen.
/// </summary>
sealed class BridgeView : Border
{
    const double W = 404, H = 206, Left = 104, Right = W - Left, Top = 30, Deck = 112, Water = 138;
    static readonly SolidColorBrush Claude = Brush("#F0906B"), Gpt = Brush("#45D1A6"), Idle = Brush("#566A78"), Quiet = Brush("#A9B8C2");
    readonly Canvas scene = new() { Width = W, Height = H, HorizontalAlignment = HorizontalAlignment.Center };

    public BridgeView()
    {
        Height = H; ClipToBounds = true; Child = scene;
        var sky = new LinearGradientBrush(Ui.Night.Color, Color.FromRgb(0x24, 0x40, 0x4F), 90);
        sky.Freeze();
        Background = sky;
        Set(false, false);
    }

    public void Set(bool claude, bool gpt, bool open = false)
    {
        scene.Children.Clear();
        open &= claude && gpt;
        Add(new Rectangle { Width = W * 4, Height = H - Water, Fill = Ui.Night, Opacity = .55 }, -W * 1.5, Water);

        // Tragseile und Hänger; y folgt der Bézierkurve des mittleren Seils
        Brush cable = open ? Gradient() : Idle;
        for (var i = 1; i <= 13; i++)
        {
            var t = i / 14.0;
            var x = Bezier(t, Left, Left + 56, Right - 56, Right);
            Add(new Line { X1 = x, X2 = x, Y1 = Bezier(t, Top, Deck + 14, Deck + 14, Top), Y2 = Deck, Stroke = cable is LinearGradientBrush ? Mix(t) : Idle, StrokeThickness = 1, Opacity = .55 });
        }
        Add(Curve($"M {Left},{Top} C {Left + 56},{Deck + 14} {Right - 56},{Deck + 14} {Right},{Top}", cable));
        Add(Curve($"M {Left},{Top} C {Left - 30},{Deck - 30} {Left - 70},{Deck - 6} -30,{Deck}", open ? Claude : Idle));
        Add(Curve($"M {Right},{Top} C {Right + 30},{Deck - 30} {Right + 70},{Deck - 6} {W + 30},{Deck}", open ? Gpt : Idle));

        // Fahrbahn
        Add(new Rectangle { Width = W * 4, Height = 7, Fill = Brush("#3E5563") }, -W * 1.5, Deck);
        if (open && SystemParameters.ClientAreaAnimation)
        {
            Light(Claude, Deck + .5, 0, false); Light(Gpt, Deck + 3.5, 1.1, true);
            Light(Claude, Deck + .5, 2.6, false); Light(Gpt, Deck + 3.5, 3.5, true);
        }
        Side("Claude", Left, claude, Claude);
        Side("ChatGPT", Right, gpt, Gpt);
        AutomationProperties.SetName(this, $"Claude: {State(claude)}, ChatGPT: {State(gpt)}");
    }

    static string State(bool on) => on ? "verbunden" : "nicht verbunden";

    static SolidColorBrush Brush(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }

    static LinearGradientBrush Gradient()
    {
        var g = new LinearGradientBrush(Claude.Color, Gpt.Color, 0);
        g.Freeze();
        return g;
    }

    static SolidColorBrush Mix(double t) => new(Color.Add(Color.Multiply(Claude.Color, (float)(1 - t)), Color.Multiply(Gpt.Color, (float)t)));

    static double Bezier(double t, double a, double b, double c, double d) =>
        (1 - t) * (1 - t) * (1 - t) * a + 3 * (1 - t) * (1 - t) * t * b + 3 * (1 - t) * t * t * c + t * t * t * d;

    static System.Windows.Shapes.Path Curve(string data, Brush stroke) => new() { Data = Geometry.Parse(data), Stroke = stroke, StrokeThickness = 2.5 };

    void Add(UIElement e, double x = 0, double y = 0)
    {
        Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
        scene.Children.Add(e);
    }

    void Side(string name, double x, bool on, SolidColorBrush color)
    {
        Brush fill = on ? color : Idle;
        if (on)
        {
            var clear = Color.FromArgb(0, color.Color.R, color.Color.G, color.Color.B);
            Add(new Ellipse { Width = 120, Height = 120, Opacity = .3, Fill = new RadialGradientBrush(color.Color, clear) }, x - 60, Top - 56);
        }
        Add(new Rectangle { Width = 9, Height = Water - Top + 6, RadiusX = 4.5, RadiusY = 4.5, Fill = fill }, x - 4.5, Top - 6);
        Add(new Rectangle { Width = 25, Height = 7, RadiusX = 2, RadiusY = 2, Fill = fill }, x - 12.5, Water - 4);

        void Label(string text, double size, Brush brush, bool bold, double y)
        {
            var label = Ui.Text(text, size, brush, bold);
            label.Width = 150; label.TextAlignment = TextAlignment.Center;
            Add(label, x - 75, y);
        }
        Label(name, 15.5, Brushes.White, true, Water + 12);
        Label(State(on), 12.5, on ? color : Quiet, false, Water + 34);
    }

    /// <summary>Ein Licht mit Schweif, das über die ganze Fahrbahn fährt.</summary>
    void Light(SolidColorBrush color, double y, double delay, bool back)
    {
        var clear = Color.FromArgb(0, color.Color.R, color.Color.G, color.Color.B);
        var light = new Rectangle { Width = 34, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = new LinearGradientBrush(back ? color.Color : clear, back ? clear : color.Color, 0) };
        Add(light, -60, y);
        light.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(back ? W + 20 : -54, back ? -54 : W + 20, new Duration(TimeSpan.FromSeconds(5.2)))
            { BeginTime = TimeSpan.FromSeconds(delay), RepeatBehavior = RepeatBehavior.Forever });
    }
}
