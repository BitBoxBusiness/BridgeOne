using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace BridgeOne;

/// <summary>
/// Die Brücke oben im Fenster: links Claude, rechts ChatGPT. Jede Seite bekommt Farbe, sobald sie verbunden ist.
/// Ist BridgeOne an, wandert Licht in beide Richtungen über den Bogen.
/// </summary>
sealed class BridgeView : Canvas
{
    const double W = 348, Deck = 74, Left = 46, Right = W - 46;
    const string Arch = "M 46,74 C 108,8 240,8 302,74";
    static readonly SolidColorBrush Idle = Ui.Off;

    public BridgeView()
    {
        Width = W; Height = 118; HorizontalAlignment = HorizontalAlignment.Center;
        Set(false, false);
    }

    public void Set(bool claude, bool gpt, bool open = false)
    {
        Children.Clear();
        var both = claude && gpt;
        Brush road = both && open ? Ui.Span() : Idle;
        // Hänger vom Bogen zur Fahrbahn; y folgt der Bézierkurve des Bogens
        for (var i = 1; i <= 9; i++)
        {
            var t = i / 10.0;
            var x = Bezier(t, Left, 108, 240, Right);
            Add(new Line { X1 = x, X2 = x, Y1 = Bezier(t, Deck, 8, 8, Deck), Y2 = Deck, Stroke = Idle, StrokeThickness = 1.5, Opacity = .7 });
        }
        Add(new Line { X1 = Left, X2 = Right, Y1 = Deck, Y2 = Deck, StrokeThickness = 3, Stroke = Idle });
        Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(Arch), StrokeThickness = 5, Stroke = road, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        if (both && open && SystemParameters.ClientAreaAnimation) { Light(Ui.Claude, 0, false); Light(Ui.Gpt, 1.6, true); }
        Side("Claude", Left, claude, Ui.Claude);
        Side("ChatGPT", Right, gpt, Ui.Gpt);
        AutomationProperties.SetName(this, $"Claude: {(claude ? "verbunden" : "nicht verbunden")}, ChatGPT: {(gpt ? "verbunden" : "nicht verbunden")}");
    }

    static double Bezier(double t, double a, double b, double c, double d) =>
        (1 - t) * (1 - t) * (1 - t) * a + 3 * (1 - t) * (1 - t) * t * b + 3 * (1 - t) * t * t * c + t * t * t * d;

    void Add(UIElement e) => Children.Add(e);

    void Side(string name, double x, bool on, Brush color)
    {
        var dot = new Ellipse { Width = 26, Height = 26, Fill = on ? color : Ui.Back, Stroke = on ? color : Idle, StrokeThickness = 3 };
        SetLeft(dot, x - 13); SetTop(dot, Deck - 13);
        Add(dot);
        if (on)
        {
            var check = new Polyline { Points = [new(x - 5, Deck), new(x - 1.5, Deck + 4), new(x + 5.5, Deck - 4)], Stroke = Ui.IsDark ? Ui.Back : Brushes.White, StrokeThickness = 2.5,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            Add(check);
        }
        var label = Ui.Text(name, 13.5, on ? Ui.Ink : Ui.Soft, true);
        label.Width = 92; label.TextAlignment = TextAlignment.Center;
        SetLeft(label, x - 46); SetTop(label, Deck + 19);
        Add(label);
    }

    void Light(Brush color, double delay, bool back)
    {
        var geometry = PathGeometry.CreateFromGeometry(Geometry.Parse(back ? "M 302,74 C 240,8 108,8 46,74" : Arch));
        geometry.Freeze();
        var light = new Ellipse { Width = 11, Height = 11, Fill = Ui.Back, Stroke = color, StrokeThickness = 3.5, Opacity = 0 };
        var move = new TranslateTransform(-5.5, -5.5);
        light.RenderTransform = move;
        Add(light);
        var time = new Duration(TimeSpan.FromSeconds(3.2));
        var begin = TimeSpan.FromSeconds(delay);
        DoubleAnimationUsingPath Along(PathAnimationSource source) => new() { PathGeometry = geometry, Source = source, Duration = time, BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever };
        SetLeft(light, 0); SetTop(light, 0);
        light.BeginAnimation(LeftProperty, Along(PathAnimationSource.X));
        light.BeginAnimation(TopProperty, Along(PathAnimationSource.Y));
        light.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 1, time) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });
    }
}
