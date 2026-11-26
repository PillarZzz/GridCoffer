using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KeePassLib;

namespace AccountBook
{
    using L = Look;
    internal sealed partial class MainWindow
    {
        const string SiteColumn = "#site";
        DispatcherTimer pendingCopy;
        Action copyOnLeave;
        BookRow lastClickedRow;
        AccountColumn lastClickedColumn;
        Point copyClickPoint;
        bool trackingCopyMove;
        DataGridCell editingCell;
        DataGridColumn expandedEditCol;
        DataGridLength savedEditWidth;
        double savedEditMinWidth;

        void RestoreEditColumnWidth()
        {
            if (expandedEditCol != null)
            {
                expandedEditCol.MinWidth = savedEditMinWidth;
                expandedEditCol.Width = savedEditWidth;
                expandedEditCol = null;
            }
        }

        static bool IsInteractiveAncestor(DependencyObject source)
        {
            while (source != null)
            {
                if (source is Button || source is TextBox || source is PasswordBox || source is CheckBox || source is ComboBox || source is MenuItem || source is DataGridCell)
                    return true;
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        void OnWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (table == null) return;
            var activeCell = (editingCell != null && editingCell.IsEditing)
                ? editingCell
                : GetCell(Keyboard.FocusedElement as DependencyObject);
            if (activeCell == null || !activeCell.IsEditing) return;

            var source = e.OriginalSource as DependencyObject;
            var clickedCell = GetCell(source);
            if (clickedCell == activeCell) return;

            if (!FinishCell())
            {
                e.Handled = true;
                return;
            }
            editingCell = null;
            RestoreEditColumnWidth();
            if (clickedCell == null && !IsInteractiveAncestor(source))
                Keyboard.ClearFocus();
        }

        void CancelCellGesture()
        {
            if (pendingCopy != null)
                pendingCopy.Stop();
            pendingCopy = null;
            copyOnLeave = null;
            lastClickedRow = null;
            lastClickedColumn = null;
            trackingCopyMove = false;
        }

        DataGrid BuildTable(List<BookRow> data, PwGroup group)
        {
            var grid = new DataGrid { Margin = new Thickness(0) };
            bool custom = Book.IsRecordTable(group);
            if (custom)
            {
                foreach (var field in Book.Fields(group))
                    AddCol(grid, field.Key, field.Name, 1, 105, false, true);
            }
            else
            {
                // This column is also the row editor in individual website views.
                var siteColumn = AddCol(grid, SiteColumn, "网站", .86, 98, true, false);
                siteColumn.CanUserReorder = false;
                var keys = Book.Columns(group);
                if (group == null)
                {
                    var used = new HashSet<string>(data.Select(a => a.Group).Distinct().SelectMany(Book.Columns));
                    keys = Book.Basic.Where(used.Contains).ToList();
                }
                foreach (var key in keys)
                {
                    double passWeight = revealPasswords ? 1.18 : .90;
                    double passMin = revealPasswords ? 132 : 110;
                    double weight = key == Book.User ? 1.64 : key == Book.Url ? 1.04 : key == Book.Pass ? passWeight : .94;
                    double min = key == Book.User ? 156 : key == Book.Pass ? passMin : key == Book.Url ? 100 : 88;
                    AddCol(grid, key, Book.Label(key), weight, min, false, false);
                }
            }
            grid.ItemsSource = data;
            grid.PreviewMouseLeftButtonDown += GridClick;
            grid.PreviewMouseMove += GridMouseMove;
            grid.MouseLeave += GridMouseLeave;
            grid.PreviewKeyDown += GridKey;
            grid.LoadingRow += delegate (object sender, DataGridRowEventArgs e)
            {
                var rowData = e.Row.Item as BookRow;
                if (rowData != null)
                    e.Row.ContextMenu = BuildRowMenu(grid, rowData, custom);
            };
            grid.BeginningEdit += delegate (object sender, DataGridBeginningEditEventArgs e)
            {
                CancelCellGesture();
                HideToast(true);
                var column = e.Column as AccountColumn;
                var row = e.Row.Item as BookRow;
                if (column != null && row != null && column.HiddenFor(row))
                {
                    e.Cancel = true;
                    Say("在这个网站的「增删列」中启用此列后即可编辑");
                    return;
                }
                editingCell = GetCell(e.Column.GetCellContent(e.Row));
                // Auto-expand narrow columns (especially Password & URL) while inline editing so full text is clearly visible
                if (column != null && row != null)
                {
                    RestoreEditColumnWidth();
                    string val = row.Value(column.Key);
                    double needed = column.Key == Book.Pass
                        ? Math.Max(260, Math.Min(380, val.Length * 9.2 + 44))
                        : Math.Max(200, Math.Min(360, val.Length * 8.4 + 36));
                    if (column.ActualWidth < needed)
                    {
                        expandedEditCol = column;
                        savedEditWidth = column.Width;
                        savedEditMinWidth = column.MinWidth;
                        column.MinWidth = needed;
                        column.Width = new DataGridLength(needed);
                    }
                }
            };
            grid.CellEditEnding += delegate
            {
                editingCell = null;
                Dispatcher.BeginInvoke(new Action(RestoreEditColumnWidth), DispatcherPriority.Background);
            };
            if (group != null)
            {
                string id = group.Uuid.ToHexString();
                grid.ColumnReordered += delegate
                {
                    try
                    {
                        var order = grid.Columns.Cast<AccountColumn>().Where(c => c.Key != SiteColumn)
                            .OrderBy(c => c.DisplayIndex).Select(c => c.Key).ToArray();
                        book.Change(delegate
                        {
                            if (custom)
                                book.ReorderRecordTable(book.RecordTableById(id), order);
                            else
                                Book.SetColumns(book.SiteById(id), order);
                        });
                        Say("列顺序已保存");
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            Home(id, custom);
                            Say(Message(ex), true);
                        }));
                    }
                };
            }
            return grid;
        }

        ContextMenu BuildRowMenu(DataGrid grid, BookRow row, bool custom)
        {
            var menu = new ContextMenu();
            if (custom)
            {
                menu.Items.Add(MakeMenuItem("复制当前格", "copy", delegate
                {
                    var col = grid.CurrentCell.Column as AccountColumn;
                    if (col != null)
                        CopyCell(grid, row, col, false);
                    else
                    {
                        var first = grid.Columns.OfType<AccountColumn>().FirstOrDefault();
                        if (first != null)
                            CopyCell(grid, row, first, false);
                    }
                }));
                menu.Items.Add(MakeMenuItem("编辑这条记录", "edit", () => RecordForm(row.Group, row.Entry)));
                menu.Items.Add(new Separator());
                menu.Items.Add(MakeMenuItem("删除记录", "bin", delegate
                {
                    string tableId = row.Group.Uuid.ToHexString();
                    string entryId = row.Entry.Uuid.ToHexString();
                    Confirm("删除这条记录？", "记录将从「" + row.Group.Name + "」移除。", "删除记录", delegate
                    {
                        book.Change(() => book.RecordTableById(tableId).Entries.Remove(LiveEntry(entryId)));
                        Home(tableId, true);
                        Say("记录已删除");
                    });
                }, true));
                return menu;
            }

            menu.Items.Add(MakeMenuItem("复制账号", "copy", () => CopyWithRetry(grid, () => row.Value(Book.User), "账号", false)));
            menu.Items.Add(MakeMenuItem("复制密码", "key", () => CopyWithRetry(grid, () => row.Value(Book.Pass), "密码", false)));
            string rowUrl = row.Value(Book.Url);
            var copyUrlItem = MakeMenuItem("复制登录网址", "link", () => CopyWithRetry(grid, () => row.Value(Book.Url), "登录网址", false));
            copyUrlItem.IsEnabled = !string.IsNullOrWhiteSpace(rowUrl);
            menu.Items.Add(copyUrlItem);

            var openUrlItem = MakeMenuItem("在浏览器打开", "web", () => OpenUrl(row.Value(Book.Url)));
            openUrlItem.IsEnabled = !string.IsNullOrWhiteSpace(rowUrl);
            menu.Items.Add(openUrlItem);

            menu.Items.Add(new Separator());
            menu.Items.Add(MakeMenuItem("编辑账号", "edit", () => OpenAccount(row.Entry)));
            menu.Items.Add(MakeMenuItem("删除账号", "bin", () => DeleteAccount(row.Entry.Uuid.ToHexString()), true));
            return menu;
        }

        static MenuItem MakeMenuItem(string title, string icon, Action act, bool danger = false)
        {
            var item = new MenuItem
            {
                Header = title,
                Icon = L.Icon(icon, 14, danger ? L.Danger : L.Quiet),
                Foreground = L.B(danger ? L.Danger : L.Ink)
            };
            item.Click += delegate { act(); };
            return item;
        }

        AccountColumn AddCol(DataGrid grid, string key, string label, double weight, double min, bool readOnly, bool custom)
        {
            var column = new AccountColumn(this, key, custom)
            {
                Header = label,
                IsReadOnly = readOnly,
                MinWidth = min,
                Width = new DataGridLength(weight, DataGridLengthUnitType.Star)
            };
            grid.Columns.Add(column);
            return column;
        }

        static DataGridCell GetCell(DependencyObject source)
        {
            while (source != null && !(source is DataGridCell))
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            return source as DataGridCell;
        }

        void GridClick(object sender, MouseButtonEventArgs e)
        {
            var grid = (DataGrid)sender;
            var cell = GetCell(e.OriginalSource as DependencyObject);
            if (cell == null || cell.IsEditing)
                return;
            var column = cell.Column as AccountColumn;
            var row = cell.DataContext as BookRow;
            if (row == null || column == null)
                return;
            e.Handled = true; // A second single click on a selected WPF cell ordinarily starts editing it.
            bool doubleClick = e.ClickCount >= 2 && (e.ClickCount % 2 == 0) &&
                               lastClickedRow == row && lastClickedColumn == column;
            CancelCellGesture();
            if (!FinishCell())
                return;
            grid.CurrentCell = new DataGridCellInfo(row, column);
            cell.Focus();
            cell.IsSelected = true;
            lastClickedRow = row;
            lastClickedColumn = column;
            if (column.HiddenFor(row))
                return;
            if (doubleClick)
            {
                if (column.Key == SiteColumn)
                    OpenAccount(row.Entry);
                else
                    grid.BeginEdit();
            }
            else if (column.Copyable)
            {
                copyClickPoint = e.GetPosition(grid);
                trackingCopyMove = true;
                CopyCell(grid, row, column, true, cell);
            }
        }

        // Moving cursor >= 12px away after a single click rules out a double-click, flushing copy immediately (~0ms).
        void GridMouseMove(object sender, MouseEventArgs e)
        {
            if (!trackingCopyMove || copyOnLeave == null)
                return;
            var pos = e.GetPosition((IInputElement)sender);
            double dx = pos.X - copyClickPoint.X;
            double dy = pos.Y - copyClickPoint.Y;
            if (dx * dx + dy * dy >= 144)
            {
                trackingCopyMove = false;
                copyOnLeave();
            }
        }

        void GridMouseLeave(object sender, MouseEventArgs e)
        {
            if (trackingCopyMove && copyOnLeave != null)
            {
                trackingCopyMove = false;
                copyOnLeave();
            }
        }

        void GridKey(object sender, KeyEventArgs e)
        {
            var grid = (DataGrid)sender;
            var row = grid.CurrentCell.Item as BookRow;
            var col = grid.CurrentCell.Column as AccountColumn;
            var cell = GetCell(e.OriginalSource as DependencyObject);
            if (row == null || col == null || (cell != null && cell.IsEditing))
                return;
            if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && col.Copyable && !col.HiddenFor(row))
            {
                e.Handled = true;
                CancelCellGesture();
                CopyCell(grid, row, col, false, cell);
            }
            else if (e.Key == Key.Enter && col.Key == SiteColumn)
            {
                e.Handled = true;
                OpenAccount(row.Entry);
            }
        }

        void CopyCell(DataGrid grid, BookRow row, AccountColumn col, bool waitForDoubleClick, DataGridCell cell = null)
        {
            if (row != null && !Book.IsRecordTable(row.Group))
                book.RecordUse(row.Group);
            CopyWithRetry(grid, () => row.Value(col.Key), (string)col.Header, waitForDoubleClick, cell);
        }

        void FlashCopiedCell(DataGridCell cell)
        {
            if (cell == null) return;
            cell.Background = L.B("#E4F7E9");
            cell.BorderBrush = L.B("#8AD89E");
            var reset = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            reset.Tick += delegate
            {
                reset.Stop();
                cell.ClearValue(Control.BackgroundProperty);
                cell.ClearValue(Control.BorderBrushProperty);
            };
            reset.Start();
        }

        void CopyWithRetry(DataGrid grid, Func<string> readValue, string label, bool waitForDoubleClick, DataGridCell sourceCell = null)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
            pendingCopy = timer;
            var elapsed = new Stopwatch();
            int delay = 28;
            string value = null;
            EventHandler attempt = delegate
            {
                timer.Stop();
                trackingCopyMove = false;
                if (pendingCopy != timer || table != grid || !book.IsOpen)
                    return;
                copyOnLeave = null;
                try
                {
                    if (value == null)
                        value = readValue();
                    if (value.Length == 0)
                        Say(label + "为空");
                    else if (ClipboardWriter.TryWrite(new WindowInteropHelper(this).Handle, value))
                    {
                        FlashCopiedCell(sourceCell);
                        Say(label + "已复制");
                    }
                    else if (elapsed.ElapsedMilliseconds >= 2400)
                        Say("剪贴板仍被其他程序占用，暂未复制", true);
                    else
                    {
                        elapsed.Start();
                        timer.Interval = TimeSpan.FromMilliseconds(delay);
                        delay = Math.Min(delay + 28, 160);
                        timer.Start();
                        return;
                    }
                }
                catch (Exception ex) { Say(Message(ex), true); }
                pendingCopy = null;
            };
            timer.Tick += attempt;
            if (waitForDoubleClick)
            {
                // Cap disambiguation delay at 210ms (2.4x snappier than Windows' 500ms default),
                // preventing accidental copy during normal double-clicks while early-flushing (~0ms) on pointer movement or focus loss.
                int waitMs = Math.Min((int)ClipboardWriter.GetDoubleClickTime(), 210);
                timer.Interval = TimeSpan.FromMilliseconds(Math.Max(60, waitMs));
                copyOnLeave = () => attempt(null, EventArgs.Empty);
                timer.Start();
            }
            else
                attempt(null, EventArgs.Empty);
        }

        sealed class AccountColumn : DataGridColumn
        {
            readonly MainWindow window;
            readonly bool custom;
            public readonly string Key;
            public bool Copyable
            {
                get
                {
                    return custom || Key == Book.User || Key == Book.Pass || Key == Book.Url;
                }
            }
            public AccountColumn(MainWindow window, string key, bool custom)
            {
                this.window = window;
                Key = key;
                this.custom = custom;
            }
            public bool HiddenFor(BookRow row)
            {
                return !custom && (Key == Book.Note || Key == Book.Url) && !Book.Columns(row.Group).Contains(Key);
            }
            protected override FrameworkElement GenerateElement(DataGridCell cell, object item)
            {
                var row = item as BookRow;
                if (row == null)
                    return new TextBlock();
                if (HiddenFor(row))
                    return L.Text("—", 13, L.Faint);

                if (Key == SiteColumn)
                {
                    var wrap = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = Brushes.Transparent,
                        Cursor = Cursors.Hand,
                        ToolTip = "双击编辑这条账号记录"
                    };
                    wrap.Children.Add(L.Gap(L.SiteIcon(window.book, row.Group, 22), 0, 0, 8, 0));
                    wrap.Children.Add(L.Text(row.Group.Name, 13.5, L.Blue, true));
                    return wrap;
                }

                string value = row.Value(Key);
                bool secret = Key == Book.Pass || (!Book.Basic.Contains(Key) && row.Entry.Strings.GetSafe(Key).IsProtected);

                if (secret && value.Length != 0)
                {
                    var holder = new Grid
                    {
                        Background = Brushes.Transparent,
                        Cursor = Cursors.Hand,
                        ToolTip = window.revealPasswords ? "单击复制，双击修改" : "单击复制真实密码，双击修改"
                    };
                    if (window.revealPasswords)
                    {
                        holder.Children.Add(L.Mono(value, 13, L.Ink));
                    }
                    else
                    {
                        var pill = L.Box("#F2F2F7", 10, "#E5E5EC");
                        pill.Padding = new Thickness(10, 3.5, 10, 3.5);
                        pill.HorizontalAlignment = HorizontalAlignment.Left;
                        pill.VerticalAlignment = VerticalAlignment.Center;
                        var dots = L.Text("••••••••", 12, L.InkSecondary, true);
                        dots.TextTrimming = TextTrimming.None;
                        pill.Child = dots;
                        holder.Children.Add(pill);
                    }
                    return holder;
                }

                string display = value.Replace("\r", " ").Replace("\n", " ");
                if (Key == Book.Url && display.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    display = display.Substring(8).TrimEnd('/');

                var container = new Grid
                {
                    Background = Brushes.Transparent,
                    Cursor = Copyable && value.Length > 0 ? Cursors.Hand : Cursors.Arrow
                };
                TextBlock text;
                if (display.Length == 0)
                    text = L.Text("—", 13, L.Faint);
                else if (Key == Book.User)
                    text = L.Text(display, 13.5, L.Ink, true);
                else if (Key == Book.Url)
                    text = L.Text(display, 13, L.InkSecondary);
                else
                    text = L.Text(display, 13.5, custom ? L.Ink : L.InkSecondary, false);

                if (Copyable)
                    container.ToolTip = value.Length == 0 ? "双击填写内容" : value + "\n单击即复制，双击修改";
                else if (value.Length != 0)
                    container.ToolTip = value + "\n双击修改";
                container.Children.Add(text);
                return container;
            }
            protected override FrameworkElement GenerateEditingElement(DataGridCell cell, object item)
            {
                var row = (BookRow)item;
                var input = L.Input(row.Value(Key), "");
                input.Tag = null;
                input.DataContext = row;
                input.MinHeight = 34;
                input.FontSize = Key == Book.Pass ? 13 : 13.5;
                if (Key == Book.Pass)
                    input.FontFamily = new FontFamily("Cascadia Mono, Consolas, Segoe UI");
                input.Padding = new Thickness(9, 4, 9, 4);
                return input;
            }
            protected override object PrepareCellForEdit(FrameworkElement element, RoutedEventArgs args)
            {
                var input = (TextBox)element;
                input.Focus();
                input.SelectAll();
                return input.Text;
            }
            protected override bool CommitCellEdit(FrameworkElement element)
            {
                var input = (TextBox)element;
                var row = (BookRow)input.DataContext;
                if (input.Text == row.Value(Key))
                    return true;
                try
                {
                    window.book.Change(() => window.book.SetCell(row.Entry, Key, input.Text));
                    window.Say("修改已保存");
                    return true;
                }
                catch (Exception ex) { window.Say(Message(ex), true); input.ToolTip = Message(ex); return false; }
            }
        }
    }
}
