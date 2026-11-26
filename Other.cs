using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using KeePassLib;

namespace AccountBook
{
    using L = Look;
    internal sealed partial class MainWindow
    {
        PwGroup ActiveRecordTable
        {
            get
            {
                return otherMode && selected != null ? book.RecordTableById(selected) : null;
            }
        }

        void RecordContent()
        {
            var group = ActiveRecordTable;
            var page = L.Rows(0, 22, -1, 0);
            main.Children.Add(page);
            var heading = L.Cols(-1, 0);
            L.At(page, heading);

            var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (group == null)
            {
                title.Children.Add(L.Text("其他", 28, L.Ink, true));
                title.Children.Add(L.Gap(L.Text("在自定义表格里保存各类重要资料，每一列都可以自由命名。", 13.5, L.Quiet), 0, 6, 0, 0));
            }
            else
            {
                var headRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var emblem = L.Box("#EBF4FF", 14, "#D6E9FF");
                emblem.Width = 50;
                emblem.Height = 50;
                emblem.Child = L.Icon("columns", 22, L.Blue);
                headRow.Children.Add(L.Gap(emblem, 0, 0, 15, 0));
                var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textStack.Children.Add(L.Text(group.Name, 28, L.Ink, true));
                var pills = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                pills.Children.Add(L.Pill(Book.Fields(group).Count + " 列", "#E8F3FF", L.Blue, 11.5, true));
                pills.Children.Add(L.Gap(L.Pill(group.Entries.UCount + " 条记录", "#EAEAEF", L.InkSecondary, 11.5, true), 6, 0, 0, 0));
                textStack.Children.Add(pills);
                headRow.Children.Add(textStack);
                title.Children.Add(headRow);
            }
            L.At(heading, title);

            var add = L.Button(group == null ? "新建表格" : "添加记录", delegate
            {
                if (group == null)
                    RecordTableForm(null);
                else
                    RecordForm(group, null);
            }, "Primary", "plus");
            add.VerticalAlignment = VerticalAlignment.Center;
            add.ToolTip = group == null ? "创建自定义表格 (Ctrl+N)" : "添加一条新记录 (Ctrl+N)";
            L.At(heading, add, 0, 1);

            if (group == null)
                TableDirectory(page);
            else
                RecordGrid(page, group);

            status = L.Text("已保存到本机", 12, L.Quiet);
            status.HorizontalAlignment = HorizontalAlignment.Right;
            L.At(page, L.Gap(status, 0, 12, 2, 0), 3);
        }

        void TableDirectory(Grid page)
        {
            var list = new StackPanel { Margin = new Thickness(12, 6, 16, 16) };
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(-12, -6, -12, -12) };
            L.At(page, scroll, 2);

            foreach (var g in book.RecordTables)
            {
                var fields = Book.Fields(g);
                if (query.Length > 0 && !ContainsQuery(g.Name) && !fields.Any(f => ContainsQuery(f.Name)) &&
                    !g.Entries.Any(e => fields.Any(f => ContainsQuery(e.Strings.ReadSafe(f.Key)))))
                    continue;
                string id = g.Uuid.ToHexString();

                var b = L.Button(g.Name, () => Home(id, true), "CardButton");
                b.Padding = new Thickness(18, 16, 18, 16);
                b.Margin = new Thickness(0, 0, 0, 12);

                var row = L.Cols(46, -1, 0, 20);
                var iconBox = L.Box("#EBF4FF", 12, "#D6E9FF");
                iconBox.Width = 42;
                iconBox.Height = 42;
                iconBox.HorizontalAlignment = HorizontalAlignment.Left;
                iconBox.Child = L.Icon("columns", 19, L.Blue);
                L.At(row, iconBox, 0, 0);

                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 14, 0) };
                text.Children.Add(L.Text(g.Name, 16, L.Ink, true));
                var tags = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
                int shown = 0;
                foreach (var f in fields)
                {
                    if (shown >= 6)
                    {
                        tags.Children.Add(L.Gap(L.Pill("+" + (fields.Count - shown), "#EFEFF4", L.Quiet, 11, true), 0, 0, 6, 3));
                        break;
                    }
                    tags.Children.Add(L.Gap(L.Pill(f.Name, "#F2F2F7", L.InkSecondary, 11.5, false), 0, 0, 6, 3));
                    shown++;
                }
                text.Children.Add(tags);
                L.At(row, text, 0, 1);

                var countPill = L.Pill(g.Entries.UCount + " 条记录", "#E8F3FF", L.Blue, 12, true);
                countPill.Margin = new Thickness(6, 0, 12, 0);
                L.At(row, countPill, 0, 2);

