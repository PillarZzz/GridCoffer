using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class Checks
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static string root, log;
    static Assembly assembly;
    static Window w;
    static Application app;
    static object Store { get { return w.GetType().GetField("book", Any).GetValue(w); } }
    static object New(string type, params object[] args) { return Activator.CreateInstance(assembly.GetType("AccountBook." + type), Any, null, args, null); }
    static object Call(object obj, string name, params object[] args) { return obj.GetType().InvokeMember(name, Any | BindingFlags.InvokeMethod, null, obj, args); }
    static object Get(object obj, string name) { return obj.GetType().GetProperty(name, Any).GetValue(obj, null); }
    static object Static(string type, string name, params object[] args) { return assembly.GetType("AccountBook." + type).InvokeMember(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.InvokeMethod, null, null, args); }
    static IEnumerable<object> Seq(object value) { return ((IEnumerable)value).Cast<object>(); }
    static void Assert(bool b, string text) { if (!b) throw new Exception(text); File.AppendAllText(log, "PASS " + text + "\n"); }
    static void Pump(int ms = 40)
    {
        var t = Stopwatch.StartNew(); do { var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); Thread.Sleep(8); } while (t.ElapsedMilliseconds < ms);
    }
    static void Until(Func<bool> predicate, int timeout = 4000) { var sw = Stopwatch.StartNew(); while (!predicate() && sw.ElapsedMilliseconds < timeout) Pump(15); }
    static IEnumerable<DependencyObject> Tree(DependencyObject o)
    {
        yield return o; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) foreach (var c in Tree(VisualTreeHelper.GetChild(o, i))) yield return c;
    }
    static List<T> UI<T>() where T : FrameworkElement { return Tree(w).OfType<T>().Where(c => c.IsVisible && c.IsEnabled).ToList(); }
    static List<T> Named<T>(string name) where T : FrameworkElement { return UI<T>().Where(c => AutomationProperties.GetName(c) == name).ToList(); }
    static T One<T>(string name, int i = 0) where T : FrameworkElement { var l = Named<T>(name); if (l.Count <= i) throw new Exception("Missing control " + name); return l[i]; }
    static void Click(string name, int i = 0) { One<Button>(name, i).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
    static void Fill(string name, string val, int i = 0) { One<TextBox>(name, i).Text = val; }
    static DataGrid Grid { get { return UI<DataGrid>().Single(); } }
    static IEnumerable<string> Headers() { return Grid.Columns.OrderBy(c => c.DisplayIndex).Select(c => (string)c.Header); }
    static DataGridCell Cell(int row, string header)
    {
        var g = Grid; var item = g.Items[row]; var col = g.Columns.Single(c => (string)c.Header == header);
        g.ScrollIntoView(item, col); g.UpdateLayout(); DependencyObject e = col.GetCellContent(item); while (e != null && !(e is DataGridCell)) e = VisualTreeHelper.GetParent(e);
        return (DataGridCell)e;
    }
    static void MousePress(int row, string header, int clicks)
    {
        var target = Cell(row, header);
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(args, new object[] { clicks });
        ((FrameworkElement)target.Content).RaiseEvent(args); Pump(15);
    }
    static void Double(int row, string header) { MousePress(row, header, 1); MousePress(row, header, 2); }
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint type);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr block);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr block);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
    [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref Pt point);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetCapture();
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int how);
    [DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr hwnd);
    static void NativeSingle(int row, string header)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        ShowWindow(hwnd, 5); SetActiveWindow(hwnd); w.Activate(); Pump(70);
        var grid = Grid; var cell = Cell(row, header); var center = new Point(cell.ActualWidth / 2, cell.ActualHeight / 2);
        var target = w.InputHitTest(cell.TranslatePoint(center, w)) as FrameworkElement;
        if (target == null || !Tree(cell).Contains(target)) throw new Exception("Unexpected hit target for URL");
        var pixel = cell.PointToScreen(center); var pt = new Pt { X = (int)pixel.X, Y = (int)pixel.Y };
        ScreenToClient(hwnd, ref pt); var lp = (IntPtr)((pt.Y << 16) | (pt.X & 65535));
        var source = HwndSource.FromHwnd(hwnd); int native = 0, downs = 0;
        HwndSourceHook hook = delegate (IntPtr h, int m, IntPtr wp, IntPtr p, ref bool taken)
        {
            if (m == 0x0200 || m == 0x0201 || m == 0x0202) native++;
            return IntPtr.Zero;
        };
        MouseButtonEventHandler routed = delegate (object s, MouseButtonEventArgs e)
        {
            downs++; var actual = e.OriginalSource as FrameworkElement;
            File.AppendAllText(log, "WINDOW INPUT target=" + (actual == null ? "unknown" : actual.GetType().Name) + " expected-cell=" + Tree(cell).Contains(actual) + " clicks=" + e.ClickCount + "\n");
        };
        source.AddHook(hook); w.AddHandler(Mouse.PreviewMouseDownEvent, routed, true);
        try
        {
            Mouse.Capture(grid, CaptureMode.SubTree); SetCapture(hwnd);
            if (GetCapture() != hwnd) throw new Exception("Private test window did not obtain input capture");
            PostMessage(hwnd, 0x0200, IntPtr.Zero, lp); Pump(45);
            PostMessage(hwnd, 0x0201, (IntPtr)1, lp); Pump(40); PostMessage(hwnd, 0x0202, IntPtr.Zero, lp); Pump(50);
        }
        finally { Mouse.Capture(null); ReleaseCapture(); source.RemoveHook(hook); w.RemoveHandler(Mouse.PreviewMouseDownEvent, routed); }
        if (downs != 0) return;
        // Window stations without a mouse device can receive HWND messages while WPF
        // suppresses them before hit testing. Exercise that same visual target directly.
        File.AppendAllText(log, "Private station routed no pointer input from " + native + " native messages; exercising WPF hit-tested point.\n");
        var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        target.RaiseEvent(press); Pump(40);
    }
    static int WaitClick { get { return (int)GetDoubleClickTime() + 130; } }
    static string ReadClip()
    {
        if (!OpenClipboard(IntPtr.Zero)) return "<busy>";
        try { var h = GetClipboardData(13); if (h == IntPtr.Zero) return ""; var ptr = GlobalLock(h); try { return Marshal.PtrToStringUni(ptr); } finally { GlobalUnlock(h); } } finally { CloseClipboard(); }
    }
    static void Sentinel() { if (!(bool)Static("ClipboardWriter", "TryWrite", new WindowInteropHelper(w).Handle, "clipboard fixture")) throw new Exception("Cannot seed private clipboard"); }
    static Thread Hold(int ms)
    {
        var ready = new ManualResetEvent(false); bool locked = false;
        var thread = new Thread(delegate ()
        {
            locked = OpenClipboard(IntPtr.Zero); ready.Set(); if (!locked) return; try { Thread.Sleep(ms); } finally { CloseClipboard(); }
        }); thread.IsBackground = true; thread.Start(); ready.WaitOne(); ready.Dispose(); if (!locked) throw new Exception("Cannot hold private clipboard"); return thread;
    }
    static void Capture(string name)
    {
        Pump(80); var e = (FrameworkElement)w.Content; e.UpdateLayout(); var b = new RenderTargetBitmap((int)(e.ActualWidth * 1.5), (int)(e.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        b.Render(e); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b)); using (var s = File.Create(Path.Combine(root, name + ".png"))) png.Save(s);
    }
    static void Seed(string file, bool legacy)
    {
        var old = New("Book", file); Call(old, "Create", "fixture-key");
        Call(old, "Change", (Action)delegate
        {
            var site = Call(old, "AddSite", "Google", "https://accounts.google.com/");
            Static("Book", "UseNotes", site, true);
            Call(old, "SaveAccount", null, "Google", "https://accounts.google.com/first", "work@example.invalid", "Fake-A!", "工作", new Dictionary<string, string> { { "恢复邮箱", "back@example.invalid" } });
            Call(old, "SaveAccount", null, "Google", "https://accounts.google.com/second?u=2", "home@example.invalid", "Fake-B%", "个人", null);
            Call(old, "SaveAccount", null, "GitHub", "https://github.com/login", "demo-dev", "Fake-C", "", null);
        }); Call(old, "Dispose");
        if (!legacy) return;
        app = (Application)Static("App", "Setup"); app.ShutdownMode = ShutdownMode.OnExplicitShutdown; Start(file);
        One<PasswordBox>("打开密码").Password = "fixture-key"; Click("打开账号本"); Click("Google");
        var held = Hold(1800); Call(w, "Copy", Grid.Items[0], "Password");
        bool reproduced = UI<TextBlock>().Any(t => t.Text.Contains("剪贴板正忙")); held.Join();
        if (reproduced) File.AppendAllText(log, "OBSERVED original 1.1 busy-clipboard message under contention\n");
        w.Close();
    }
    static void Start(string file)
    {
        w = (Window)New("MainWindow", New("Book", file)); w.Width = 1160; w.Height = 720; w.Show(); Pump(130);
    }
    static void Auto(string pass)
    {
        One<PasswordBox>("打开密码").Password = pass;
        Until(() => Named<PasswordBox>("打开密码").Count == 0);
        if (Named<PasswordBox>("打开密码").Count != 0) throw new Exception("Did not auto-open");
    }
    static void Login()
    {
        var input = One<PasswordBox>("打开密码");
        input.Password = "fixture"; Pump(520); Assert(Named<PasswordBox>("打开密码").Count == 1, "partial password stays locked");
        input.Password = "fixture-key";
        var gate = w.GetType().GetField("autoUnlock", Any).GetValue(w); Call(gate, "Submit"); input.Password = "fixture-keyWRONG";
        Pump(720); Assert(Named<PasswordBox>("打开密码").Count == 1, "stale correct result cannot unlock a changed password");
        Auto("fixture-key"); Assert(Grid.Items.Count == 3, "exact pasted password opens the seeded vault without click or Enter");
    }
    static void AccountGestures()
    {
        Click("Google"); Assert(Headers().Contains("网站") && !Headers().Contains("操作") && Grid.Items.Count == 2, "website view has edit-by-name column and no actions column");
        Sentinel(); Click("accounts.google.com"); Assert(ReadClip() == "https://accounts.google.com/", "website header also copies the complete default URL");
        Sentinel(); MousePress(1, "账号", 1); Pump(WaitClick); Assert(ReadClip() == "home@example.invalid", "single click copies selected account");
        MousePress(1, "账号", 1); Pump(WaitClick); Assert(!Cell(1, "账号").IsEditing && ReadClip() == "home@example.invalid", "second independent single click stays out of edit mode");
        MousePress(1, "密码", 1); Pump(WaitClick); Assert(ReadClip() == "Fake-B%", "single password click copies real value from masked cell");
        MousePress(1, "登录网址", 1); Pump(WaitClick); Assert(ReadClip() == "https://accounts.google.com/second?u=2", "URL copy keeps scheme, path and query");
        Sentinel(); MousePress(0, "账号", 1); Call(w, "OnDeactivated", EventArgs.Empty); Assert(ReadClip() == "work@example.invalid", "switching away flushes a pending single click before paste");
        Sentinel(); var held = Hold(WaitClick + 800); MousePress(0, "密码", 1);
        Until(() => ReadClip() == "Fake-A!", WaitClick + 2700); held.Join(); Assert(ReadClip() == "Fake-A!", "clipboard held across click automatically recovers without another click");
        Sentinel(); held = Hold(WaitClick + 800); MousePress(0, "密码", 1); Pump(WaitClick); MousePress(1, "账号", 1);
        Until(() => ReadClip() == "home@example.invalid", WaitClick + 2700); held.Join(); Assert(ReadClip() == "home@example.invalid", "newer click takes priority over a waiting password copy");
        Sentinel(); Double(1, "密码"); Pump(WaitClick); var input = Tree(Grid).OfType<TextBox>().First(t => t.IsVisible);
        Assert(input.Text == "Fake-B%" && ReadClip() == "clipboard fixture", "double click edits password without copying it");
        input.Text = "Changed, synthetic!"; Grid.CommitEdit(DataGridEditingUnit.Cell, true); Grid.CommitEdit(DataGridEditingUnit.Row, true); Pump();
        Double(1, "账号"); input = Tree(Grid).OfType<TextBox>().First(t => t.IsVisible); input.Text = "changed@example.invalid";
        Grid.CommitEdit(DataGridEditingUnit.Cell, true); Grid.CommitEdit(DataGridEditingUnit.Row, true); Pump();
        Assert(!Cell(1, "账号").IsEditing, "inline account editing commits");
        Double(1, "网站"); Assert(One<TextBox>("账号").Text == "changed@example.invalid" && One<PasswordBox>("密码").Password == "Changed, synthetic!", "double-click website opens precisely that row's full editor"); Click("取消");
        Double(0, "网站"); Assert(One<TextBox>("账号").Text == "work@example.invalid", "a second row with the same website has its own editor"); Click("取消");
        Click("全部账号"); Assert(Headers().Contains("网站") && !Headers().Contains("操作"), "all-accounts view uses identical gestures"); Double(2, "网站");
        Assert(One<TextBox>("账号").Text == "demo-dev", "edit-by-website also works across sites"); Click("取消");
        Click("Google"); Capture("accounts"); Click("增删列"); Capture("columns"); Click("取消");
        Sentinel(); NativeSingle(1, "登录网址"); Pump(WaitClick + 180);
        Assert(ReadClip() == "https://accounts.google.com/second?u=2", "click at the center of the URL cell copies the right row");
        Sentinel(); held = Hold(WaitClick + 450); MousePress(0, "密码", 1); Pump(WaitClick); Click("锁定"); held.Join(); Pump(300);
        Assert(ReadClip() == "clipboard fixture", "a pending clipboard retry cannot copy after locking"); Auto("fixture-key");
    }
    static void NewTable(string name, params string[] columns)
    {
        Click("新建表格"); Fill("表格名称", name);
        for (int i = 0; i < columns.Length; i++) { if (i != 0) Click("加一列"); Fill("列名", columns[i], i); }
        Click("创建表格");
    }
    static void Records()
    {
        Click("其他"); Assert(Named<Button>("新建表格").Count > 0 && !Named<TextBox>("账号").Any(), "Other is a separate top-level category");
        NewTable("设备清单", "设备名", "序列号", "购买日期");
        Click("添加记录"); Fill("设备名", "工作笔记本"); Fill("序列号", "0007-AX"); Fill("购买日期", "2026-09-12"); Click("保存记录");
        Click("添加记录"); Fill("设备名", "桌面显示器"); Fill("序列号", "0008-CS"); Fill("购买日期", "2026-10-03"); Click("保存记录");
        Assert(Headers().SequenceEqual(new[] { "设备名", "序列号", "购买日期" }) && Grid.Items.Count == 2, "records require only the three user-defined fields");
        MousePress(0, "序列号", 1); Pump(WaitClick); Assert(ReadClip() == "0007-AX", "custom data copies verbatim including leading zeros");
        Double(0, "序列号"); var input = Tree(Grid).OfType<TextBox>().First(t => t.IsVisible); input.Text = "0007-AZ"; Grid.CommitEdit(DataGridEditingUnit.Cell, true); Grid.CommitEdit(DataGridEditingUnit.Row, true); Pump();
        Click("设置表格"); Fill("列名", "资产编号", 1); Click("加一列"); Fill("列名", "位置", 3); Click("保存设置");
        MousePress(0, "资产编号", 1); Pump(WaitClick); Assert(ReadClip() == "0007-AZ", "renaming a custom column preserves its existing values");
        Click("编辑所选记录"); Fill("位置", "书房"); Click("保存记录");
        MousePress(1, "设备名", 1); Click("编辑所选记录"); Fill("位置", "工作区"); Click("保存记录");
        var grid = Grid; var col = grid.Columns.Single(c => (string)c.Header == "位置"); col.DisplayIndex = 1; Call(grid, "OnColumnReordered", new DataGridColumnEventArgs(col)); Pump();
        Click("其他"); Click("设备清单"); Assert(Headers().SequenceEqual(new[] { "设备名", "位置", "资产编号", "购买日期" }), "custom field order survives navigation");
        Capture("other");
        Click("设置表格"); Click("移除", 1); Click("保存设置"); Assert(Named<Button>("确认删除").Count == 1, "removing a populated custom column asks for confirmation"); Click("取消");
        Click("设置表格"); Click("移除", 1); Click("保存设置"); Click("确认删除"); Assert(!Headers().Contains("位置") && Grid.Items.Count == 2, "confirmed deletion removes only the chosen column");
        Click("其他"); NewTable("Google", "密码", "账号", "#site");
        Click("添加记录"); Fill("密码", "ordinary text"); Fill("#site", "自定义"); Click("保存记录");
        Assert(Headers().SequenceEqual(new[] { "密码", "账号", "#site" }) && Grid.Items.Count == 1, "even normally reserved labels are freely usable, with no required username");
        Click("全部账号"); Assert(Grid.Items.Count == 3 && Named<Button>("Google").Count == 1, "record tables do not mix with websites or account counts");
        Click("其他"); Fill("搜索表格或内容", "0007-AZ"); Pump(); Assert(UI<TextBlock>().Any(t => t.Text == "设备清单"), "Other search can find stored cell content");
    }
    static void Persistence()
    {
        Click("锁定"); Auto("fixture-key"); Click("其他"); Click("设备清单");
        Assert(Headers().SequenceEqual(new[] { "设备名", "资产编号", "购买日期" }) && Grid.Items.Count == 2, "records and schema survive an encrypted reopen");
        string backup = Path.Combine(root, "backup.kdbx"); Call(Store, "Backup", backup);
        object dest = New("Book", Path.Combine(root, "restored", "book.kdbx")); Call(dest, "Create", "dest-key");
        Assert((int)Call(dest, "ImportFile", backup, "fixture-key") == 6, "backup import restores 3 accounts and 3 custom records");
        Assert(Seq(Get(dest, "Sites")).Count() == 2 && Seq(Get(dest, "RecordTables")).Count() == 2, "backup preserves independent table kinds and same-name site/table");
        Assert((int)Call(dest, "ImportFile", backup, "fixture-key") == 0, "repeated backup import is idempotent");
        string csv = Path.Combine(root, "records.csv");
        File.WriteAllText(csv, "编号,说明\r\n001,\"中文,含逗号\r\n和换行\"\r\n", new UTF8Encoding(true));
        object[] args = { csv, false, null }; var rows = Static("Book", "ReadCsvRows", args);
        object[] import = { null, "导入资料", args[2], rows, 0 }; object result = null;
        Call(dest, "Change", (Action)delegate { result = Call(dest, "ImportRecordCsv", import); });
        Assert((int)import[4] == 1 && Seq(Get(result, "Entries")).Count() == 1, "generic CSV import needs no username, password or website header");
        Call(dest, "Dispose");
        var bytes = File.ReadAllBytes(backup); Assert(!Encoding.UTF8.GetString(bytes).Contains("0007-AZ"), "custom records are in the encrypted vault");
        Click("锁定"); w.Close();
    }
    static void FreshSetup()
    {
        Start(Path.Combine(root, "first", "book.kdbx"));
        One<PasswordBox>("打开密码").Password = "first"; One<PasswordBox>("再输入一次").Password = "first";
        Pump(440); Assert(Named<Button>("开始使用").Count == 1, "first-time password creation waits for the explicit confirmation");
        Click("开始使用"); Click("其他"); NewTable("随手记", "内容");
        Click("添加记录"); Fill("内容", "一段自由填写的内容"); Click("保存记录");
        Assert(Grid.Items.Count == 1 && Headers().SequenceEqual(new[] { "内容" }), "a fresh vault can save custom records before its very first website or account");
        Click("全部账号"); Fill("网站名称", "Google"); Fill("账号", "new@example.invalid"); Click("加一列"); Fill("列名", "恢复邮箱");
        Capture("first"); CheckFirstInput(); w.Close();
    }
    static void CheckFirstInput() { Assert(One<TextBox>("账号").Text == "new@example.invalid", "existing first-account and custom-column flow is intact"); }
    [STAThread]
    static int Main(string[] args)
    {
        root = Path.GetFullPath(args[1]); Directory.CreateDirectory(root); log = Path.Combine(root, "checks.txt");
        try
        {
            assembly = Assembly.LoadFrom(Path.GetFullPath(args[2]));
            if (args[0] == "seed" || args[0] == "seed-legacy") { Seed(Path.Combine(root, "vault.kdbx"), args[0] == "seed-legacy"); return 0; }
            app = (Application)Static("App", "Setup"); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Start(Path.Combine(root, "vault.kdbx")); Login(); AccountGestures(); Records(); Persistence(); FreshSetup();
            Mutex live;
            if (Mutex.TryOpenExisting("Local\\AccountBookDesktop-" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value, out live))
            { live.Dispose(); File.WriteAllText(Path.Combine(root, "user-instance-running"), "active"); }
            File.AppendAllText(log, "COMPLETE\n"); return 0;
        }
        catch (Exception ex) { File.AppendAllText(log, "FAIL " + ex + "\n"); return 1; }
        finally { if (w != null && w.IsVisible) w.Close(); if (app != null) app.Shutdown(); }
    }
}
