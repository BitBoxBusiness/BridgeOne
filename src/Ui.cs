using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

    // Ruhige, kühle Flächen. Farbe bekommen nur die beiden Seiten der Brücke (BridgeView) und eingeschaltete Schalter.
    public static readonly SolidColorBrush Back = B("#F5F7F8", "#171C20"), Card = B("#FFFFFF", "#20272C"), Line = B("#DCE2E6", "#333D44"),
        Ink = B("#14212B", "#F1F4F6"), Soft = B("#55636D", "#A9B5BD"), Accent = B("#14212B", "#F1F4F6"), OnAccent = B("#FFFFFF", "#14212B"),
        Hover = B("#EEF2F4", "#2A333A"), Off = B("#8896A0", "#5A6871"), Bad = B("#A3271B", "#FF9C8D"), Gpt = B("#0C8465", "#1F9C79"), Night = B("#14212B", "#111A21");

    static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI"), Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static TextBlock Text(string text, double size = 14, Brush? color = null, bool bold = false, double top = 0)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = color ?? Ink, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, top, 0, 0), LineHeight = size * (size >= 20 ? 1.25 : 1.42),
        };
        if (size >= 20) t.FontFamily = Display;
        return t;
    }

    static TextBlock Icon(string glyph, double size, Brush color) => new()
        { Text = glyph, FontFamily = Icons, FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center };

    static ControlTemplate ButtonTemplate(CornerRadius radius, Brush? hover = null)
    {
        var border = new FrameworkElementFactory(typeof(Border), "box");
        border.SetValue(Border.CornerRadiusProperty, radius);
        foreach (var (target, source) in new[] { (Border.BackgroundProperty, Control.BackgroundProperty), (Border.BorderBrushProperty, Control.BorderBrushProperty),
                     (Border.BorderThicknessProperty, Control.BorderThicknessProperty), (Border.PaddingProperty, Control.PaddingProperty) })
            border.SetValue(target, new TemplateBindingExtension(source));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };
        void On(DependencyProperty property, object value, double opacity)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(UIElement.OpacityProperty, opacity, "box"));
            template.Triggers.Add(trigger);
        }
        if (hover is null) On(UIElement.IsMouseOverProperty, true, .9);
        else
        {
            var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(Border.BackgroundProperty, hover, "box"));
            template.Triggers.Add(over);
        }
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
            Background = primary ? Accent : Card, Foreground = primary ? OnAccent : Ink, BorderBrush = Line, BorderThickness = new Thickness(primary ? 0 : 1),
            Template = ButtonTemplate(new CornerRadius(8), primary ? null : Hover), FocusVisualStyle = FocusRing(11), Margin = new Thickness(0, 10, 0, 0),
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

    /// <summary>Der Hauptschalter: Zustand als Text, rechts ein großer Schieber. Die ganze Fläche ist anklickbar.</summary>
    public static Button Power(bool on, string title, string detail, bool animate, Action click)
    {
        const double travel = 30;
        var slide = new TranslateTransform(on ? travel : 0, 0);
        if (animate && SystemParameters.ClientAreaAnimation)
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(on ? 0 : travel, on ? travel : 0, new Duration(TimeSpan.FromMilliseconds(180)))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        var track = new Border
        {
            Width = 70, Height = 40, CornerRadius = new CornerRadius(20), Background = on ? Gpt : Off, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new Ellipse { Width = 30, Height = 30, Fill = Brushes.White, Margin = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = slide },
        };
        DockPanel.SetDock(track, Dock.Right);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(title, 25, bold: true), Text(detail, 14, Soft, top: 2) } };
        var b = new Button
        {
            Content = new DockPanel { Children = { track, words } }, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 72,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Template = ButtonTemplate(new CornerRadius(8)), FocusVisualStyle = FocusRing(10),
        };
        AutomationProperties.SetName(b, on ? "BridgeOne ist an. Ausschalten" : "BridgeOne ist aus. Einschalten");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Eine Zeile zum Öffnen: Symbol, Text, Pfeil.</summary>
    public static Button Row(string glyph, string text, Action click)
    {
        var icon = Icon(glyph, 18, Ink);
        icon.Margin = new Thickness(0, 0, 14, 0);
        var arrow = Icon("\uE76C", 12, Soft);
        DockPanel.SetDock(arrow, Dock.Right);
        var label = Text(text, 14.5, bold: true);
        label.VerticalAlignment = VerticalAlignment.Center;
        var b = new Button
        {
            Content = new DockPanel { Children = { icon, arrow, label } }, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 50,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(12, 8, 12, 8), Template = ButtonTemplate(new CornerRadius(7), Hover), FocusVisualStyle = FocusRing(10),
        };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Drei Striche für die Einrichtung; erledigte und aktuelle sind gefüllt.</summary>
    public static UniformGrid Steps(int step)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 0, -3, 12) };
        for (var n = 1; n <= 3; n++) grid.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(3, 0, 3, 0), Background = n <= step ? Gpt : Line });
        return grid;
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
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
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