                L.At(row, L.Icon("chevron", 16, L.Faint), 0, 3);
                b.Content = row;
                list.Children.Add(b);
            }

            if (list.Children.Count == 0)
            {
                var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(28, 38, 28, 38) };
                var badge = L.Box("#EBF4FF", 16);
                badge.Width = 52;
                badge.Height = 52;
                badge.Child = L.Icon(query.Length == 0 ? "columns" : "search", 22, L.Blue);
                panel.Children.Add(badge);
                var heading = L.Text(query.Length == 0 ? "还没有自定义表格" : "没有找到匹配的表格", 17.5, L.Ink, true);
                heading.HorizontalAlignment = HorizontalAlignment.Center;
                panel.Children.Add(L.Gap(heading, 0, 14, 0, 0));
                var hint = L.Text(query.Length == 0 ? "点右上角「新建表格」，例如建一张设备清单，自定义「设备名」「资产编号」「购买日期」等列。" : "试试表格名称、列名或记录里的关键词。", 13.5, L.Quiet);
                hint.TextWrapping = TextWrapping.Wrap;
                hint.TextAlignment = TextAlignment.Center;
                hint.MaxWidth = 440;
                panel.Children.Add(L.Gap(hint, 0, 7, 0, 0));
                var card = L.ElevatedCard(panel, 18, 26, 6, 0.052);
                list.Children.Add(card);
            }
        }

        bool ContainsQuery(string value)
        {
            return value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        void RecordGrid(Grid page, PwGroup group)
        {
            var fields = Book.Fields(group);
            var rows = group.Entries.Where(e => query.Length == 0 || fields.Any(f => ContainsQuery(e.Strings.ReadSafe(f.Key))))
                .Select(e => new BookRow(book, e)).ToList();

            var layout = L.Rows(52, 0, 44);
            var card = L.ElevatedCard(layout, 18, 26, 6, 0.052);
            card.VerticalAlignment = VerticalAlignment.Top;
            L.At(page, card, 2);

            var top = L.Cols(-1, 0, 0);
            top.Margin = new Thickness(18, 0, 12, 0);
            L.At(layout, top);

            var cardTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cardTitle.Children.Add(L.Text("记录", 15, L.Ink, true));
            cardTitle.Children.Add(L.Gap(L.Pill(rows.Count.ToString(), "#EFEFF4", L.InkSecondary, 11.5, true), 8, 0, 0, 0));
            L.At(top, cardTitle);

            var edit = L.Button("编辑所选记录", delegate
            {
                var row = table == null ? null : table.CurrentCell.Item as BookRow;
                if (row != null)
                    RecordForm(group, row.Entry);
            }, "Plain", "edit");
            edit.IsEnabled = false;
            L.At(top, edit, 0, 1);

            var settingsBtn = L.Button("设置表格", () => RecordTableForm(group), "Plain", "columns");
            settingsBtn.Margin = new Thickness(2, 0, 0, 0);
            L.At(top, settingsBtn, 0, 2);

            if (rows.Count == 0)
            {
                var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 40, 20, 40) };
                var msg = L.Text(query.Length == 0 ? "还没有记录，点「添加记录」开始填写。" : "没有找到匹配的记录。", 14, L.Quiet);
                msg.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(msg);
                L.At(layout, empty, 1);
            }
            else
            {
                var grid = BuildTable(rows, group);
                table = grid;
                grid.CurrentCellChanged += delegate
                {
                    edit.IsEnabled = grid.CurrentCell.Item is BookRow;
                };
                L.At(layout, grid, 1);
                Action fit = delegate
                {
                    grid.MaxHeight = Math.Max(90, page.ActualHeight - 216);
                };
                page.SizeChanged += delegate { fit(); };
                Dispatcher.BeginInvoke(fit, DispatcherPriority.Loaded);
            }

            var footBg = new Border
            {
                Background = L.B("#FAFAFC"),
                BorderBrush = L.B("#EFEFF4"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0, 0, 18, 18)
            };
            var foot = L.Cols(0, -1);
            foot.Margin = new Thickness(10, 0, 18, 0);
            L.At(foot, L.Button("添加一行", () => RecordForm(group, null), "Plain", "plus"));
            var tip = L.Text("单击即复制 · 双击修改 · 拖动列标题调整顺序 · 右键更多", 12, L.Quiet);
            tip.HorizontalAlignment = HorizontalAlignment.Right;
            L.At(foot, tip, 0, 1);
            footBg.Child = foot;
            L.At(layout, footBg, 2);
        }

        void RecordTableForm(PwGroup group)
        {
            if (!FinishCell())
                return;
            string id = group == null ? null : group.Uuid.ToHexString();
            var p = Modal(group == null ? "新建表格" : "设置表格", group == null ? "定义表格名称和列名，所有内容将本机加密存储。" : "可修改表名、重命名或增删列，数据不会丢失。");
            var name = L.Input(group == null ? "" : group.Name, "例如 设备清单");
            p.Children.Add(L.Field("表格名称", name));

            var title = L.Cols(-1, 0);
            title.Margin = new Thickness(1, 18, 0, 8);
            L.At(title, L.Text("列名", 13.5, L.Ink, true));
            p.Children.Add(title);

            var holder = new StackPanel();
            p.Children.Add(holder);
            var edits = new List<KeyValuePair<RecordField, TextBox>>();

            Action<RecordField> addField = delegate (RecordField f)
            {
                var text = L.Input(f.Name, "填写列名");
                AutomationProperties.SetName(text, "列名");
                var pair = new KeyValuePair<RecordField, TextBox>(f, text);
                edits.Add(pair);
                var line = L.Cols(-1, 6, 0);
                L.At(line, text);
                var removeBtn = L.Button("移除", delegate
                {
                    edits.Remove(pair);
                    holder.Children.Remove(line);
                }, "Danger");
                removeBtn.MinHeight = 40;
                removeBtn.Padding = new Thickness(10, 6, 10, 6);
                L.At(line, removeBtn, 0, 2);
                holder.Children.Add(L.Gap(line, 0, 3, 0, 4));
            };

            var addColBtn = L.Button("加一列", delegate
            {
                addField(RecordField.New(""));
                edits.Last().Value.Focus();
            }, "SoftPill", "plus");
            addColBtn.MinHeight = 29;
            L.At(title, addColBtn, 0, 1);

            if (group != null)
                foreach (var f in Book.Fields(group))
                    addField(f);
            else
                addField(RecordField.New(""));

            if (group != null)
            {
                var del = L.Button("删除表格", () => Confirm("删除「" + group.Name + "」？", "这张表的 " + group.Entries.UCount + " 条记录也会一起删除。", "删除表格", delegate
                {
                    book.Change(() => book.Data.RootGroup.Groups.Remove(book.RecordTableById(id)));
                    Home(null, true);
                    Say("表格已删除");
                }), "Danger", "bin");
                del.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(L.Gap(del, 0, 10, 0, 0));
            }

            Actions(p, group == null ? "创建表格" : "保存设置", delegate
            {
                var fields = edits.Select(v => new RecordField(v.Key.Key, v.Value.Text)).ToList();
                // Validate before asking to discard any existing column values.
                Book.CheckRecordFields(fields);
                string newName = name.Text.Trim();
                if (newName.Length == 0)
                    throw new ArgumentException("请填写表格名称。");
                if (book.RecordTables.Any(t => t.Uuid.ToHexString() != id && string.Equals(t.Name, newName, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("已经有同名表格，请换一个名称。");
                Action save = delegate
                {
                    PwGroup result = null;
                    book.Change(() => result = book.SaveRecordTable(id == null ? null : book.RecordTableById(id), newName, fields));
                    Home(result.Uuid.ToHexString(), true);
                    Say("表格已保存");
                };
                if (id != null)
                {
                    var live = book.RecordTableById(id);
                    var removed = Book.Fields(live).Where(f => !fields.Any(n => n.Key == f.Key)).ToList();
                    int affected = live.Entries.Count(e => removed.Any(f => !e.Strings.GetSafe(f.Key).IsEmpty));
                    if (affected > 0)
                    {
                        Confirm("删除已填写的列？", "「" + string.Join("」、「", removed.Select(f => f.Name)) + "」在 " + affected + " 条记录中有内容。", "确认删除", save);
                        return;
                    }
                }
                save();
            }, HideModal);
            Dispatcher.BeginInvoke(new Action(() => name.Focus()), DispatcherPriority.Input);
        }

        void RecordForm(PwGroup group, PwEntry entry)
        {
            if (!FinishCell())
                return;
            string tableId = group.Uuid.ToHexString(), entryId = entry == null ? null : entry.Uuid.ToHexString();
            var p = Modal(entry == null ? "添加记录" : "编辑记录", group.Name);
            var values = new Dictionary<string, TextBox>();
            foreach (var f in Book.Fields(group))
            {
                var input = L.Input(entry == null ? "" : entry.Strings.ReadSafe(f.Key), "");
                input.AcceptsReturn = true;
                input.TextWrapping = TextWrapping.Wrap;
                input.VerticalContentAlignment = VerticalAlignment.Top;
                input.Padding = new Thickness(12, 8, 12, 8);
                input.MaxHeight = 104;
                values.Add(f.Key, input);
                p.Children.Add(L.Gap(L.Field(f.Name, input), 0, 0, 0, 12));
            }
            if (entry != null)
            {
                var remove = L.Button("删除记录", () => Confirm("删除这条记录？", "记录将从「" + group.Name + "」移除。", "删除记录", delegate
                {
                    book.Change(() => book.RecordTableById(tableId).Entries.Remove(LiveEntry(entryId)));
                    Home(tableId, true);
                    Say("记录已删除");
                }), "Danger", "bin");
                remove.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(L.Gap(remove, 0, 4, 0, 0));
            }
            Actions(p, "保存记录", delegate
            {
                book.Change(() => book.SaveRecord(book.RecordTableById(tableId), entryId == null ? null : LiveEntry(entryId), values.ToDictionary(k => k.Key, k => k.Value.Text)));
                Home(tableId, true);
                Say("记录已保存");
            }, HideModal);
            if (values.Count > 0)
                Dispatcher.BeginInvoke(new Action(() => values.Values.First().Focus()), DispatcherPriority.Input);
        }
    }
}
