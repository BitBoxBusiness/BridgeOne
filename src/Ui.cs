using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace BridgeOne;

/// <summary>
/// Farben und Bausteine der Oberfläche nach Apples Gestaltungsregeln: ruhiger Grund, gruppierte Listen, eine Hauptaktion pro Seite.
/// Folgt dem hellen oder dunklen Windows-Design und dem Kontrastmodus.
/// </summary>
static class Ui
{
    public static readonly bool Dark = Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    static SolidColorBrush B(string light, string dark, string? strongLight = null, string? strongDark = null)
    {
        if (SystemParameters.HighContrast) (light, dark) = (strongLight ?? light, strongDark ?? dark);
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark ? dark : light));
        b.Freeze();
        return b;
    }

    // Farbe tragen nur die Hauptaktion (Blau), eingeschaltete Schalter (Grün) und die beiden Seiten der Brücke.
    public static readonly SolidColorBrush Back = B("#F5F5F7", "#1C1C1E", "#FFFFFF", "#000000"), Card = B("#FFFFFF", "#2C2C2E", "#FFFFFF", "#000000"),
        Line = B("#E3E3E6", "#3E3E41", "#000000", "#FFFFFF"), Ink = B("#1D1D1F", "#F5F5F7", "#000000", "#FFFFFF"), Soft = B("#64646A", "#A8A8AF", "#000000", "#FFFFFF"),
        Accent = B("#0066CC", "#0A6FDB"), Tint = B("#0066CC", "#5AB0FF"), Fill = B("#E8E8ED", "#3A3A3D"), Track = B("#D2D2D7", "#48484C", "#6E6E73", "#A1A1A6"),
        Off = B("#8E8E93", "#6E6E73"), On = B("#248A3D", "#2FA84F"), Warn = B("#B25000", "#FFB340"), Bad = B("#C9191E", "#FF8A82"),
        Claude = B("#D9704C", "#D9704C"), Gpt = B("#10926F", "#17A17C");

    static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI"), Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static TextBlock Text(string text, double size = 14, Brush? color = null, bool bold = false, double top = 0)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = color ?? Ink, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, top, 0, 0), LineHeight = size * (size >= 20 ? 1.2 : 1.4),
        };
        if (size >= 20) t.FontFamily = Display;
        return t;
    }

    public static TextBlock Title(string text) => Text(text, 26, bold: true);

    public static TextBlock Icon(string glyph, double size, Brush color) => new()
        { Text = glyph, FontFamily = Icons, FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center };

    static ControlTemplate ButtonTemplate(CornerRadius radius, Brush? hover = null)
    {
        var border = new FrameworkElementFactory(typeof(Border), "box");
        border.SetValue(Border.CornerRadiusProperty, radius);
        foreach (var (target, source) in new[] { (Border.BackgroundProperty, Control.BackgroundProperty), (Border.PaddingProperty, Control.PaddingProperty) })
            border.SetValue(target, new TemplateBindingExtension(source));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };
        void When(DependencyProperty property, object value, DependencyProperty what, object to)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(what, to, "box"));
            template.Triggers.Add(trigger);
        }
        if (hover is null) When(UIElement.IsMouseOverProperty, true, UIElement.OpacityProperty, .9);
        else When(UIElement.IsMouseOverProperty, true, Border.BackgroundProperty, hover);
        When(ButtonBase.IsPressedProperty, true, UIElement.OpacityProperty, .7);
        When(UIElement.IsEnabledProperty, false, UIElement.OpacityProperty, .45);
        return template;
    }

    static Style FocusRing(double radius, double outside = 3)
    {
        var ring = new FrameworkElementFactory(typeof(Rectangle));
        ring.SetValue(Shape.StrokeProperty, Tint);
        ring.SetValue(Shape.StrokeThicknessProperty, 2.5);
        ring.SetValue(Rectangle.RadiusXProperty, radius);
        ring.SetValue(Rectangle.RadiusYProperty, radius);
        ring.SetValue(FrameworkElement.MarginProperty, new Thickness(-outside));
        var style = new Style();
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = ring }));
        return style;
    }

    static Button Plain(object content, Action click, string name, double radius, Thickness padding, Brush background, Brush? hover = null)
    {
        var b = new Button
        {
            Content = content, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = background, Padding = padding,
            BorderThickness = new Thickness(0), Template = ButtonTemplate(new CornerRadius(radius), hover), FocusVisualStyle = FocusRing(radius, 0),
        };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Kapsel über die ganze Breite. Blau ist nur die eine Hauptaktion der Seite.</summary>
    public static Button Button(string text, Action click, bool primary = true)
    {
        var b = Plain(text, click, text, 22, new Thickness(20, 8, 20, 9), primary ? Accent : Fill);
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.FontSize = 15; b.FontWeight = FontWeights.SemiBold; b.MinHeight = 44; b.Margin = new Thickness(0, 10, 0, 0);
        b.Foreground = primary ? Brushes.White : Ink;
        b.FocusVisualStyle = FocusRing(25);
        return b;
    }

    /// <summary>Zurück zur vorigen Seite, oben links.</summary>
    public static Button Back_(string to, Action click)
    {
        var arrow = Icon("\uE76B", 12, Tint);
        arrow.Margin = new Thickness(0, 1, 6, 0);
        var b = Plain(new StackPanel { Orientation = Orientation.Horizontal, Children = { arrow, Text(to, 14.5, Tint) } }, click, "Zurück zu " + to, 8, new Thickness(8, 5, 10, 6), Brushes.Transparent, Fill);
        b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-8, 0, 0, 10);
        return b;
    }

    /// <summary>Der Hauptschalter: Zustand als Text, rechts ein großer Schieber. Die ganze Fläche ist anklickbar.</summary>
    public static Button Power(bool on, string title, string detail, bool animate, Action click)
    {
        const double travel = 24;
        var slide = new TranslateTransform(on ? travel : 0, 0);
        if (animate && SystemParameters.ClientAreaAnimation)
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(on ? 0 : travel, on ? travel : 0, new Duration(TimeSpan.FromMilliseconds(200)))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        var track = new Border
        {
            Width = 60, Height = 36, CornerRadius = new CornerRadius(18), Background = on ? On : Off, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new Ellipse { Width = 30, Height = 30, Fill = Brushes.White, Margin = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = slide },
        };
        DockPanel.SetDock(track, Dock.Right);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(title, 21, bold: true), Text(detail, 13, Soft, top: 2) } };
        var b = Plain(new DockPanel { Children = { track, words } }, click, on ? "BridgeOne ist an. Ausschalten" : "BridgeOne ist aus. Einschalten", 14, new Thickness(16, 14, 16, 15), Card);
        b.Margin = new Thickness(0, 4, 0, 0);
        return b;
    }

    /// <summary>Eine Zeile in einer Gruppe: Symbol, Text, Wert, Pfeil. Mit checked statt des Pfeils ein Haken für die Auswahl.</summary>
    public static Button Row(string? glyph, string text, Action click, string? value = null, UIElement? below = null, bool? check = null)
    {
        var row = new DockPanel();
        var end = Icon(check is null ? "\uE76C" : "\uE73E", check is null ? 11 : 15, check is null ? Soft : check.Value ? Tint : Brushes.Transparent);
        end.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(end, Dock.Right);
        row.Children.Add(end);
        if (glyph is not null)
        {
            var icon = Icon(glyph, 18, Tint);
            icon.Margin = new Thickness(0, 0, 14, 0);
            row.Children.Add(icon);
        }
        if (value is not null)
        {
            var side = Text(value, 14, Soft);
            side.VerticalAlignment = VerticalAlignment.Center; side.MaxWidth = 150; side.TextTrimming = TextTrimming.CharacterEllipsis; side.TextWrapping = TextWrapping.NoWrap;
            side.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(side, Dock.Right);
            row.Children.Add(side);
        }
        var label = Text(text, 14.5);
        label.VerticalAlignment = VerticalAlignment.Center; label.TextTrimming = TextTrimming.CharacterEllipsis; label.TextWrapping = TextWrapping.NoWrap;
        row.Children.Add(below is null ? label : new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, below } });
        var b = Plain(row, click, text + (value is null ? "" : ", " + value) + (check == true ? ", ausgewählt" : ""), 10, new Thickness(12, 10, 12, 11), Brushes.Transparent, Fill);
        b.MinHeight = 46;
        return b;
    }

    /// <summary>Balken für das verbrauchte Kontingent mit einem erklärenden Satz.</summary>
    public static StackPanel Usage(UsageWindow w)
    {
        var free = (int)Math.Floor(100 - w.Used);
        var name = w.Minutes switch { 0 => "Kontingent", < 1440 => $"{Math.Max(1, w.Minutes / 60)} Std.", 1440 => "Tag", 10080 => "Woche", _ => $"{w.Minutes / 1440} Tage" };
        var when = w.Reset is not { } at ? "" : at.Date == DateTime.Today ? $", neu um {at:HH:mm}" : $", neu am {at:dd.MM.} um {at:HH:mm}";
        var color = free <= 0 ? Bad : free <= 15 ? Warn : Tint;
        var bar = new Grid { Height = 5, Margin = new Thickness(0, 6, 0, 0), ColumnDefinitions = {
            new ColumnDefinition { Width = new GridLength(Math.Max(0.001, w.Used), GridUnitType.Star) }, new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 100 - w.Used), GridUnitType.Star) } } };
        var back = new Border { Background = Track, CornerRadius = new CornerRadius(2.5) };
        Grid.SetColumnSpan(back, 2);
        bar.Children.Add(back);
        if (w.Used > 0) bar.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(2.5), MinWidth = 5 });
        return new StackPanel { Children = { bar, Text($"{name}: {(free <= 0 ? "aufgebraucht" : $"{free} % frei")}{when}", 12.5, free <= 0 ? Bad : Soft, top: 3) } };
    }

    /// <summary>Drei Striche für die Einrichtung; erledigte und aktuelle sind gefüllt.</summary>
    public static UniformGrid Steps(int step)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 0, -3, 12) };
        for (var n = 1; n <= 3; n++) grid.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(3, 0, 3, 0), Background = n <= step ? Accent : Track });
        return grid;
    }

    /// <summary>Kippschalter mit Beschriftung. Die ganze Zeile ist anklickbar.</summary>
    public static CheckBox Switch(string text, string detail, bool value, Action<bool> changed)
    {
        var row = new FrameworkElementFactory(typeof(DockPanel));
        row.SetValue(System.Windows.Controls.Panel.BackgroundProperty, Brushes.Transparent);
        var track = new FrameworkElementFactory(typeof(Border), "track");
        track.SetValue(DockPanel.DockProperty, Dock.Right);
        track.SetValue(FrameworkElement.WidthProperty, 46.0);
        track.SetValue(FrameworkElement.HeightProperty, 28.0);
        track.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 0, 0, 0));
        track.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        track.SetValue(Border.BackgroundProperty, Off);
        var knob = new FrameworkElementFactory(typeof(Ellipse), "knob");
        knob.SetValue(FrameworkElement.WidthProperty, 23.0);
        knob.SetValue(FrameworkElement.HeightProperty, 23.0);
        knob.SetValue(Shape.FillProperty, Brushes.White);
        knob.SetValue(FrameworkElement.MarginProperty, new Thickness(2.5));
        knob.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        track.AppendChild(knob);
        row.AppendChild(track);
        row.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = row };
        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, On, "track"));
        on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
        template.Triggers.Add(on);

        var box = new CheckBox
        {
            IsChecked = value, Cursor = Cursors.Hand, Template = template, FocusVisualStyle = FocusRing(8, 4),
            Content = new StackPanel { Children = { Text(text, 14.5), Text(detail, 12.5, Soft, top: 1) } },
        };
        AutomationProperties.SetName(box, text);
        AutomationProperties.SetHelpText(box, detail);
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return box;
    }

    public static Border Divider(double space = 12) => new() { Height = 1, Background = Line, Margin = new Thickness(0, space, 0, space) };

    /// <summary>Auswahl 1 bis 5 als zusammenhängende Leiste.</summary>
    public static Border Numbers(int value, Action<int> changed)
    {
        var grid = new UniformGrid { Rows = 1 };
        for (var n = 1; n <= Settings.HardLimit; n++)
        {
            var number = n;
            var b = Plain(n.ToString(), () => changed(number), $"Höchstens {n}" + (n == value ? ", ausgewählt" : ""), 8, new Thickness(0), n == value ? Accent : Brushes.Transparent);
            b.HorizontalContentAlignment = HorizontalAlignment.Center; b.Height = 30; b.FontSize = 14;
            b.FontWeight = n == value ? FontWeights.SemiBold : FontWeights.Normal; b.Foreground = n == value ? Brushes.White : Ink;
            grid.Children.Add(b);
        }
        return new Border { Background = Fill, CornerRadius = new CornerRadius(10), Padding = new Thickness(2), Margin = new Thickness(0, 8, 0, 0), Child = grid };
    }

    public static TextBox Input(string text, string name)
    {
        var frame = new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        frame.SetValue(Border.BackgroundProperty, Fill);
        frame.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 8));
        frame.AppendChild(new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost"));
        var box = new TextBox { Text = text, MaxLength = 30, FontSize = 14.5, Foreground = Ink, CaretBrush = Ink, SelectionBrush = Accent,
            Template = new ControlTemplate(typeof(TextBox)) { VisualTree = frame }, FocusVisualStyle = FocusRing(10, 1), Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetName(box, name);
        return box;
    }

    /// <summary>Kleine Überschrift über einer Gruppe.</summary>
    public static TextBlock Section(string text)
    {
        var t = Text(text, 13, Soft, bold: true);
        t.Margin = new Thickness(16, 20, 16, 0);
        return t;
    }

    /// <summary>Kleiner Hinweis unter einer Gruppe.</summary>
    public static TextBlock Note(string text)
    {
        var t = Text(text, 12.5, Soft);
        t.Margin = new Thickness(16, 7, 16, 0);
        return t;
    }

    /// <summary>Gruppe aus Zeilen, mit feinen Linien dazwischen.</summary>
    public static Border Group(IEnumerable<UIElement> rows, double top = 7)
    {
        var list = new StackPanel();
        foreach (var row in rows)
        {
            if (list.Children.Count > 0) list.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(12, 2, 12, 2) });
            list.Children.Add(row);
        }
        var panel = Panel(list, top);
        panel.Padding = new Thickness(4);
        return panel;
    }

    public static Border Panel(UIElement child, double top = 12) => new()
    {
        Background = Card, CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, top, 0, 0), Child = child,
        BorderBrush = Line, BorderThickness = new Thickness(SystemParameters.HighContrast ? 1 : 0),
    };
}
