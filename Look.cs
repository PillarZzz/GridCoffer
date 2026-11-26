using System;
using System.Collections.Generic;
using StreamReader = System.IO.StreamReader;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AccountBook
{
    internal static class Look
    {
        public const string Ink = "#1D1D1F", InkSecondary = "#424245", Quiet = "#666973", Faint = "#8E929E",
            Blue = "#0071E3", BlueDeep = "#005BB5", BlueSoft = "#E8F3FF",
            Line = "#DCE0E9", LineStrong = "#C9CFD9", Page = "#F0F2F6", Rail = "#E8EAEF",
            Danger = "#D70015", Success = "#248A3D", Gold = "#FFAC33";

        static readonly Dictionary<string, Brush> colors = new Dictionary<string, Brush>();
        static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Segoe UI");

        public static Brush B(string hex)
        {
            Brush color;
            if (!colors.TryGetValue(hex, out color))
            {
                color = (Brush)new BrushConverter().ConvertFromString(hex);
                color.Freeze();
                colors[hex] = color;
            }
            return color;
        }

        public static LinearGradientBrush Grad(string topHex, string bottomHex, bool horizontal = false)
        {
            var g = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(topHex),
                (Color)ColorConverter.ConvertFromString(bottomHex),
                new Point(0, 0),
                horizontal ? new Point(1, 0) : new Point(0, 1));
            g.Freeze();
            return g;
        }

        public static DropShadowEffect Shadow(double blur = 22, double depth = 5, double opacity = 0.06, string color = "#000000")
        {
            var fx = new DropShadowEffect
            {
                Color = (Color)ColorConverter.ConvertFromString(color),
                Direction = 270,
                ShadowDepth = depth,
                BlurRadius = blur,
                Opacity = opacity
            };
            fx.Freeze();
            return fx;
        }

        // Zero-reblur elevated Apple surface: DropShadowEffect lives on a childless sibling Border
        // so interactive child updates (typing, hovering rows, scrolling) never trigger GPU blur passes.
        public static Grid ElevatedCard(UIElement child, int radius = 18, double blur = 28, double depth = 7, double opacity = 0.075, string borderHex = "#D8DCE6")
        {
            var host = new Grid();
            var shadowPlate = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(radius),
                IsHitTestVisible = false,
                Effect = Shadow(blur, depth, opacity)
            };
            var surface = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(radius),
                BorderBrush = B(borderHex),
                BorderThickness = new Thickness(1),
                Child = child
            };
            var rim = new Border
            {
                CornerRadius = new CornerRadius(Math.Max(4, radius - 1)),
                Margin = new Thickness(1),
                BorderBrush = B("#90FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                IsHitTestVisible = false
            };
            host.Children.Add(shadowPlate);
            host.Children.Add(surface);
            host.Children.Add(rim);
            return host;
        }

        public static TextBlock Text(string value, double size = 14, string color = Ink, bool strong = false)
        {
            var tb = new TextBlock
            {
                Text = value,
                FontSize = size,
                Foreground = B(color),
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            if (size >= 20)
                TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
            return tb;
        }

        public static TextBlock Mono(string value, double size = 13, string color = InkSecondary, bool strong = false)
        {
            var tb = Text(value, size, color, strong);
            tb.FontFamily = MonoFont;
            return tb;
        }

        static readonly Dictionary<string, string> icons = new Dictionary<string, string>{
            {"plus","M12,5 L12,19 M5,12 L19,12"},
            {"search","M19.5,19.5 L15.5,15.5 M16.8,10.5 A6.3,6.3 0 1 1 4.2,10.5 A6.3,6.3 0 1 1 16.8,10.5"},
            {"all","M4.5,4.5 L10.2,4.5 10.2,10.2 4.5,10.2 Z M13.8,4.5 L19.5,4.5 19.5,10.2 13.8,10.2 Z M4.5,13.8 L10.2,13.8 10.2,19.5 4.5,19.5 Z M13.8,13.8 L19.5,13.8 19.5,19.5 13.8,19.5 Z"},
            {"lock","M6,10.5 L18,10.5 Q19.5,10.5 19.5,12 L19.5,18.5 Q19.5,20 18,20 L6,20 Q4.5,20 4.5,18.5 L4.5,12 Q4.5,10.5 6,10.5 Z M8,10.5 L8,7.2 A4,4 0 1 1 16,7.2 L16,10.5 M12,14.2 L12,16.5"},
            {"shield","M12,3 L19,6 L19,11.8 C19,16.4 15.9,19.8 12,21 C8.1,19.8 5,16.4 5,11.8 L5,6 Z M9.2,12 L11.2,14 L15.2,9.8"},
            {"more","M4,8 L20,8 M4,16 L20,16 M9,5 L9,11 M15,13 L15,19"},
            {"copy","M9,8 L18.5,8 Q19.5,8 19.5,9 L19.5,19 Q19.5,20 18.5,20 L9,20 Q8,20 8,19 L8,9 Q8,8 9,8 Z M6,16 L5.5,16 Q4.5,16 4.5,15 L4.5,5 Q4.5,4 5.5,4 L14.5,4 Q15.5,4 15.5,5"},
            {"edit","M4.5,19.5 L8.5,18.3 19.2,7.6 16.4,4.8 5.7,15.5 Z M14,7.2 L16.8,10"},
            {"columns","M3.5,5 L20.5,5 20.5,19 3.5,19 Z M9.5,5 L9.5,19 M15,5 L15,19"},
            {"web","M12,3 A9,9 0 1 1 11.9,3 M3,12 L21,12 M12,3 C6,8 6,16 12,21 C18,16 18,8 12,3"},
            {"link","M10,6 L5.5,6 Q4.5,6 4.5,7 L4.5,18.5 Q4.5,19.5 5.5,19.5 L17,19.5 Q18,19.5 18,18.5 L18,14 M13,4.5 L19.5,4.5 19.5,11 M19.5,4.5 L10.5,13.5"},
            {"down","M5,9 L12,16 19,9"},
            {"close","M6,6 L18,18 M6,18 L18,6"},
            {"min","M5,12.5 L19,12.5"},
            {"max","M5.5,5.5 L18.5,5.5 18.5,18.5 5.5,18.5 Z"},
            {"restore","M8.5,5.5 L18.5,5.5 18.5,15.5 M5.5,8.5 L15.5,8.5 15.5,18.5 5.5,18.5 Z"},
            {"check","M4.5,12.5 L9.5,17.5 19.5,6.5"},
            {"folder","M3.5,7 L3.5,18.5 Q3.5,19.8 4.8,19.8 L19.2,19.8 Q20.5,19.8 20.5,18.5 L20.5,8.5 12.8,8.5 10.2,5.5 4.8,5.5 Q3.5,5.5 3.5,7 Z"},
            {"backup","M12,3.5 L12,14 M7.5,9.5 L12,14.5 16.5,9.5 M4.5,15 L4.5,19.5 19.5,19.5 19.5,15"},
            {"import","M4.5,8 L4.5,4.5 19.5,4.5 19.5,19.5 14,19.5 M2.5,14 L13,14 M9.2,10.2 L13,14 9.2,17.8"},
            {"key","M14.5,5.5 A4.5,4.5 0 1 1 10.5,12.8 L7.5,15.8 5.5,15.8 5.5,18.8 2.8,18.8 2.8,15.5 9.8,8.5 A4.5,4.5 0 0 1 14.5,5.5"},
            {"arrow","M5,12 L19,12 M13.5,6.5 L19,12 13.5,17.5"},
            {"chevron","M9,6 L15,12 9,18"},
            {"bin","M4.5,7 L19.5,7 M7,7 L8,19.5 16,19.5 17,7 M9.5,4.2 L14.5,4.2"},
            {"eye","M2.5,12 C5,7.2 8.2,5.5 12,5.5 C15.8,5.5 19,7.2 21.5,12 C19,16.8 15.8,18.5 12,18.5 C8.2,18.5 5,16.8 2.5,12 Z M14.8,12 A2.8,2.8 0 1 1 9.2,12 A2.8,2.8 0 1 1 14.8,12"},
            {"eyeoff","M3.5,3.5 L20.5,20.5 M10.6,5.7 C11.1,5.6 11.5,5.5 12,5.5 C15.8,5.5 19,7.2 21.5,12 C20.7,13.6 19.7,14.9 18.5,15.9 M6.2,8.1 C4.7,9.1 3.5,10.4 2.5,12 C5,16.8 8.2,18.5 12,18.5 C13.5,18.5 14.9,18.2 16.2,17.7"},
            {"sparkle","M12,3 L13.8,9.2 L20,11 L13.8,12.8 L12,19 L10.2,12.8 L4,11 L10.2,9.2 Z M18.5,4 L19.2,6.2 L21.4,6.9 L19.2,7.6 L18.5,9.8 L17.8,7.6 L15.6,6.9 L17.8,6.2 Z"},
            {"alert","M12,4 L20.5,19 L3.5,19 Z M12,10 L12,14 M12,16.8 L12,17.2"},
            {"book","M5,3 L19,3 Q20,3 20,5 L20,20 6,20 Q4,20 4,18 L4,5 Q4,3 5,3 Z M4,16 L20,16 M14,3 L14,10 16,8 18,10 18,3"},
            {"sort","M8,5 L8,19 M4.5,8.5 L8,5 11.5,8.5 M16,19 L16,5 M12.5,15.5 L16,19 19.5,15.5"},
            {"folderplus","M3.5,7 L3.5,18.5 Q3.5,19.8 4.8,19.8 L19.2,19.8 Q20.5,19.8 20.5,18.5 L20.5,8.5 12.8,8.5 10.2,5.5 4.8,5.5 Q3.5,5.5 3.5,7 Z M12,11.5 L12,16.5 M9.5,14 L14.5,14"},
            {"image","M4,5 L20,5 Q21,5 21,6 L21,18 Q21,19 20,19 L4,19 Q3,19 3,18 L3,6 Q3,5 4,5 Z M8.5,10 A1.5,1.5 0 1 1 8.5,7 A1.5,1.5 0 1 1 8.5,10 M4,17 L9.5,12 L13.5,15.5 L16.5,12.5 L20.5,17"},
            {"refresh","M19.5,12 A7.5,7.5 0 1 1 17.2,6.6 M19.5,4.5 L19.5,9.5 14.5,9.5"}
        };

        public static FrameworkElement Icon(string name, double size = 16, string color = Quiet, double stroke = 1.65)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(icons[name]),
                Stroke = B(color),
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            });
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        public static Border Box(string color, int radius = 0, string edge = null)
        {
            return new Border
            {
                Background = B(color),
                BorderBrush = edge == null ? null : B(edge),
                BorderThickness = new Thickness(edge == null ? 0 : 1),
                CornerRadius = new CornerRadius(radius)
            };
        }

        public static Border Pill(string text, string bg = "#ECECF0", string fg = Quiet, double fontSize = 11.5, bool strong = true)
        {
            var b = Box(bg, 11);
            b.Padding = new Thickness(8.5, 2.5, 8.5, 2.5);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Child = Text(text, fontSize, fg, strong);
            return b;
        }

        public static Grid Cols(params double[] widths)
        {
            var g = new Grid();
            foreach (var w in widths)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(-w, GridUnitType.Star) : w == 0 ? GridLength.Auto : new GridLength(w) });
            return g;
        }

        public static Grid Rows(params double[] heights)
        {
            var g = new Grid();
            foreach (var h in heights)
                g.RowDefinitions.Add(new RowDefinition { Height = h < 0 ? new GridLength(-h, GridUnitType.Star) : h == 0 ? GridLength.Auto : new GridLength(h) });
            return g;
        }

        public static void At(Grid g, UIElement child, int row = 0, int col = 0)
        {
            Grid.SetRow(child, row);
            Grid.SetColumn(child, col);
            g.Children.Add(child);
        }

        public static Button Button(string title, Action run, string style = "ButtonBase", string icon = null)
        {
            var b = new Button { Style = (Style)Application.Current.FindResource(style) };
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string color = style == "Primary" ? "#FFFFFF"
                : style == "Danger" ? Danger
                : style == "Plain" ? InkSecondary
                : style == "SoftPill" ? InkSecondary
                : Ink;
            if (icon != null)
            {
                var i = Icon(icon, style == "SoftPill" ? 13.5 : 15, color);
                if (title.Length > 0)
                    i.Margin = new Thickness(0, 0, 6.5, 0);
                content.Children.Add(i);
            }
            if (title.Length > 0)
                content.Children.Add(Text(title, style == "SoftPill" ? 12.5 : 13, color, true));
            b.Content = content;
            AutomationProperties.SetName(b, title);
            b.Click += delegate { run(); };
            return b;
        }

        // Apple-style Squircle Keybook ("钥匙本") App Icon Mark
        public static Border Mark(double size = 34)
        {
            var tile = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(Math.Max(7, Math.Round(size * 0.27))),
                Background = Grad("#1F95FF", "#005FD9"),
                BorderBrush = B("#0055C2"),
                BorderThickness = new Thickness(1)
            };
            var host = new Grid();
            host.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(Math.Max(6, Math.Round(size * 0.25))),
                BorderThickness = new Thickness(0, 1, 0, 0),
                BorderBrush = B("#40FFFFFF"),
                IsHitTestVisible = false
            });
            var c = new Canvas { Width = 32, Height = 32 };
            // White hardcover book
            c.Children.Add(new Path { Data = Geometry.Parse("M9.1,4.6 L22.9,4.6 Q25.5,4.6 25.5,7.2 L25.5,24.8 Q25.5,27.4 22.9,27.4 L9.1,27.4 Q6.5,27.4 6.5,24.8 L6.5,7.2 Q6.5,4.6 9.1,4.6 Z"), Fill = Brushes.White });
            // Soft ice-blue bound spine on left edge of book
            c.Children.Add(new Path { Data = Geometry.Parse("M9.1,4.6 L10.2,4.6 L10.2,27.4 L9.1,27.4 Q6.5,27.4 6.5,24.8 L6.5,7.2 Q6.5,4.6 9.1,4.6 Z"), Fill = B("#D6EAFF") });
            c.Children.Add(new Path { Data = Geometry.Parse("M10.2,4.6 L10.2,27.4"), Stroke = B("#B4D6FC"), StrokeThickness = 0.75 });
            // Golden Key emblem centered on book cover
            var keyBrush = Grad("#FFB426", "#E67A00");
            var bow = new Ellipse { Width = 5.5, Height = 5.5, Stroke = keyBrush, StrokeThickness = 2.2 };
            Canvas.SetLeft(bow, 14.95);
            Canvas.SetTop(bow, 8.85);
            c.Children.Add(bow);
            c.Children.Add(new Path
            {
                Data = Geometry.Parse("M17.7,14.8 L17.7,23.2 M18.3,19.0 L21.1,19.0 M18.3,21.9 L20.5,21.9"),
                Stroke = keyBrush,
                StrokeThickness = 2.05,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            host.Children.Add(new Viewbox { Child = c });
            tile.Child = host;
            return tile;
        }

        // Smart 4-Tier Website Icon (KDBX Custom PNG -> Preset -> 50+ Brands -> Semantic Category -> Apple Gradient Monogram)
        public static Border SiteIcon(Book book, KeePassLib.PwGroup site, double size)
        {
            return SiteIcons.Render(book, site, size);
        }

        public static Border Initial(string name, double size)
        {
            return SiteIcons.RenderSmart(name, "", size);
        }

        public static TextBox Input(string value, string hint)
        {
            return new TextBox { Text = value ?? "", Tag = hint ?? "", VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        public static StackPanel Field(string label, UIElement control)
        {
            var wrap = new StackPanel();
            var text = Text(label, 12.5, InkSecondary, true);
            text.Margin = new Thickness(1, 0, 0, 6);
            wrap.Children.Add(text);
            wrap.Children.Add(control);
            AutomationProperties.SetName(control, label);
            return wrap;
        }

        public static Border Rule()
        {
            return new Border { Height = 1, Background = B(Line) };
        }

        public static T Gap<T>(T el, double l, double t, double r, double b) where T : FrameworkElement
        {
            el.Margin = new Thickness(l, t, r, b);
            return el;
        }

        public static void PasswordStrength(string pwd, out int score, out string label, out string color)
        {
            if (string.IsNullOrEmpty(pwd))
            {
                score = 0; label = ""; color = Faint; return;
            }
            int classes = 0;
            bool lower = false, upper = false, digit = false, sym = false;
            foreach (char c in pwd)
            {
                if (char.IsLower(c)) lower = true;
                else if (char.IsUpper(c)) upper = true;
                else if (char.IsDigit(c)) digit = true;
                else sym = true;
            }
            if (lower) classes++;
            if (upper) classes++;
            if (digit) classes++;
            if (sym) classes++;
            int pts = 0;
            if (pwd.Length >= 6) pts++;
            if (pwd.Length >= 10) pts++;
            if (pwd.Length >= 14) pts++;
            if (classes >= 2) pts++;
            if (classes >= 3 && pwd.Length >= 10) pts++;
            if (classes >= 4 && pwd.Length >= 14) pts++;
            if (pwd.Length < 6 || pts <= 1) { score = 1; label = "较弱"; color = "#D70015"; }
            else if (pts <= 3) { score = 2; label = "一般"; color = "#C97000"; }
            else if (pts <= 4) { score = 3; label = "较强"; color = "#0071E3"; }
            else { score = 4; label = "很强"; color = "#248A3D"; }
        }

        public static Grid StrengthMeter(out Action<string> update)
        {
            var g = Cols(-1, 5, -1, 5, -1, 5, -1, 10, 0);
            g.Margin = new Thickness(1, 8, 1, 0);
            g.Visibility = Visibility.Collapsed;
            var bars = new Border[4];
            for (int i = 0; i < 4; i++)
            {
                bars[i] = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = B("#E5E5EA") };
                At(g, bars[i], 0, i * 2);
            }
            var lbl = Text("", 11.5, Quiet, true);
            At(g, lbl, 0, 8);
            update = delegate (string pwd)
            {
                int score; string text, color;
                PasswordStrength(pwd, out score, out text, out color);
                if (score == 0) { g.Visibility = Visibility.Collapsed; return; }
                g.Visibility = Visibility.Visible;
                for (int i = 0; i < 4; i++)
                    bars[i].Background = B(i < score ? color : "#E5E5EA");
                lbl.Text = text;
                lbl.Foreground = B(color);
            };
            return g;
        }
    }
}
