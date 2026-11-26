using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KeePassLib.Keys;

namespace AccountBook
{
    // Only one KDBX verification runs at a time. An old result cannot open a newer input.
    internal sealed class AutoUnlock : IDisposable
    {
        readonly PasswordBox input;
        readonly string path;
        readonly Action<Book> accepted;
        readonly Action<Exception> report;
        readonly DispatcherTimer debounce;
        int revision;
        bool running, ready, manual, disposed;

        public AutoUnlock(PasswordBox input, string path, Action<Book> accepted, Action<Exception> report)
        {
            this.input = input;
            this.path = path;
            this.accepted = accepted;
            this.report = report;
            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            debounce.Tick += Due;
            input.PasswordChanged += Changed;
        }

        void Changed(object sender, RoutedEventArgs e)
        {
            revision++;
            ready = manual = false;
            debounce.Stop();
            report(null);
            if (input.Password.Length != 0)
                debounce.Start();
        }

        void Due(object sender, EventArgs e)
        {
            debounce.Stop();
            ready = true;
            Check();
        }

        public void Submit()
        {
            if (input.Password.Length == 0)
                return;
            manual = true;
            Due(null, EventArgs.Empty);
        }

        async void Check()
        {
            if (disposed || running || !ready)
                return;
            int attempt = revision;
            string password = input.Password;
            var candidate = new Book(path);
            var dispatcher = input.Dispatcher;
            running = true;
            ready = false;
            Exception error = null;
            try
            {
                await Task.Run(() => candidate.Open(password)).ConfigureAwait(false);
            }
            catch (Exception ex) { error = ex; }
            try
            {
                await dispatcher.InvokeAsync(new Action(delegate
                {
                    if (!disposed && revision == attempt)
                    {
                        ready = false;
                        if (error == null)
                        {
                            var opened = candidate;
                            candidate = null;
                            accepted(opened);
                        }
                        else if (manual || !(error is InvalidCompositeKeyException))
                            report(error);
                    }
                    if (candidate != null)
                    {
                        candidate.Dispose();
                        candidate = null;
                    }
                    running = false;
                    if (!disposed && ready)
                        Check();
                })).Task.ConfigureAwait(false);
            }
            catch (TaskCanceledException) { /* The window's Dispatcher has shut down. */ }
            finally { if (candidate != null) candidate.Dispose(); }
        }

        public void Dispose()
        {
            disposed = true;
            debounce.Stop();
            debounce.Tick -= Due;
            input.PasswordChanged -= Changed;
        }
    }
}
