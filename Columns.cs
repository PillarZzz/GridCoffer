using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KeePassLib;

namespace AccountBook
{
    using L = Look;

    internal sealed partial class MainWindow
    {
        static CheckBox Choice(string label, bool enabled)
        {
            var box = new CheckBox
            {
                Content = label,
                IsChecked = enabled,
                FontSize = 13.5,
                Foreground = L.B(L.Ink),
                VerticalContentAlignment = VerticalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(4, 2, 0, 2)
            };
            AutomationProperties.SetName(box, label);
            return box;
        }

        // All edits here belong to the account form until Save. Adding a field never rebuilds the form.
        sealed class AccountOptions : StackPanel
        {
            readonly PwEntry original;
            readonly CheckBox notes;
            readonly TextBox note;
            readonly StackPanel savedFields = new StackPanel(), newFields = new StackPanel();
            readonly Dictionary<string, TextBox> inputs = new Dictionary<string, TextBox>();
            readonly Dictionary<string, Dictionary<string, string>> valuesBySite = new Dictionary<string, Dictionary<string, string>>();
            readonly List<NewField> drafts = new List<NewField>();
            string siteId;
            bool choseNotes;

            sealed class NewField
            {
                public TextBox Name, Value;
            }

            public AccountOptions(PwEntry entry, PwGroup site)
            {
                original = entry;
                var strip = L.Box("#F5F5F7", 12, "#E8E8ED");
                strip.Padding = new Thickness(14, 7, 10, 7);
                strip.Margin = new Thickness(0, 2, 0, 0);
                var toolbar = L.Cols(-1, 0);
                notes = Choice("使用备注", false);
                notes.ToolTip = "这个网站共用备注列。收起时会保留已填写的内容。";
                notes.Click += delegate { choseNotes = true; };
                L.At(toolbar, notes);
                var addColBtn = L.Button("加一列", AddDraft, "SoftPill", "plus");
                addColBtn.MinHeight = 30;
                addColBtn.Padding = new Thickness(11, 4, 12, 4);
                L.At(toolbar, addColBtn, 0, 1);
                strip.Child = toolbar;
                Children.Add(strip);

                note = L.Input(entry == null ? "" : entry.Strings.ReadSafe(Book.Note), "例如 工作号、个人号");
                note.AcceptsReturn = true;
                note.TextWrapping = TextWrapping.Wrap;
                note.VerticalContentAlignment = VerticalAlignment.Top;
                note.Padding = new Thickness(12, 8, 12, 8);
                note.Height = 58;
                var noteField = L.Gap(L.Field("备注", note), 0, 12, 0, 0);
                noteField.Visibility = Visibility.Collapsed;
                notes.Checked += delegate { noteField.Visibility = Visibility.Visible; };
                notes.Unchecked += delegate { noteField.Visibility = Visibility.Collapsed; };
                Children.Add(noteField);
                Children.Add(savedFields);
                Children.Add(newFields);
                SelectSite(site);
            }

            public bool UseNotes { get { return notes.IsChecked == true; } }
            public string NoteValue
            {
                get
                {
                    string prior = original == null ? "" : original.Strings.ReadSafe(Book.Note);
                    return UseNotes || note.Text != prior ? note.Text : null;
                }
            }

            public void SelectSite(PwGroup site, bool refresh = false)
            {
                string nextId = site == null ? "" : site.Uuid.ToHexString();
                if (refresh && siteId != nextId) return;
                if (!refresh && siteId == nextId) return;
                if (siteId != null)
                    valuesBySite[siteId] = inputs.ToDictionary(pair => pair.Key, pair => pair.Value.Text);
                siteId = nextId;
                var keys = Book.Columns(site);
                if (!choseNotes || refresh) notes.IsChecked = keys.Contains(Book.Note);
                inputs.Clear();
                savedFields.Children.Clear();
                Dictionary<string, string> values;
                valuesBySite.TryGetValue(siteId, out values);
                foreach (string key in keys.Where(k => !Book.Basic.Contains(k)))
                {
                    string value;
                    if (values == null || !values.TryGetValue(key, out value))
                        value = original == null ? "" : original.Strings.ReadSafe(key);
                    var input = L.Input(value, "");
                    inputs.Add(key, input);
                    savedFields.Children.Add(L.Gap(L.Field(key, input), 0, 13, 0, 0));
                }
            }

            void AddDraft()
            {
                var draft = new NewField { Name = L.Input("", "例如 恢复邮箱"), Value = L.Input("", "可以稍后填写") };
                var card = L.Box("#FAFAFC", 12, "#E6E6EC");
                card.Padding = new Thickness(14, 12, 10, 12);
                card.Margin = new Thickness(0, 12, 0, 0);

                var line = L.Cols(-1, 14, -1.35, 0);
                L.At(line, L.Field("列名", draft.Name));
                L.At(line, L.Field("内容（选填）", draft.Value), 0, 2);
                var remove = L.Button("移除", delegate
                {
                    drafts.Remove(draft);
                    newFields.Children.Remove(card);
                }, "Danger");
                remove.VerticalAlignment = VerticalAlignment.Bottom;
                remove.MinHeight = 40;
                remove.Padding = new Thickness(10, 6, 10, 6);
                L.At(line, L.Gap(remove, 8, 0, 0, 0), 0, 3);

                card.Child = line;
                drafts.Add(draft);
                newFields.Children.Add(card);
                draft.Name.Focus();
                draft.Name.BringIntoView();
            }

