using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Shell;
using KeePassLib.Native;

[assembly: AssemblyTitle("方格匣")]
[assembly: AssemblyProduct("方格匣 · GridCoffer")]
[assembly: AssemblyDescription("按网站整理多个账号的 Windows 本地密码本")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace AccountBook
{
    internal static class App
    {
        public const string DisplayName = "方格匣";
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        public static Application Setup()
        {
            NativeLib.AllowNative = false;
            var app = new Application();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AccountBook.Theme.xaml"))
                app.Resources = (ResourceDictionary)XamlReader.Load(stream);
            return app;
        }
        [STAThread]
        public static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, "Local\\AccountBookDesktop-" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value, out first))
            {
                if (!first)
                {
                    var me = System.Diagnostics.Process.GetCurrentProcess();
                    var names = new[] { me.ProcessName, "GridCoffer", "账号本" };
                    var last = names.Distinct(StringComparer.OrdinalIgnoreCase)
                        .SelectMany(System.Diagnostics.Process.GetProcessesByName)
                        .FirstOrDefault(p => p.Id != me.Id && p.SessionId == me.SessionId &&
                            p.MainWindowHandle != IntPtr.Zero && (p.MainWindowTitle == DisplayName || p.MainWindowTitle == "账号本"));
                    if (last != null)
                    {
                        if (IsIconic(last.MainWindowHandle))
                            ShowWindowAsync(last.MainWindowHandle, 9);
                        SetForegroundWindow(last.MainWindowHandle);
                    }
                    return;
                }
                var app = Setup();
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "账号本", "账号本.kdbx");
                var w = new MainWindow(new Book(data));
                app.Run(w);
            }
        }
    }
}
