using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace BridgeOne;

/// <summary>Farben und kleine Bausteine der Oberfläche. Folgt dem hellen oder dunklen Windows-Design.</summary>
static class Ui
{
    static readonly bool Dark = Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    static SolidColorBrush B(string light, string dark)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark ? dark : light));
        b.Freeze();
        return b;
    }

    public static bool IsDark => Dark;

    // Zwei Seiten, eine Brücke: Ton für Claude, Grün für ChatGPT. Alles andere bleibt ruhig.
    public static readonly SolidColorBrush Back = B("#F4F2EE", "#1A1C1F"), Card = B("#FFFFFF", "#25282C"), Line = B("#DEDAD2", "#3A3F45"),
        Ink = B("#1C1D20", "#F3F2EF"), Soft = B("#5D5E63", "#AEB1B6"), Accent = B("#1C1D20", "#F3F2EF"), OnAccent = B("#FFFFFF", "#1A1C1F"),
        Off = B("#CFCBC2", "#4A4F56"), Bad = B("#A3271B", "#FF9C8D"), Claude = B("#C8603C", "#E5835F"), Gpt = B("#0C8465", "#37C49A");

    public static LinearGradientBrush Span()
    {
        var g = new LinearGradientBrush(Claude.Color, Gpt.Color, 0);
        g.Freeze();
        return g;
    }

    public static TextBlock Text(string text, double size = 14, Brush? color = null, bool bold = false, double top = 0) => new()
    {
        Text = text, FontSize = size, Foreground = color ?? Ink, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, top, 0, 0), LineHeight = size * 1.42,
    };

    static ControlTemplate ButtonTemplate(CornerRadius radius)
    {
        var border = new FrameworkElementFactory(typeof(Border), "box");
        border.SetValue(Border.CornerRadiusProperty, radius);
        foreach (var (target, source) in new[] { (Border.BackgroundProperty, Control.BackgroundProperty), (Border.BorderBrushProperty, Control.BorderBrushProperty),
                     (Border.BorderThicknessProperty, Control.BorderThicknessProperty), (Border.PaddingProperty, Control.PaddingProperty) })
            border.SetValue(target, new TemplateBindingExtension(source));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };
        void On(DependencyProperty property, object value, double opacity)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(UIElement.OpacityProperty, opacity, "box"));
            template.Triggers.Add(trigger);
        }
        On(UIElement.IsMouseOverProperty, true, .9);
        On(ButtonBase.IsPressedProperty, true, .78);
        On(UIElement.IsEnabledProperty, false, .5);
        return template;
    }

    static Style FocusRing(double radius)
    {
        var ring = new FrameworkElementFactory(typeof(Rectangle));
        ring.SetValue(Shape.StrokeProperty, Ink);
        ring.SetValue(Shape.StrokeThicknessProperty, 2.0);
        ring.SetValue(Rectangle.RadiusXProperty, radius);
        ring.SetValue(Rectangle.RadiusYProperty, radius);
        ring.SetValue(FrameworkElement.MarginProperty, new Thickness(-4));
        var style = new Style();
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = ring }));
        return style;
    }

    public static Button Button(string text, Action click, bool primary = true)
    {
        var b = new Button
        {
            Content = text, FontSize = 14.5, FontWeight = FontWeights.SemiBold, MinHeight = 46, Padding = new Thickness(18, 8, 18, 8), Cursor = Cursors.Hand,
            Background = primary ? Accent : Card, Foreground = primary ? OnAccent : Ink, BorderBrush = primary ? Accent : Line, BorderThickness = new Thickness(1),
            Template = ButtonTemplate(new CornerRadius(8)), FocusVisualStyle = FocusRing(11), Margin = new Thickness(0, 10, 0, 0),
        };
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Link(string text, Action click)
    {
        var b = new Button
        {
            Content = new TextBlock(new Underline(new Run(text))), FontSize = 14, Foreground = Soft, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 6, 10, 6), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Center,
            Template = ButtonTemplate(new CornerRadius(6)), FocusVisualStyle = FocusRing(8),
        };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Der große Knopf. Eingeschaltet trägt er den Verlauf der Brücke.</summary>
    public static Button Power(bool on, Action click)
    {
        var symbol = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 32,4 L 32,30 M 15,12 A 28,28 0 1 0 49,12"), StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, Stroke = on ? Brushes.White : Soft, HorizontalAlignment = HorizontalAlignment.Center,
        };
        var label = Text(on ? "An" : "Aus", 24, on ? Brushes.White : Soft, true, 8);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var b = new Button
        {
            Width = 176, Height = 176, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Center, BorderThickness = new Thickness(on ? 0 : 2), BorderBrush = Line,
            Background = on ? new LinearGradientBrush(new GradientStopCollection { new(Color.FromRgb(0xC0, 0x55, 0x31), 0), new(Color.FromRgb(0x2B, 0x2D, 0x31), .5), new(Color.FromRgb(0x0A, 0x7B, 0x5D), 1) }, 20) : Card,
            Content = new StackPanel { Children = { symbol, label } }, Template = ButtonTemplate(new CornerRadius(88)), FocusVisualStyle = FocusRing(92),
        };
        AutomationProperties.SetName(b, on ? "BridgeOne ist an. Ausschalten" : "BridgeOne ist aus. Einschalten");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Kippschalter mit Beschriftung. Die ganze Zeile ist anklickbar.</summary>
    public static CheckBox Switch(string text, string detail, bool value, Action<bool> changed)
    {
        var row = new FrameworkElementFactory(typeof(DockPanel));
        row.SetValue(System.Windows.Controls.Panel.BackgroundProperty, Brushes.Transparent);
        var track = new FrameworkElementFactory(typeof(Border), "track");
        track.SetValue(DockPanel.DockProperty, Dock.Right);
        track.SetValue(FrameworkElement.WidthProperty, 44.0);
        track.SetValue(FrameworkElement.HeightProperty, 24.0);
        track.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 0, 0, 0));
        track.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        track.SetValue(Border.BackgroundProperty, Off);
        var knob = new FrameworkElementFactory(typeof(Ellipse), "knob");
        knob.SetValue(FrameworkElement.WidthProperty, 18.0);
        knob.SetValue(FrameworkElement.HeightProperty, 18.0);
        knob.SetValue(Shape.FillProperty, Brushes.White);
        knob.SetValue(FrameworkElement.MarginProperty, new Thickness(3));
        knob.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        track.AppendChild(knob);
        row.AppendChild(track);
        row.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = row };
        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, Gpt, "track"));
        on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
        template.Triggers.Add(on);

        var box = new CheckBox
        {
            IsChecked = value, Cursor = Cursors.Hand, Template = template, FocusVisualStyle = FocusRing(8),
            Content = new StackPanel { Children = { Text(text, 14.5, bold: true), Text(detail, 13, Soft, top: 1) } },
        };
        AutomationProperties.SetName(box, text);
        AutomationProperties.SetHelpText(box, detail);
        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    public static Border Divider() => new() { Height = 1, Background = Line, Margin = new Thickness(0, 13, 0, 13) };

    /// <summary>Auswahl 1 bis 5.</summary>
    public static UniformGrid Numbers(int value, Action<int> changed)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 10, -3, 0) };
        for (var n = 1; n <= Settings.HardLimit; n++)
        {
            var number = n;
            var selected = n == value;
            var b = Button(n.ToString(), () => changed(number), selected);
            b.MinHeight = 40; b.Padding = new Thickness(0); b.Margin = new Thickness(3, 0, 3, 0);
            AutomationProperties.SetName(b, $"Höchstens {n}" + (selected ? ", ausgewählt" : ""));
            grid.Children.Add(b);
        }
        return grid;
    }

    public static Border Panel(UIElement child, double top = 12) => new()
    {
        Background = Card, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
        Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, top, 0, 0), Child = child,
    };
}