            public Dictionary<string, string> ReadValues()
            {
                var values = inputs.ToDictionary(pair => pair.Key, pair => pair.Value.Text);
                foreach (var draft in drafts)
                {
                    if (String.IsNullOrWhiteSpace(draft.Name.Text) && draft.Value.Text.Length == 0) continue;
                    string key = Book.NewColumnName(draft.Name.Text, values.Keys);
                    values.Add(key, draft.Value.Text);
                }
                return values;
            }
        }

        void ColumnForm(PwGroup site, Action<PwGroup> refresh = null)
        {
            if (!FinishCell()) return;
            string id = site.Uuid.ToHexString();
            var original = Book.Columns(site);
            var draft = new List<string>(original);
            var p = Modal("增删列", "这些列设置仅应用于「" + site.Name + "」。");

            // Inset Grouped Apple Toggle Section
            var stdCard = L.Box("#F5F5F7", 12, "#E8E8ED");
            stdCard.Padding = new Thickness(16, 12, 16, 12);
            var stdStack = new StackPanel();
            stdStack.Children.Add(L.Gap(L.Text("基础列显示", 12, L.Quiet, true), 0, 0, 0, 9));
            var options = new StackPanel { Orientation = Orientation.Horizontal };
            var url = Choice("显示登录网址", draft.Contains(Book.Url));
            var note = Choice("使用备注", draft.Contains(Book.Note));
            options.Children.Add(url);
            options.Children.Add(L.Gap(note, 28, 0, 0, 0));
            stdStack.Children.Add(options);
            stdCard.Child = stdStack;
            p.Children.Add(stdCard);

            // Custom Columns Section
            p.Children.Add(L.Gap(L.Text("自定义列", 13.5, L.Ink, true), 1, 20, 0, 8));
            var list = new StackPanel();
            var emptyCustom = L.Text("暂无自定义列，可在下方输入名称后添加。", 12.5, L.Faint);
            emptyCustom.Margin = new Thickness(2, 2, 0, 8);
            p.Children.Add(list);
            p.Children.Add(emptyCustom);

            Action syncEmpty = delegate
            {
                emptyCustom.Visibility = list.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            };

            Action<string> showCustom = delegate (string field)
            {
                var rowCard = L.Box("#FFFFFF", 11, "#E5E5EA");
                rowCard.Padding = new Thickness(13, 6, 6, 6);
                rowCard.Margin = new Thickness(0, 0, 0, 7);
                var row = L.Cols(24, -1, 0);
                L.At(row, L.Icon("columns", 14.5, L.Blue), 0, 0);
                L.At(row, L.Gap(L.Text(field, 13.5, L.Ink, true), 4, 0, 8, 0), 0, 1);
                var remove = L.Button("删除", delegate
                {
                    draft.Remove(field);
                    list.Children.Remove(rowCard);
                    syncEmpty();
                }, "Danger", "bin");
                remove.MinHeight = 30;
                remove.Padding = new Thickness(9, 4, 9, 4);
                AutomationProperties.SetName(remove, "删除列 " + field);
                L.At(row, remove, 0, 2);
                rowCard.Child = row;
                list.Children.Add(rowCard);
                syncEmpty();
            };

            foreach (string field in draft.Where(k => !Book.Basic.Contains(k)))
                showCustom(field);
            syncEmpty();

            var name = L.Input("", "输入新列名，例如恢复邮箱");
            AutomationProperties.SetName(name, "新列名");
            var addLine = L.Cols(-1, 8, 0);
            L.At(addLine, name);
            var error = L.Text("", 12, L.Danger);
            error.Visibility = Visibility.Collapsed;
            Action append = delegate
            {
                var key = Book.NewColumnName(name.Text, draft);
                draft.Add(key);
                showCustom(key);
                name.Clear();
                error.Text = "";
                error.Margin = new Thickness(0);
                error.Visibility = Visibility.Collapsed;
            };
            var addBtn = L.Button("添加", delegate
            {
                try { append(); } catch (ArgumentException ex) { error.Text = ex.Message; error.Margin = new Thickness(2, 6, 0, 0); error.Visibility = Visibility.Visible; }
            }, "ButtonBase", "plus");
            addBtn.MinHeight = 40;
            L.At(addLine, addBtn, 0, 2);
            p.Children.Add(L.Gap(addLine, 0, 6, 0, 0));
            p.Children.Add(error);

            Action apply = delegate
            {
                var live = book.SiteById(id);
                book.Change(() => book.ApplyColumns(live, draft));
                if (refresh != null) { HideModal(); refresh(live); Say("列设置已保存"); }
                else AfterChange(id, "列设置已保存");
            };
            Actions(p, "保存设置", delegate
            {
                if (!String.IsNullOrWhiteSpace(name.Text)) append();
                Book.ToggleOptional(draft, Book.Url, url.IsChecked == true);
                Book.ToggleOptional(draft, Book.Note, note.IsChecked == true);
                var removed = original.Where(k => !Book.Basic.Contains(k) && !draft.Contains(k)).ToArray();
                var live = book.SiteById(id);
                int affected = live.Entries.Count(e => removed.Any(k => !e.Strings.GetSafe(k).IsEmpty));
                if (affected > 0)
                    Confirm("删除已填写的列？", "「" + String.Join("」、「", removed) + "」在 " + affected +
                        " 个账号里有内容。确认后，这些内容会从当前记录中删除。", "确认删除", apply);
                else apply();
            }, HideModal);
        }
    }
}
