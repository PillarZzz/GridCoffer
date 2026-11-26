using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using KeePassLib;

namespace AccountBook
{
    using L = Look;
    internal sealed partial class MainWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [StructLayout(LayoutKind.Sequential)] struct DwmMargins { public int Left, Right, Top, Bottom; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref DwmMargins margins);

        bool nativeRounded;
        void ApplyNativeChrome(bool maximized)
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                // Windows 11 native hardware-rounded corners (2 = Round, 1 = DoNotRound when maximized)
                int corner = maximized ? 1 : 2;
                int hr = DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
                if (hr == 0)
                {
                    nativeRounded = true;
                    windowFrame.BorderThickness = new Thickness(0);
                    // Subtle cool-silver native rounded perimeter border (COLORREF 0x00BBGGRR for #C4C9D6)
                    int borderColor = 0x00D6C9C4;
                    DwmSetWindowAttribute(hwnd, 34, ref borderColor, sizeof(int));
                }
                // Extend 1px bottom frame so Windows DWM renders full native floating window drop shadow
                var m = new DwmMargins { Left = 0, Right = 0, Top = 0, Bottom = maximized ? 0 : 1 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);
            }
            catch { /* Gracefully ignored on older OS builds */ }
        }
        Book book;
        AutoUnlock autoUnlock;
        bool otherMode;
        bool revealPasswords;
        readonly HashSet<string> collapsedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Border windowFrame;
        Grid shell, stage, overlay, headerActions, space;
        Grid main, rail;
        StackPanel modalBody, modalFooter;
        Border modalFooterBox;
        Border toastHost;
        DispatcherTimer toastTimer;
        Button maxButton;
        TextBox search;
        TextBlock status;
        Button defaultAction, underlyingDefault;
        DataGrid table;
        string selected, query = "";

        PwGroup ActiveSite
        {
            get
            {
                return selected == null || !book.IsOpen ? null : book.SiteById(selected);
            }
        }

        public MainWindow(Book store)
        {
            book = store;
            Title = App.DisplayName;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 14;
            Foreground = L.B(L.Ink);
            Width = Math.Min(1180, SystemParameters.WorkArea.Width);
            Height = Math.Min(736, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(820, Width);
            MinHeight = Math.Min(580, Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Background = L.B(L.Page);
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(10) });

            // Unified full-window layered shell (Apple full-height split-view with specular top rim)
            shell = new Grid { Background = L.B(L.Page) };
            var innerRim = new Border
            {
                BorderBrush = L.B("#D8FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                IsHitTestVisible = false
            };
            Panel.SetZIndex(innerRim, 30);
            shell.Children.Add(innerRim);

            windowFrame = new Border
            {
                Background = L.B(L.Page),
                BorderBrush = L.B("#C9CFD9"),
                BorderThickness = new Thickness(1),
                Child = shell
            };
            Content = windowFrame;
            TextOptions.SetTextRenderingMode(shell, TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(shell, TextFormattingMode.Display);

            SourceInitialized += delegate { ApplyNativeChrome(WindowState == WindowState.Maximized); };

            stage = new Grid();
            shell.Children.Add(stage);

            // Floating Top-Right Chrome Controls
            var chromeBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Height = 50,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Panel.SetZIndex(chromeBar, 5);

            headerActions = L.Cols(0, 0, 0);
            headerActions.Margin = new Thickness(0, 0, 4, 0);
            headerActions.VerticalAlignment = VerticalAlignment.Center;
            chromeBar.Children.Add(headerActions);

            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            controls.Children.Add(WindowIcon("最小化", "min", delegate { WindowState = WindowState.Minimized; }));
            maxButton = WindowIcon("最大化或还原", "max", ToggleMax);
            controls.Children.Add(maxButton);
            controls.Children.Add(CloseWindowIcon());
            chromeBar.Children.Add(controls);
            shell.Children.Add(chromeBar);

            // Lightweight macOS HUD Toast
            toastHost = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 24),
                CornerRadius = new CornerRadius(22),
                Padding = new Thickness(16, 9, 18, 9),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                RenderTransform = new TranslateTransform(0, 0)
            };
            Panel.SetZIndex(toastHost, 20);
            shell.Children.Add(toastHost);

            toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            toastTimer.Tick += delegate
            {
                toastTimer.Stop();
                HideToast();
            };

            StateChanged += delegate
            {
                bool maxed = WindowState == WindowState.Maximized;
                windowFrame.BorderThickness = new Thickness(maxed || nativeRounded ? 0 : 1);
                windowFrame.Padding = new Thickness(maxed ? 7 : 0);
                ApplyNativeChrome(maxed);
                if (maxButton != null)
                    maxButton.Content = L.Icon(maxed ? "restore" : "max", 13.5, L.InkSecondary, 1.55);
            };
            Closing += delegate (object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!FinishCell())
                    e.Cancel = true;
            };
            Closed += delegate
            {
                StopUnlock();
                CancelCellGesture();
                if (toastTimer != null) toastTimer.Stop();
                book.FlushUseStats();
                book.Dispose();
            };
            SizeChanged += delegate
            {
                if (space != null)
                    space.ColumnDefinitions[0].Width = new GridLength(ActualWidth < 990 ? 204 : 244);
            };
            PreviewKeyDown += OnKeys;
            PreviewMouseDown += OnWindowPreviewMouseDown;
            Deactivated += delegate
            {
                if (copyOnLeave != null)
                    copyOnLeave();
            };
            Gate();
        }

        void OnTitleDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
                ToggleMax();
            else if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        Button WindowIcon(string name, string glyph, Action act)
        {
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Plain"),
                Width = 34,
                Height = 30,
                MinHeight = 30,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                ToolTip = name,
                Content = L.Icon(glyph, 13.5, L.InkSecondary, 1.55)
            };
            AutomationProperties.SetName(b, name);
            b.Click += delegate { act(); };
            return b;
        }

        Button CloseWindowIcon()
        {
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("WindowClose"),
                Width = 34,
                Height = 30,
                Margin = new Thickness(2, 0, 0, 0),
                ToolTip = "关闭",
                Foreground = L.B(L.InkSecondary)
            };
            var canvas = new Canvas { Width = 24, Height = 24 };
            var path = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M6,6 L18,18 M6,18 L18,6"),
                StrokeThickness = 1.65,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            canvas.Children.Add(path);
            b.Content = new Viewbox { Width = 13.5, Height = 13.5, Child = canvas };
            AutomationProperties.SetName(b, "关闭");
            b.Click += delegate { Close(); };
            return b;
        }

        void ToggleMax()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        void OnKeys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && overlay != null)
            {
                HideModal();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && overlay == null && search != null && search.IsKeyboardFocusWithin && search.Text.Length > 0)
            {
                search.Clear();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && defaultAction != null && defaultAction.IsEnabled && !(Keyboard.FocusedElement is Button) &&
                !((Keyboard.FocusedElement is TextBox) && ((TextBox)Keyboard.FocusedElement).AcceptsReturn))
            {
                defaultAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                e.Handled = true;
                return;
            }
            if (book.IsOpen && overlay == null && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.N)
                {
                    if (!otherMode)
                        OpenAccount(null);
                    else if (ActiveRecordTable != null)
                        RecordForm(ActiveRecordTable, null);
                    else
                        RecordTableForm(null);
                    e.Handled = true;
                }
                else if (e.Key == Key.F && search != null)
                {
                    search.Focus();
                    search.SelectAll();
                    e.Handled = true;
                }
                else if (e.Key == Key.L)
                {
                    LockVault();
                    e.Handled = true;
                }
            }
        }

        void LockVault()
        {
            if (FinishCell())
            {
                revealPasswords = false;
                book.FlushUseStats();
                book.Dispose();
                Gate();
            }
        }

        static RadialGradientBrush AmbientGlow()
        {
            var g = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.0),
                GradientOrigin = new Point(0.5, 0.0),
                RadiusX = 0.65,
                RadiusY = 0.45
            };
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#100071E3"), 0.0));
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#040071E3"), 0.55));
            g.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
            g.Freeze();
            return g;
        }

        void Gate()
        {
            StopUnlock();
            CancelCellGesture();
            otherMode = false;
            revealPasswords = false;
            HideToast(true);
            stage.Children.Clear();
            headerActions.Children.Clear();
            space = null;
            search = null;
            main = null;
            table = null;
            status = null;
            defaultAction = null;
            overlay = null;
            selected = null;
            query = "";

            bool create = !book.Exists;
            var backdrop = new Grid { Background = L.Grad("#FAFAFC", "#EFEFF3") };
            backdrop.Children.Add(new Border { Background = AmbientGlow(), IsHitTestVisible = false });

            var dragStrip = new Border { Background = Brushes.Transparent, Height = 52, VerticalAlignment = VerticalAlignment.Top };
            dragStrip.MouseLeftButtonDown += OnTitleDrag;
            backdrop.Children.Add(dragStrip);

            var wrap = L.Rows(-1, 0, -1);
            backdrop.Children.Add(wrap);

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 34, 24, 24) };

            var panel = new StackPanel { Margin = new Thickness(38, 36, 38, 34) };

            var halo = L.Box("#EBF4FF", 20, "#D6E9FF");
            halo.Width = 68;
            halo.Height = 68;
            halo.HorizontalAlignment = HorizontalAlignment.Center;
            halo.Child = L.Mark(50);
            panel.Children.Add(halo);

            var heading = L.Text(create ? "设一个打开密码" : "打开账号本", 25, L.Ink, true);
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(L.Gap(heading, 0, 20, 0, 6));

            var sub = L.Text(create ? "以后打开账号本时，输入这一个密码即可安全解锁。" : "输入你的打开密码，验证通过后将自动解锁。", 13.5, L.Quiet);
            sub.TextWrapping = TextWrapping.Wrap;
            sub.TextAlignment = TextAlignment.Center;
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(L.Gap(sub, 0, 0, 0, 26));

            var pass = new PasswordBox();
            panel.Children.Add(L.Field("打开密码", pass));

            if (create)
            {
                Action<string> updateMeter;
                var meter = L.StrengthMeter(out updateMeter);
                panel.Children.Add(meter);
                pass.PasswordChanged += delegate { updateMeter(pass.Password); };
            }

            var twice = new PasswordBox();
            if (create)
                panel.Children.Add(L.Gap(L.Field("再输入一次", twice), 0, 15, 0, 0));

            var errBox = L.Box("#FFF1F0", 11, "#FFCCC7");
            errBox.Padding = new Thickness(11, 8, 11, 8);
            errBox.Margin = new Thickness(0, 12, 0, 0);
            errBox.Visibility = Visibility.Collapsed;
            var errRow = L.Cols(18, -1);
            L.At(errRow, L.Icon("alert", 14, L.Danger));
            var err = L.Text("", 12.5, L.Danger);
            err.TextWrapping = TextWrapping.Wrap;
            L.At(errRow, L.Gap(err, 4, 0, 0, 0), 0, 1);
            errBox.Child = errRow;
            panel.Children.Add(errBox);

            Action<string> setError = delegate (string msg)
            {
                err.Text = msg ?? "";
                errBox.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
            };

            var go = L.Button(create ? "开始使用" : "打开账号本", delegate
            {
                if (!create)
                {
                    if (autoUnlock != null)
                        autoUnlock.Submit();
                    return;
                }
                try
                {
                    if (pass.Password != twice.Password)
                        throw new ArgumentException("两次输入的密码不同，请再试一次。");
                    book.Create(pass.Password);
                    pass.Clear();
                    twice.Clear();
                    Home(null);
                }
                catch (Exception ex) { setError(Message(ex)); pass.Focus(); }
            }, "Primary", "arrow");
            go.Margin = new Thickness(0, 24, 0, 0);
            go.MinHeight = 44;
            panel.Children.Add(go);
            defaultAction = go;

            if (!create)
            {
                autoUnlock = new AutoUnlock(pass, book.PathName, opened =>
                {
                    StopUnlock();
                    book.Dispose();
                    book = opened;
                    pass.Clear();
                    Home(null);
                }, ex =>
                {
                    setError(ex == null ? "" : Message(ex));
                });
            }

            var card = L.ElevatedCard(panel, 22, 40, 12, 0.08, "#E2E2E8");
            card.Width = 434;
            stack.Children.Add(card);

            var trust = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
            trust.Children.Add(L.Icon("shield", 13.5, L.Success));
            trust.Children.Add(L.Gap(L.Text("本机 AES-256 加密 · KeePass KDBX · 零联网", 12, L.Quiet), 6, 0, 0, 0));
            stack.Children.Add(trust);

            L.At(wrap, stack, 1);
            stage.Children.Add(backdrop);
            Dispatcher.BeginInvoke(new Action(() => pass.Focus()), DispatcherPriority.Input);
        }

        void StopUnlock()
        {
            if (autoUnlock == null)
                return;
            autoUnlock.Dispose();
            autoUnlock = null;
        }

        static string Message(Exception ex)
        {
            if (ex is KeePassLib.Keys.InvalidCompositeKeyException)
                return "打开密码不对，请再试一次。";
            if (ex is UnauthorizedAccessException)
                return "这个位置无法写入，请选择有写入权限的文件夹。";
            if (ex is System.IO.IOException)
                return "文件操作失败。请确认文件没有被占用，并检查磁盘空间。";
            if (ex is ArgumentException || ex is InvalidOperationException)
                return ex.Message;
            return "没有完成操作。请检查文件格式和输入内容。";
        }

        void Say(string text, bool error = false, bool toast = true)
        {
            if (status != null)
            {
                status.Text = text;
                status.Foreground = L.B(error ? L.Danger : L.Quiet);
                status.ToolTip = text;
            }
            if (toast && !string.IsNullOrEmpty(text))
                ShowToast(text, error);
        }

        void ShowToast(string text, bool error)
        {
            if (toastHost == null) return;
            toastTimer.Stop();
            double leftOffset = space != null ? (ActualWidth > 0 && ActualWidth < 990 ? 204 : 244) : 0;
            toastHost.Margin = new Thickness(leftOffset, 0, 0, 24);
            toastHost.Background = L.B(error ? "#9E1622" : "#1D1D1F");
            toastHost.BorderBrush = L.B(error ? "#C42534" : "#363639");
            toastHost.BorderThickness = new Thickness(1);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(L.Icon(error ? "alert" : "check", 14, error ? "#FFB4BA" : "#30D158", 2.2));
            row.Children.Add(L.Gap(L.Text(text, 13, "#FFFFFF", true), 7.5, 0, 0, 0));
            toastHost.Child = row;
            toastHost.Visibility = Visibility.Visible;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            toastHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
            var tx = (TranslateTransform)toastHost.RenderTransform;
            tx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            toastTimer.Start();
        }

        void HideToast(bool instant = false)
        {
            if (toastHost == null || toastHost.Visibility != Visibility.Visible) return;
            if (instant)
            {
                toastHost.BeginAnimation(OpacityProperty, null);
                toastHost.Visibility = Visibility.Collapsed;
                return;
            }
            var anim = new DoubleAnimation(toastHost.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
            anim.Completed += delegate
            {
                if (toastHost.Opacity <= 0.01)
                    toastHost.Visibility = Visibility.Collapsed;
            };
            toastHost.BeginAnimation(OpacityProperty, anim);
        }

        void Home(string id, bool records = false)
        {
            CancelCellGesture();
            otherMode = records;
            revealPasswords = false;
            HideModal();
            stage.Children.Clear();
            headerActions.Children.Clear();
            defaultAction = null;
            selected = id;
            query = "";

            var moreBtn = L.Button("更多", More, "Plain", "more");
            moreBtn.ToolTip = "备份、导入与安全设置";
            L.At(headerActions, moreBtn, 0, 0);

            var lockBtn = L.Button("锁定", LockVault, "Plain", "lock");
            lockBtn.Margin = new Thickness(2, 0, 6, 0);
            lockBtn.ToolTip = "立即锁定账号本 (Ctrl+L)";
            L.At(headerActions, lockBtn, 0, 1);

            var sep = new Border { Width = 1, Height = 16, Background = L.B("#DCDCE2"), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            L.At(headerActions, sep, 0, 2);

            // Full-Height macOS Split-View
            space = L.Cols(ActualWidth > 0 && ActualWidth < 990 ? 204 : 244, -1);
            stage.Children.Add(space);

            var railShell = new Border
            {
                Background = L.Grad("#ECEEF4", "#E4E7EF"),
                BorderBrush = L.B("#D3D7E2"),
                BorderThickness = new Thickness(0, 0, 1, 0)
            };
            rail = L.Rows(52, 0, 0, 0, -1, 0);
            railShell.Child = rail;
            L.At(space, railShell, 0, 0);

            // Right Canvas with soft gallery light + tactile split-view seam shadow (zero shader cost)
            var rightHost = new Grid { Background = L.Grad("#F3F4F8", "#ECEEF4") };
            rightHost.Children.Add(new Border { Background = AmbientGlow(), IsHitTestVisible = false });
            rightHost.Children.Add(new Border
            {
                Width = 10,
                HorizontalAlignment = HorizontalAlignment.Left,
                IsHitTestVisible = false,
                Background = L.Grad("#0D0F172A", "#000F172A", true)
            });

            var rightPane = L.Rows(48, -1);
            var topDrag = new Border { Background = Brushes.Transparent };
            topDrag.MouseLeftButtonDown += OnTitleDrag;
            L.At(rightPane, topDrag, 0);

            main = new Grid { Margin = new Thickness(34, 4, 34, 20) };
            L.At(rightPane, main, 1);
            rightHost.Children.Add(rightPane);
            L.At(space, rightHost, 0, 1);

            Navigation();
            ContentArea();
        }

        void Navigation()
        {
            rail.Children.Clear();

            // Row 0: Sidebar Brand Header
            var brandWrap = new Border { Background = Brushes.Transparent, Padding = new Thickness(16, 0, 14, 0) };
            brandWrap.MouseLeftButtonDown += OnTitleDrag;
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(L.Mark(28));
            brand.Children.Add(L.Gap(L.Text(App.DisplayName, 17.5, L.Ink, true), 9.5, 0, 0, 0));
            brandWrap.Child = brand;
            L.At(rail, brandWrap, 0);

            // Row 1: macOS SearchBox
            var queryBox = L.Cols(-1);
            queryBox.Margin = new Thickness(14, 2, 14, 12);
            string searchLabel = otherMode ? "搜索表格或内容" : "搜索网站或账号";
            search = new TextBox { Text = query, Tag = searchLabel, Style = (Style)Application.Current.FindResource("SearchBox") };
            AutomationProperties.SetName(search, searchLabel);
            L.At(queryBox, search);

            var mag = L.Icon("search", 14, L.Quiet);
            mag.HorizontalAlignment = HorizontalAlignment.Left;
            mag.Margin = new Thickness(10.5, 0, 0, 0);
            mag.IsHitTestVisible = false;
            L.At(queryBox, mag);

            var kbd = L.Box("#EAEAEF", 5, "#D9D9E0");
            kbd.Padding = new Thickness(5, 1, 5, 1);
            kbd.HorizontalAlignment = HorizontalAlignment.Right;
            kbd.VerticalAlignment = VerticalAlignment.Center;
            kbd.Margin = new Thickness(0, 0, 7, 0);
            kbd.IsHitTestVisible = false;
            kbd.Child = L.Text("Ctrl+F", 10, "#86868B", true);
            kbd.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            L.At(queryBox, kbd);

            var clearBtn = new Button
            {
                Style = (Style)Application.Current.FindResource("Plain"),
                Width = 22,
                Height = 22,
                MinHeight = 22,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "清除搜索 (Esc)",
                Content = L.Icon("close", 10.5, L.Quiet, 2.0),
                Visibility = query.Length > 0 ? Visibility.Visible : Visibility.Collapsed
            };
            AutomationProperties.SetName(clearBtn, "清除搜索");
            clearBtn.Click += delegate
            {
                search.Clear();
                search.Focus();
            };
            L.At(queryBox, clearBtn);

            search.TextChanged += delegate
            {
                bool hasText = search.Text.Length > 0;
                clearBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
                kbd.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
                if (FinishCell())
                {
                    query = search.Text.Trim();
                    ContentArea();
                }
            };
            L.At(rail, queryBox, 1);

            // Row 2: Apple Passwords-Style 2-Column Bento Quick Tiles ("全部账号" & "其他")
            var tiles = L.Cols(-1, 8, -1);
            tiles.Margin = new Thickness(14, 0, 14, 2);
            L.At(tiles, BentoQuickTile("全部账号", book.Accounts.Count(), "all", "#1A8CFF", "#0066DB", !otherMode && selected == null, false), 0, 0);
            L.At(tiles, BentoQuickTile("其他", book.RecordTables.Sum(g => (int)g.Entries.UCount), "folder", "#7669F2", "#5144D8", otherMode && selected == null, true), 0, 2);
            L.At(rail, tiles, 2);

            // Row 3: Section Header + Sort Toggle (常用/A-Z) + Folder + Add Site
            var sectionWrap = new StackPanel { Margin = new Thickness(14, 14, 12, 6) };
            sectionWrap.Children.Add(L.Gap(new Border { Height = 1, Background = L.B("#DFDFE6") }, 0, 0, 2, 11));
            var section = L.Cols(-1, 0);
            L.At(section, L.Gap(L.Text(otherMode ? "我的表格" : "我的网站", 11.5, L.Quiet, true), 3, 0, 0, 0));

            if (otherMode)
            {
                var addTbl = L.Button("新建表格", () => RecordTableForm(null), "Plain", "plus");
                addTbl.FontSize = 12;
                addTbl.MinHeight = 26;
                addTbl.Padding = new Thickness(7, 3, 7, 3);
                L.At(section, addTbl, 0, 1);
            }
            else
            {
                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                // Single-button Sort Toggle: 常用 <-> A-Z
                bool alpha = book.SortByAlpha;
                var sortBtn = new Button
                {
                    Style = (Style)Application.Current.FindResource("Plain"),
                    MinHeight = 24,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 4, 0),
                    ToolTip = alpha ? "当前：按首字母排序（单击切换为按常用排序）" : "当前：按常用排序（单击切换为按首字母排序）"
                };
                var sortPill = L.Box(alpha ? "#E6F1FF" : "#E5E5EC", 11, alpha ? "#C6DFFA" : "#DADAE2");
                sortPill.Padding = new Thickness(7, 2.5, 8, 2.5);
                var sortRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sortRow.Children.Add(L.Icon("sort", 11.5, alpha ? L.Blue : L.InkSecondary, 1.8));
                sortRow.Children.Add(L.Gap(L.Text(alpha ? "A-Z" : "常用", 11, alpha ? L.Blue : L.InkSecondary, true), 3.5, 0, 0, 0));
                sortPill.Child = sortRow;
                sortBtn.Content = sortPill;
                AutomationProperties.SetName(sortBtn, "切换排序方式");
                sortBtn.Click += delegate
                {
                    if (!FinishCell()) return;
                    bool nextAlpha = !book.SortByAlpha;
                    book.Change(() => book.SetSortByAlpha(nextAlpha));
                    Navigation();
                    Say(nextAlpha ? "已切换为按首字母排序" : "已切换为按常用排序");
                };
                actions.Children.Add(sortBtn);

                // New Folder icon button
                var newFolder = new Button
                {
                    Style = (Style)Application.Current.FindResource("Plain"),
                    Width = 26,
                    Height = 26,
                    MinHeight = 26,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 1, 0),
                    ToolTip = "新建文件夹分类",
                    Content = L.Icon("folderplus", 14.5, L.InkSecondary)
                };
                AutomationProperties.SetName(newFolder, "新建文件夹");
                newFolder.Click += delegate { FolderForm(null); };
                actions.Children.Add(newFolder);

                // Add Site icon button
                var addSite = new Button
                {
                    Style = (Style)Application.Current.FindResource("Plain"),
                    Width = 26,
                    Height = 26,
                    MinHeight = 26,
                    Padding = new Thickness(0),
                    ToolTip = "添加网站",
                    Content = L.Icon("plus", 15, L.InkSecondary, 1.9)
                };
                AutomationProperties.SetName(addSite, "添加网站");
                addSite.Click += delegate { SiteForm(null); };
                actions.Children.Add(addSite);

                L.At(section, actions, 0, 1);
            }
            sectionWrap.Children.Add(section);
            L.At(rail, sectionWrap, 3);

            // Row 4: Folders & Websites / Tables Scrollable List
            var list = new StackPanel { Margin = new Thickness(12, 2, 12, 10) };
            if (otherMode)
            {
                var tables = book.RecordTables.ToList();
                foreach (var tbl in tables)
                {
                    var item = NavRow(tbl, tbl.Name, (int)tbl.Entries.UCount, selected == tbl.Uuid.ToHexString(), true);
                    item.Margin = new Thickness(0, 1.5, 0, 1.5);
                    list.Children.Add(item);
                }
                if (tables.Count == 0)
                {
                    var emptyNav = L.Text("还没有自定义表格", 12, L.Faint);
                    emptyNav.Margin = new Thickness(8, 8, 8, 8);
                    list.Children.Add(emptyNav);
                }
            }
            else
            {
                var allSorted = book.SortedSites();
                var folders = book.Folders;

                // Single-level collapsible folders
                foreach (var folder in folders)
                {
                    var inFolder = allSorted.Where(s => String.Equals(Book.SiteFolder(s), folder, StringComparison.OrdinalIgnoreCase)).ToList();
                    bool expanded = !collapsedFolders.Contains(folder);
                    list.Children.Add(FolderRow(folder, inFolder.Count, expanded));
                    if (expanded)
                    {
                        var nestWrap = new Border
                        {
                            BorderBrush = L.B("#DADAE2"),
                            BorderThickness = new Thickness(1.5, 0, 0, 0),
                            Margin = new Thickness(14, 1, 0, 5),
                            Padding = new Thickness(7, 1, 0, 1)
                        };
                        var nest = new StackPanel();
                        if (inFolder.Count == 0)
                        {
                            var hint = L.Text("空文件夹 · 右键网站可移入", 11.5, L.Faint);
                            hint.Margin = new Thickness(6, 5, 4, 5);
                            nest.Children.Add(hint);
                        }
                        else
                        {
                            foreach (var s in inFolder)
                            {
                                var item = NavRow(s, s.Name, (int)s.Entries.UCount, selected == s.Uuid.ToHexString(), false, true);
                                item.Margin = new Thickness(0, 1.5, 0, 1.5);
                                nest.Children.Add(item);
                            }
                        }
                        nestWrap.Child = nest;
                        list.Children.Add(nestWrap);
                    }
                }

                // Unassigned sites
                var unassigned = allSorted.Where(s => Book.SiteFolder(s).Length == 0).ToList();
                if (folders.Count > 0 && unassigned.Count > 0)
                {
                    var unLbl = L.Text("未分组", 11, L.Faint, true);
                    unLbl.Margin = new Thickness(6, 7, 0, 3);
                    list.Children.Add(unLbl);
                }
                foreach (var s in unassigned)
                {
                    var item = NavRow(s, s.Name, (int)s.Entries.UCount, selected == s.Uuid.ToHexString(), false);
                    item.Margin = new Thickness(0, 1.5, 0, 1.5);
                    list.Children.Add(item);
                }

                if (allSorted.Count == 0 && folders.Count == 0)
                {
                    var emptyNav = L.Text("添加账号后会自动出现在这里", 12, L.Faint);
                    emptyNav.TextWrapping = TextWrapping.Wrap;
                    emptyNav.Margin = new Thickness(8, 8, 8, 8);
                    list.Children.Add(emptyNav);
                }
            }

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list };
            L.At(rail, scroll, 4);

            // Row 5: Bottom Vault Storage Link
            var footWrap = new Border
            {
                BorderBrush = L.B("#DFDFE6"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 8, 10, 10)
            };
            var locBtn = L.Button("", OpenVaultFolder, "Plain");
            locBtn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            locBtn.Padding = new Thickness(8, 6, 8, 6);
            locBtn.ToolTip = "本地加密文件：" + book.PathName + "\n单击在资源管理器中查看";
            AutomationProperties.SetName(locBtn, "打开本地存储目录");
            var locGrid = L.Cols(20, -1, 16);
            L.At(locGrid, L.Icon("shield", 14, L.Success));
            L.At(locGrid, L.Gap(L.Text("保存在这台电脑", 12, L.Quiet, true), 4, 0, 4, 0), 0, 1);
            L.At(locGrid, L.Icon("folder", 13.5, L.Faint), 0, 2);
            locBtn.Content = locGrid;
            footWrap.Child = locBtn;
            L.At(rail, footWrap, 5);
        }

        Button BentoQuickTile(string label, int count, string icon, string topHex, string bottomHex, bool active, bool records)
        {
            var b = new Button { Style = (Style)Application.Current.FindResource("BentoTile"), MinHeight = 68 };
            AutomationProperties.SetName(b, label);
            b.Click += delegate
            {
                if (!FinishCell()) return;
                HideToast(true);
                otherMode = records;
                selected = null;
                query = "";
                revealPasswords = false;
                Navigation();
                ContentArea();
            };

            var host = new Grid();
            if (active)
            {
                host.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Margin = new Thickness(0, 2, 0, -2),
                    Background = L.B("#10000000"),
                    IsHitTestVisible = false
                });
            }
            var card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = L.B(active ? "#FFFFFF" : "#E1E4EC"),
                BorderBrush = L.B(active ? "#AED0FA" : "#D4D8E3"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 9, 11, 9)
            };
            var stack = new StackPanel();
            var topRow = L.Cols(0, -1, 0);
            var circle = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = L.Grad(topHex, bottomHex)
            };
            circle.Child = L.Icon(icon, 13.5, "#FFFFFF", 1.85);
            L.At(topRow, circle, 0, 0);
            var num = L.Text(count.ToString(), 18.5, active ? L.Ink : L.InkSecondary, true);
            num.HorizontalAlignment = HorizontalAlignment.Right;
            L.At(topRow, num, 0, 2);
            stack.Children.Add(topRow);

            var title = L.Text(label, 12.5, active ? L.Ink : L.InkSecondary, active);
            title.Margin = new Thickness(1, 8, 0, 0);
            stack.Children.Add(title);
            card.Child = stack;
            host.Children.Add(card);
            b.Content = host;
            return b;
        }

        Button FolderRow(string folderName, int siteCount, bool expanded)
        {
            var b = L.Button(folderName, delegate
            {
                if (expanded) collapsedFolders.Add(folderName);
                else collapsedFolders.Remove(folderName);
                Navigation();
            }, "Plain");
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.MinHeight = 35;
            b.Padding = new Thickness(6, 4, 8, 4);
            b.Margin = new Thickness(0, 2, 0, 1);
            b.ToolTip = "点击展开/折叠文件夹 · 右键管理文件夹";

            var row = L.Cols(16, 24, -1, 0);
            L.At(row, L.Icon(expanded ? "down" : "chevron", 11, L.Faint, 2.0), 0, 0);
            var fIcon = L.Box("#E6F1FF", 7);
            fIcon.Width = 22;
            fIcon.Height = 22;
            fIcon.Child = L.Icon("folder", 12.5, L.Blue, 1.8);
            L.At(row, fIcon, 0, 1);
            L.At(row, L.Gap(L.Text(folderName, 13, L.Ink, true), 6, 0, 6, 0), 0, 2);
            var badge = L.Pill(siteCount.ToString(), "#E4E4EC", L.Quiet, 10.5, true);
            badge.Padding = new Thickness(6, 1, 6, 1);
            L.At(row, badge, 0, 3);
            b.Content = row;

            var menu = new ContextMenu();
            menu.Items.Add(MakeMenuItem("在此添加网站", "plus", () => SiteForm(null, folderName)));
            menu.Items.Add(MakeMenuItem("重命名文件夹", "edit", () => FolderForm(folderName)));
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeMenuItem("删除文件夹", "bin", () => Confirm("删除文件夹「" + folderName + "」？",
                "文件夹内的网站和账号不会被删除，会自动移回「未分组」列表。", "删除文件夹", delegate
                {
                    book.Change(() => book.DeleteFolder(folderName));
                    collapsedFolders.Remove(folderName);
                    Navigation();
                    ContentArea();
                    Say("文件夹已删除");
                }), true));
            b.ContextMenu = menu;
            return b;
        }

        void OpenVaultFolder()
        {
            try
            {
                if (File.Exists(book.PathName))
                    Process.Start("explorer.exe", "/select,\"" + book.PathName + "\"");
                else
                {
                    string dir = System.IO.Path.GetDirectoryName(book.PathName);
                    if (Directory.Exists(dir))
                        Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
                }
            }
            catch { Say("无法打开本地文件夹", true); }
        }

        // Apple Sidebar Selection Pill with Smart Icon & Folder Context Menu
        Button NavRow(PwGroup site, string name, int count, bool active, bool records, bool compact = false)
        {
            string id = site == null ? null : site.Uuid.ToHexString();
            var b = L.Button(name, delegate
            {
                if (!FinishCell())
                    return;
                HideToast(true);
                otherMode = records;
                selected = id;
                query = "";
                revealPasswords = false;
                Navigation();
                ContentArea();
            }, "Plain");
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.MinHeight = compact ? 37 : 40;
            b.Padding = new Thickness(0);

            var wrap = new Grid();
            if (active)
            {
                wrap.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Margin = new Thickness(0, 1.5, 0, -1.5),
                    Background = L.B("#0C000000"),
                    IsHitTestVisible = false
                });
            }

            var surface = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = L.B(active ? "#FFFFFF" : "#00FFFFFF"),
                BorderBrush = active ? L.B("#DFDFE7") : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(compact ? 7 : 8, compact ? 5 : 6, 8, compact ? 5 : 6)
            };

            var row = L.Cols(compact ? 25 : 28, -1, 0);
            FrameworkElement icon = records
                ? L.Icon(site == null ? "folder" : "columns", 16, active ? L.Blue : L.Quiet)
                : site == null
                    ? L.Icon("all", 16, active ? L.Blue : L.Quiet)
                    : (FrameworkElement)L.SiteIcon(book, site, compact ? 22 : 25);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            L.At(row, icon, 0, 0);
            L.At(row, L.Gap(L.Text(name, compact ? 13 : 13.5, active ? L.Ink : "#2C2C2E", active), 8, 0, 6, 0), 0, 1);

            var countBadge = L.Pill(count.ToString(), active ? "#E8F3FF" : "#E3E3EA", active ? L.Blue : L.Quiet, 11, true);
            countBadge.Padding = new Thickness(6.5, 1.5, 6.5, 1.5);
            countBadge.MinWidth = 21;
            ((TextBlock)countBadge.Child).HorizontalAlignment = HorizontalAlignment.Center;
            L.At(row, countBadge, 0, 2);

            surface.Child = row;
            wrap.Children.Add(surface);
            if (name.Length > 10)
                b.ToolTip = name;
            b.Content = wrap;

            // Right-click menu for website items (icon customization & single-level folder assignment)
            if (site != null && !records)
            {
                var menu = new ContextMenu();
                menu.Items.Add(MakeMenuItem("更换网站图标", "image", () => IconForm(book.SiteById(id))));
                menu.Items.Add(MakeMenuItem("编辑网站", "edit", () => SiteForm(book.SiteById(id))));
                menu.Items.Add(new Separator());
                string curFolder = Book.SiteFolder(site);
                foreach (var folder in book.Folders)
                {
                    string targetFolder = folder;
                    bool alreadyIn = String.Equals(curFolder, targetFolder, StringComparison.OrdinalIgnoreCase);
                    var moveItem = MakeMenuItem("移至「" + targetFolder + "」", "folder", delegate
                    {
                        book.Change(() => Book.SetSiteFolder(book.SiteById(id), targetFolder));
                        collapsedFolders.Remove(targetFolder);
                        Navigation();
                        ContentArea();
                        Say("已移入「" + targetFolder + "」");
                    });
                    moveItem.IsEnabled = !alreadyIn;
                    menu.Items.Add(moveItem);
                }
                if (curFolder.Length > 0)
                {
                    menu.Items.Add(MakeMenuItem("移出文件夹", "arrow", delegate
                    {
                        book.Change(() => Book.SetSiteFolder(book.SiteById(id), ""));
                        Navigation();
                        ContentArea();
                        Say("已移回未分组");
                    }));
                }
                menu.Items.Add(MakeMenuItem("新建文件夹并移入…", "folderplus", () => FolderForm(null, book.SiteById(id))));
                menu.Items.Add(new Separator());
                menu.Items.Add(MakeMenuItem("删除网站", "bin", () => Confirm("删除「" + site.Name + "」？",
                    "这个网站下的 " + site.Entries.UCount + " 个账号也会一起删除，且无法撤销。", "删除网站", delegate
                    {
                        book.Change(() => book.Data.RootGroup.Groups.Remove(book.SiteById(id)));
                        AfterChange(null, "网站已删除");
                    }), true));
                b.ContextMenu = menu;
            }
            return b;
        }

        void ContentArea()
        {
            if (main == null)
                return;
            CancelCellGesture();
            main.Children.Clear();
            defaultAction = null;
            table = null;
            status = null;
            if (otherMode)
            {
                RecordContent();
                return;
            }
            var site = ActiveSite;
            bool looking = query.Length > 0;
            var data = book.Accounts.Where(a => looking ? Matches(a, query) : (site == null || a.Group == site)).ToList();
            if (!looking && data.Count == 0)
            {
                FirstAccount(site);
                return;
            }
            var page = L.Rows(0, 22, -1, 0);
            main.Children.Add(page);

            // Hero Header
            var heading = L.Cols(-1, 0);
            L.At(page, heading);
            var titlePanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (site != null && !looking)
            {
                var markLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                // Clickable site emblem for instant icon customization
                var iconBtn = new Button
                {
                    Style = (Style)Application.Current.FindResource("Plain"),
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 16, 0),
                    ToolTip = "单击更换或联网获取网站图标",
                    Content = L.SiteIcon(book, site, 58)
                };
                AutomationProperties.SetName(iconBtn, "更换网站图标");
                iconBtn.Click += delegate { IconForm(site); };
                markLine.Children.Add(iconBtn);

                var wording = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                wording.Children.Add(L.Text(site.Name, 28, L.Ink, true));
                string host = Book.Host(Book.SiteUrl(site));
                var urlActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                var home = host == ""
                    ? L.Button("设置网址", () => SiteForm(site), "SoftPill", "edit")
                    : L.Button(host, delegate
                    {
                        CancelCellGesture();
                        book.RecordUse(site);
                        CopyWithRetry(table, () => Book.SiteUrl(site), "登录网址", false);
                    }, "SoftPill", "copy");
                home.MinHeight = 27;
                home.Padding = new Thickness(10, 3, 11, 3);
                home.HorizontalAlignment = HorizontalAlignment.Left;
                urlActions.Children.Add(home);
                if (host.Length > 0)
                {
                    home.ToolTip = "单击复制完整登录网址";
                    var open = L.Button("打开", delegate
                    {
                        book.RecordUse(site);
                        OpenUrl(Book.SiteUrl(site));
                    }, "SoftPill", "link");
                    open.MinHeight = 27;
                    open.Padding = new Thickness(9, 3, 10, 3);
                    open.Margin = new Thickness(6, 0, 0, 0);
                    open.ToolTip = "在浏览器中打开网站";
                    AutomationProperties.SetName(open, "在浏览器打开网站");
                    urlActions.Children.Add(open);
                }
                string siteFolder = Book.SiteFolder(site);
                if (siteFolder.Length > 0)
                {
                    var folderPill = L.Button(siteFolder, () => SiteForm(site), "SoftPill", "folder");
                    folderPill.MinHeight = 27;
                    folderPill.Padding = new Thickness(9, 3, 10, 3);
                    folderPill.Margin = new Thickness(6, 0, 0, 0);
                    folderPill.ToolTip = "所属文件夹：" + siteFolder + "（单击修改）";
                    AutomationProperties.SetName(folderPill, "修改所属文件夹");
                    urlActions.Children.Add(folderPill);
                }
                wording.Children.Add(urlActions);
                markLine.Children.Add(wording);
                titlePanel.Children.Add(markLine);
            }
            else
            {
                titlePanel.Children.Add(L.Text(looking ? "搜索结果" : "全部账号", 28, L.Ink, true));
                var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                if (looking)
                {
                    metaRow.Children.Add(L.Pill("“" + query + "”", "#E8F3FF", L.Blue, 12, true));
                    metaRow.Children.Add(L.Gap(L.Text("共找到 " + data.Count + " 个匹配账号", 13, L.Quiet), 9, 0, 0, 0));
                }
                else
                {
                    metaRow.Children.Add(L.Pill(book.Sites.Count() + " 个网站", "#E8F3FF", L.Blue, 12, true));
                    metaRow.Children.Add(L.Gap(L.Pill(data.Count + " 个账号", "#EAEAEF", L.InkSecondary, 12, true), 7, 0, 0, 0));
                    int fc = book.Folders.Count;
                    if (fc > 0)
                        metaRow.Children.Add(L.Gap(L.Pill(fc + " 个文件夹", "#EFEBFD", "#5B4CE0", 12, true), 7, 0, 0, 0));
                }
                titlePanel.Children.Add(metaRow);
            }
            L.At(heading, titlePanel);

            var add = L.Button("添加账号", () => OpenAccount(null), "Primary", "plus");
            add.VerticalAlignment = VerticalAlignment.Center;
            add.ToolTip = "添加新账号 (Ctrl+N)";
            L.At(heading, add, 0, 1);

            // Elevated Inset Grouped Table Card (18px Apple squircle radius)
            var contents = L.Rows(52, 0, 44);
            var card = L.ElevatedCard(contents, 18, 26, 6, 0.052);
            card.VerticalAlignment = VerticalAlignment.Top;
            L.At(page, card, 2);

            // Card Toolbar
            var tools = L.Cols(-1, 0, 0, 0);
            tools.Margin = new Thickness(18, 0, 12, 0);
            L.At(contents, tools);

            var cardTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cardTitle.Children.Add(L.Text(looking ? "匹配的账号" : "账号列表", 15, L.Ink, true));
            cardTitle.Children.Add(L.Gap(L.Pill(data.Count.ToString(), "#EFEFF4", L.InkSecondary, 11.5, true), 8, 0, 0, 0));
            L.At(tools, cardTitle);

            if (data.Count > 0)
            {
                var peek = L.Button(revealPasswords ? "隐藏密码" : "显示密码", delegate
                {
                    if (!FinishCell()) return;
                    revealPasswords = !revealPasswords;
                    ContentArea();
                }, "Plain", revealPasswords ? "eyeoff" : "eye");
                peek.ToolTip = revealPasswords ? "重新掩码保护密码" : "临时明文查看当前列表中的密码";
                L.At(tools, peek, 0, 1);
            }

            if (site != null && !looking)
            {
                var colBtn = L.Button("增删列", () => ColumnForm(site), "Plain", "columns");
                colBtn.Margin = new Thickness(2, 0, 0, 0);
                L.At(tools, colBtn, 0, 2);
                var editSiteBtn = L.Button("编辑网站", () => SiteForm(site), "Plain", "edit");
                editSiteBtn.Margin = new Thickness(2, 0, 0, 0);
                L.At(tools, editSiteBtn, 0, 3);
            }

            // Card Body
            if (data.Count == 0)
            {
                var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 46, 24, 46) };
                var emptyBadge = L.Box("#F2F2F7", 18);
                emptyBadge.Width = 54;
                emptyBadge.Height = 54;
                emptyBadge.Child = L.Icon("search", 22, L.Quiet);
                empty.Children.Add(emptyBadge);
                var emptyTitle = L.Text("没有找到匹配的账号", 17, L.Ink, true);
                emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(L.Gap(emptyTitle, 0, 14, 0, 0));
                var emptyHint = L.Text("试试搜索其他网站名称、账号、备注或自定义列内容。", 13, L.Quiet);
                emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(L.Gap(emptyHint, 0, 6, 0, 16));
                var resetBtn = L.Button("清除搜索条件", delegate { if (search != null) search.Clear(); }, "SoftPill", "close");
                resetBtn.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(resetBtn);
                L.At(contents, empty, 1);
            }
            else
            {
                var accountGrid = BuildTable(data, looking ? null : site);
                table = accountGrid;
                L.At(contents, accountGrid, 1);
                Action fit = delegate
                {
                    accountGrid.MaxHeight = Math.Max(90, page.ActualHeight - heading.ActualHeight - 166);
                };
                page.SizeChanged += delegate { fit(); };
                Dispatcher.BeginInvoke(fit, DispatcherPriority.Loaded);
            }

            // Card Footer
            var footBg = new Border
            {
                Background = L.B("#FAFAFC"),
                BorderBrush = L.B("#EFEFF4"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0, 0, 18, 18)
            };
            var tableFoot = L.Cols(0, -1);
            tableFoot.Margin = new Thickness(10, 0, 18, 0);
            L.At(tableFoot, L.Button("添加一行", () => OpenAccount(null), "Plain", "plus"));
            var tip = L.Text("单击即复制 · 双击修改 · 双击网站名编辑整条 · 右键更多", 12, L.Quiet);
            tip.HorizontalAlignment = HorizontalAlignment.Right;
            L.At(tableFoot, tip, 0, 1);
            footBg.Child = tableFoot;
            L.At(contents, footBg, 2);

            // Quiet Bottom Status Line
            var bottom = L.Cols(-1, 0);
            bottom.Margin = new Thickness(2, 12, 2, 0);
            status = L.Text("已保存到本机", 12, L.Quiet);
            L.At(bottom, status, 0, 1);
            L.At(page, bottom, 3);
        }

        static bool Matches(BookRow a, string q)
        {
            var fields = new[] { a.Group.Name, a.Value(Book.User), a.Value(Book.Url), Book.SiteFolder(a.Group) };
            if (fields.Any(v => v.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0))
                return true;
            var cols = Book.Columns(a.Group);
            if (cols.Contains(Book.Note) && a.Value(Book.Note).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                return true;
            return cols.Where(k => !Book.Basic.Contains(k))
                .Any(k => !a.Entry.Strings.GetSafe(k).IsProtected && a.Value(k).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        void OpenUrl(string url)
        {
            try
            {
                string s = Book.Web(url);
                if (s != "")
                    Process.Start(new ProcessStartInfo(s) { UseShellExecute = true });
            }
            catch { Say("无法打开这个网址。请在「编辑网站」里检查网址。", true); }
        }

        void AfterChange(string id, string feedback)
        {
            Home(id);
            Say(feedback);
        }

        bool FinishCell()
        {
            return table == null || (table.CommitEdit(DataGridEditingUnit.Cell, true) && table.CommitEdit(DataGridEditingUnit.Row, true));
        }

        void HideModal()
        {
            if (overlay != null)
            {
                shell.Children.Remove(overlay);
                overlay = null;
                modalBody = null;
                modalFooter = null;
                modalFooterBox = null;
                defaultAction = underlyingDefault;
                underlyingDefault = null;
                if (space != null)
                    space.IsEnabled = true;
                headerActions.IsEnabled = true;
            }
        }

        StackPanel Modal(string title, string hint = null, double width = 496)
        {
            CancelCellGesture();
            HideToast(true);
            HideModal();
            underlyingDefault = defaultAction;
            defaultAction = null;
            if (space != null)
                space.IsEnabled = false;
            headerActions.IsEnabled = false;

            overlay = new Grid { Background = L.B("#4D000000") };
            overlay.MouseLeftButtonDown += delegate (object sender, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == overlay)
                    HideModal();
            };
            Panel.SetZIndex(overlay, 10);
            shell.Children.Add(overlay);

            var layout = L.Rows(0, 1, -1, 0);

            // Modal Header
            var headWrap = new Grid { Margin = new Thickness(26, 22, 18, 16) };
            headWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var headText = new StackPanel();
            headText.Children.Add(L.Text(title, 20, L.Ink, true));
            if (!String.IsNullOrEmpty(hint))
            {
                var sub = L.Text(hint, 13, L.Quiet);
                sub.TextWrapping = TextWrapping.Wrap;
                headText.Children.Add(L.Gap(sub, 0, 5, 0, 0));
            }
            L.At(headWrap, headText, 0, 0);
            var closeBtn = WindowIcon("关闭面板", "close", HideModal);
            closeBtn.VerticalAlignment = VerticalAlignment.Top;
            L.At(headWrap, closeBtn, 0, 1);
            L.At(layout, headWrap, 0);

            L.At(layout, new Border { Height = 1, Background = L.B("#EFEFF4") }, 1);

            modalBody = new StackPanel { Margin = new Thickness(26, 18, 26, 20) };
            var scroll = new ScrollViewer { Content = modalBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            L.At(layout, scroll, 2);

            modalFooter = new StackPanel();
            modalFooterBox = new Border
            {
                Background = L.B("#FAFAFC"),
                BorderBrush = L.B("#EFEFF4"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0, 0, 22, 22),
                Padding = new Thickness(26, 14, 26, 16),
                Visibility = Visibility.Collapsed,
                Child = modalFooter
            };
            L.At(layout, modalFooterBox, 3);

            var box = L.ElevatedCard(layout, 22, 44, 14, 0.22, "#DCDCE2");
            box.Width = width;
            box.MaxHeight = Math.Max(340, ActualHeight - 44);
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.RenderTransform = new TranslateTransform(0, 0);
            overlay.Children.Add(box);

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            box.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1.0, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
            ((TranslateTransform)box.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(145)) { EasingFunction = ease });

            return modalBody;
        }

        void Actions(Panel p, string label, Action save, Action cancel = null)
        {
            bool sticky = (p == modalBody && modalFooter != null && modalFooterBox != null);
            var target = sticky ? (Panel)modalFooter : p;
            if (sticky)
            {
                modalFooter.Children.Clear();
                modalFooterBox.Visibility = Visibility.Visible;
            }

            var errBox = L.Box("#FFF1F0", 10, "#FFCCC7");
            errBox.Padding = new Thickness(10, 7, 10, 7);
            errBox.Margin = sticky ? new Thickness(0, 0, 0, 12) : new Thickness(0, 12, 0, 0);
            errBox.Visibility = Visibility.Collapsed;
            var error = L.Text("", 12.5, L.Danger);
            error.TextWrapping = TextWrapping.Wrap;
            errBox.Child = error;
            target.Children.Add(errBox);

            if (!sticky)
                target.Children.Add(new Border { Height = 1, Background = L.B("#EFEFF4"), Margin = new Thickness(0, 18, 0, 14) });

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (cancel != null)
                row.Children.Add(L.Gap(L.Button("取消", cancel, "Plain"), 0, 0, 8, 0));
            var ok = L.Button(label, delegate
            {
                try
                {
                    save();
                }
                catch (Exception ex)
                {
                    error.Text = Message(ex);
                    errBox.Visibility = Visibility.Visible;
                }
            }, "Primary");
            row.Children.Add(ok);
            target.Children.Add(row);
            defaultAction = ok;
        }
    }
}
