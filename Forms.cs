using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using KeePassLib;

namespace AccountBook
{
    using L = Look;
    internal sealed partial class MainWindow
    {
        void FirstAccount(PwGroup site)
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(-14, -8, -14, -14) };
            var page = new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 8, 18, 20) };
            var host = new Grid();
            host.Children.Add(page);
            scroll.SizeChanged += delegate
            {
                page.Width = Math.Min(820, Math.Max(460, scroll.ActualWidth - 34));
            };
            scroll.Content = host;
            main.Children.Add(scroll);

            var title = L.Cols(-1, 0, 0);
            if (site == null)
            {
                var hero = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var emblem = L.Box("#EBF4FF", 16, "#D6E9FF");
                emblem.Width = 52;
                emblem.Height = 52;
                emblem.Child = L.Icon("book", 22, L.Blue);
                hero.Children.Add(L.Gap(emblem, 0, 0, 15, 0));
                var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                heroText.Children.Add(L.Text("添加第一个账号", 28, L.Ink, true));
                heroText.Children.Add(L.Gap(L.Text("填好下面几项，就能把同一网站的账号整齐收纳在一起。", 13.5, L.Quiet), 0, 4, 0, 0));
                hero.Children.Add(heroText);
                L.At(title, hero);
            }
            else
            {
                var hero = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var iconBtn = new Button
                {
                    Style = (Style)Application.Current.FindResource("Plain"),
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 15, 0),
                    ToolTip = "单击更换或联网获取网站图标",
                    Content = L.SiteIcon(book, site, 54)
                };
                AutomationProperties.SetName(iconBtn, "更换网站图标");
                iconBtn.Click += delegate { IconForm(site); };
                hero.Children.Add(iconBtn);
                var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                heroText.Children.Add(L.Text(site.Name, 28, L.Ink, true));
                heroText.Children.Add(L.Gap(L.Text("在这里添加 " + site.Name + " 的第一个账号。", 13.5, L.Quiet), 0, 4, 0, 0));
                hero.Children.Add(heroText);
                L.At(title, hero);
            }
            page.Children.Add(title);

            if (site == null)
            {
                var trustLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 14, 0, 20) };
                trustLine.Children.Add(L.Icon("shield", 13.5, L.Success));
                trustLine.Children.Add(L.Gap(L.Text("账号和密码加密保存在本机。手动获取网站图标时会联网。", 12.5, L.Quiet), 6, 0, 0, 0));
                page.Children.Add(trustLine);
            }
            else
            {
                page.Children.Add(new Border { Height = 20 });
            }

            var form = new StackPanel { Margin = new Thickness(28, 26, 28, 24) };
            var card = L.ElevatedCard(form, 18, 26, 6, 0.052);
            page.Children.Add(card);
            var fields = AccountFields(form, null, site, true);
            if (site != null)
            {
                string id = site.Uuid.ToHexString();
                var colBtn = L.Button("增删列", () => ColumnForm(book.SiteById(id), g => fields.SelectSite(g, true)), "Plain", "columns");
                colBtn.VerticalAlignment = VerticalAlignment.Center;
                L.At(title, colBtn, 0, 1);
                var editBtn = L.Button("编辑网站", () => SiteForm(book.SiteById(id)), "Plain", "edit");
                editBtn.VerticalAlignment = VerticalAlignment.Center;
                L.At(title, editBtn, 0, 2);
            }
            status = L.Text("", 12, L.Quiet);
            page.Children.Add(L.Gap(status, 2, 12, 0, 8));
        }

        void OpenAccount(PwEntry entry)
        {
            if (!FinishCell())
                return;
            var site = entry == null ? (query.Length == 0 ? ActiveSite : null) : entry.ParentGroup;
            var panel = Modal(entry == null ? "添加账号" : "编辑账号", entry == null ? "信息将加密保存在本机账号本中。" : "修改后会自动保留上一版本，方便随时恢复。", 564);
            AccountFields(panel, entry, site, false);
        }

        sealed class SecretField
        {
            public readonly PasswordBox Hidden = new PasswordBox();
            public readonly TextBox Visible = L.Input("", "输入或点击右侧生成");
            public readonly Grid Row = L.Cols(-1, 6, 0, 6, 0);
            public readonly StackPanel Container = new StackPanel();
            readonly Action<string> updateStrength;

            public string Value
            {
                get
                {
                    return Visible.Visibility == Visibility.Visible ? Visible.Text : Hidden.Password;
                }
            }

            public SecretField(string val)
            {
                Hidden.Password = val ?? "";
                AutomationProperties.SetName(Hidden, "密码");
                Visible.Visibility = Visibility.Collapsed;
                AutomationProperties.SetName(Visible, "密码明文");
                L.At(Row, Hidden);
                L.At(Row, Visible);

                Button toggle = null;
                toggle = L.Button("显示", delegate
                {
                    bool show = Visible.Visibility != Visibility.Visible;
                    if (show)
                    {
                        Visible.Text = Hidden.Password;
                        Hidden.Clear();
                    }
                    else
                    {
                        Hidden.Password = Visible.Text;
                        Visible.Clear();
                    }
                    Visible.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    Hidden.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(L.Gap(L.Icon(show ? "eyeoff" : "eye", 14, L.InkSecondary), 0, 0, 5, 0));
                    sp.Children.Add(L.Text(show ? "隐藏" : "显示", 12.5, L.InkSecondary, true));
                    toggle.Content = sp;
                    AutomationProperties.SetName(toggle, show ? "隐藏密码" : "显示密码");
                }, "ButtonBase", "eye");
                toggle.MinHeight = 40;
                toggle.Padding = new Thickness(10, 6, 10, 6);
                toggle.ToolTip = "切换显示或隐藏密码";
                L.At(Row, toggle, 0, 2);

                var generate = L.Button("生成", delegate
                {
                    string s = Book.Generated();
                    if (Visible.Visibility == Visibility.Visible)
                        Visible.Text = s;
                    else
                        Hidden.Password = s;
                }, "ButtonBase", "sparkle");
                generate.ToolTip = "生成 24 位高强度随机密码";
                generate.MinHeight = 40;
                generate.Padding = new Thickness(10, 6, 10, 6);
                L.At(Row, generate, 0, 4);

                Container.Children.Add(Row);
                var meter = L.StrengthMeter(out updateStrength);
                Container.Children.Add(meter);
                Hidden.PasswordChanged += delegate { if (Hidden.Visibility == Visibility.Visible) updateStrength(Hidden.Password); };
                Visible.TextChanged += delegate { if (Visible.Visibility == Visibility.Visible) updateStrength(Visible.Text); };
                if (!string.IsNullOrEmpty(val))
                    updateStrength(val);
            }
        }

        static void Pair(Panel form, FrameworkElement a, FrameworkElement b, bool wide)
        {
            if (!wide)
            {
                form.Children.Add(L.Gap(a, 0, 0, 0, 14));
                form.Children.Add(L.Gap(b, 0, 0, 0, 14));
                return;
            }
            var g = L.Cols(-1, 20, -1);
            L.At(g, a);
            L.At(g, b, 0, 2);
            form.Children.Add(L.Gap(g, 0, 0, 0, 18));
        }

        AccountOptions AccountFields(Panel form, PwEntry entry, PwGroup site, bool wide)
        {
            string oldId = entry == null ? null : entry.Uuid.ToHexString();
            var name = L.Input(site == null ? "" : site.Name, "例如 Google、163邮箱");
            var url = L.Input(entry == null ? Book.SiteUrl(site) : entry.Strings.ReadSafe(Book.Url), "例如 accounts.google.com");
            var user = L.Input(entry == null ? "" : entry.Strings.ReadSafe(Book.User), "邮箱或用户名");
            var secret = new SecretField(entry == null ? "" : entry.Strings.ReadSafe(Book.Pass));
            var options = new AccountOptions(entry, site);
            string suggested = Book.SiteUrl(site);
            Action syncSite = delegate
            {
                var existing = book.Find(name.Text);
                if (String.IsNullOrWhiteSpace(name.Text))
                {
                    try
                    {
                        existing = book.Find(Book.GuessSite(Book.Web(url.Text)));
                    }
                    catch (ArgumentException) { /* An incomplete URL can be edited until Save. */ }
                }
                options.SelectSite(existing);
                if (existing != null && entry == null && (url.Text == "" || url.Text == suggested))
                {
                    suggested = Book.SiteUrl(existing);
                    if (url.Text != suggested)
                        url.Text = suggested;
                }
            };
            name.TextChanged += delegate { syncSite(); };
            url.TextChanged += delegate { if (String.IsNullOrWhiteSpace(name.Text)) syncSite(); };

            Pair(form, L.Field("网站名称", name), L.Field("登录网址", url), true);
            Pair(form, L.Field("账号", user), L.Field("密码", secret.Container), wide);
            form.Children.Add(options);

            if (entry != null)
            {
                var editLinks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                var del = L.Button("删除账号", () => DeleteAccount(oldId), "Danger", "bin");
                editLinks.Children.Add(del);
                if (entry.History.UCount > 0)
                    editLinks.Children.Add(L.Gap(L.Button("恢复上次修改", () => UndoAccount(oldId), "Plain", "restore"), 6, 0, 0, 0));
                form.Children.Add(editLinks);
            }

            Actions(form, "保存账号", delegate
            {
                PwEntry saved = null;
                var values = options.ReadValues();
                book.Change(delegate
                {
                    saved = book.SaveAccount(oldId == null ? null : LiveEntry(oldId), name.Text, url.Text, user.Text, secret.Value, options.NoteValue, values);
                    Book.UseNotes(saved.ParentGroup, options.UseNotes);
                    book.RecordUse(saved.ParentGroup);
                });
                AfterChange(saved.ParentGroup.Uuid.ToHexString(), "账号已保存");
            }, wide ? (Action)null : HideModal);
            if (!wide)
                Dispatcher.BeginInvoke(new Action(() => { if (site == null) name.Focus(); else user.Focus(); }), DispatcherPriority.Input);
            return options;
        }

        PwEntry LiveEntry(string id)
        {
            var row = book.Data.RootGroup.FindEntry(new PwUuid(KeePassLib.Utility.MemUtil.HexStringToByteArray(id)), true);
            if (row == null)
                throw new InvalidOperationException("这条记录已经删除。");
            return row;
        }

        void FolderForm(string oldName, PwGroup moveSite = null)
        {
            if (!FinishCell()) return;
            bool rename = !string.IsNullOrEmpty(oldName);
            string moveSiteId = moveSite == null ? null : moveSite.Uuid.ToHexString();
            var p = Modal(rename ? "重命名文件夹" : "新建文件夹",
                moveSite != null ? "创建文件夹后，将自动把「" + moveSite.Name + "」移入其中。"
                : rename ? "文件夹内的网站将自动归入新名称下。"
                : "用单层级文件夹整理常用网站，例如「工作」「邮箱」「开发」。");
            var name = L.Input(oldName ?? "", "例如 工作、邮箱、个人生活");
            p.Children.Add(L.Field("文件夹名称", name));
            Actions(p, rename ? "保存名称" : (moveSite != null ? "创建并移入" : "创建文件夹"), delegate
            {
                string next = name.Text.Trim();
                book.Change(delegate
                {
                    if (rename)
                        book.RenameFolder(oldName, next);
                    else
                    {
                        book.AddFolder(next);
                        if (moveSiteId != null)
                            Book.SetSiteFolder(book.SiteById(moveSiteId), next);
                    }
                });
                collapsedFolders.Remove(next);
                HideModal();
                Navigation();
                ContentArea();
                Say(rename ? "文件夹已重命名" : (moveSiteId != null ? "已创建并移入「" + next + "」" : "文件夹已创建"));
            }, HideModal);
            Dispatcher.BeginInvoke(new Action(() => { name.Focus(); name.SelectAll(); }), DispatcherPriority.Input);
        }

        void IconForm(PwGroup site)
        {
            if (site == null || !FinishCell()) return;
            string id = site.Uuid.ToHexString();
            string host = Book.Host(Book.SiteUrl(site));

            // Track pending draft state inside modal
            byte[] pendingPng = book.GetSiteIconPng(site);
            string existingPreset = Book.SitePresetIcon(site);
            string selectedPreset = null, selectedColor = "blue";
            bool resetToSmart = false;
            if (!string.IsNullOrEmpty(existingPreset) && existingPreset.Contains(":"))
            {
                var parts = existingPreset.Split(':');
                selectedPreset = parts[0];
                selectedColor = parts[1];
                pendingPng = null;
            }

            var p = Modal("设置网站图标", "支持一键获取网站官方图标、上传本地图片，或选择苹果风内置图标。", 536);

            // Live Preview & Fetch/Upload Bar
            var previewWell = L.Box("#F5F5F7", 14, "#E8E8ED");
            previewWell.Padding = new Thickness(16, 14, 16, 14);
            var prevGrid = L.Cols(62, -1);
            var previewSlot = new Grid { Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            L.At(prevGrid, previewSlot, 0, 0);

            var prevRight = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            prevRight.Children.Add(L.Text(site.Name, 16, L.Ink, true));
            var statusLbl = L.Text(host.Length > 0 ? host : "未设置默认登录网址", 12, L.Quiet);
            prevRight.Children.Add(L.Gap(statusLbl, 0, 2, 0, 9));

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
            Button fetchBtn = null;
            Action refreshPreview = null;

            fetchBtn = L.Button("联网获取官方图标", async delegate
            {
                string url = Book.SiteUrl(book.SiteById(id));
                if (string.IsNullOrWhiteSpace(url))
                {
                    statusLbl.Text = "请先在「编辑网站」中填写登录网址后再获取。";
                    statusLbl.Foreground = L.B(L.Danger);
                    return;
                }
                fetchBtn.IsEnabled = false;
                statusLbl.Text = "正在从 " + Book.Host(url) + " 获取官方图标…";
                statusLbl.Foreground = L.B(L.Blue);
                try
                {
                    byte[] png = await SiteIcons.FetchFaviconAsync(url);
                    pendingPng = png;
                    selectedPreset = null;
                    resetToSmart = false;
                    refreshPreview();
                    statusLbl.Text = "已获取网站官方图标，点击「保存图标」生效";
                    statusLbl.Foreground = L.B(L.Success);
                }
                catch (Exception ex)
                {
                    statusLbl.Text = ex.Message;
                    statusLbl.Foreground = L.B(L.Danger);
                }
                finally { fetchBtn.IsEnabled = true; }
            }, "ButtonBase", "web");
            fetchBtn.MinHeight = 33;
            fetchBtn.Padding = new Thickness(11, 5, 11, 5);
            fetchBtn.ToolTip = "仅在您点击时联网抓取一次，随后离线加密保存";
            btnRow.Children.Add(fetchBtn);

            var uploadBtn = L.Button("本地图片", delegate
            {
                var d = new OpenFileDialog { Title = "选择网站图标图片", Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.ico;*.bmp)|*.png;*.jpg;*.jpeg;*.ico;*.bmp" };
                if (d.ShowDialog(this) != true) return;
                try
                {
                    pendingPng = SiteIcons.NormalizeToPng(File.ReadAllBytes(d.FileName));
                    selectedPreset = null;
                    resetToSmart = false;
                    refreshPreview();
                    statusLbl.Text = "已载入本地图片，点击「保存图标」生效";
                    statusLbl.Foreground = L.B(L.Success);
                }
                catch (Exception ex)
                {
                    statusLbl.Text = "图片读取失败：" + ex.Message;
                    statusLbl.Foreground = L.B(L.Danger);
                }
            }, "ButtonBase", "image");
            uploadBtn.MinHeight = 33;
            uploadBtn.Padding = new Thickness(11, 5, 11, 5);
            uploadBtn.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(uploadBtn);

            prevRight.Children.Add(btnRow);
            L.At(prevGrid, prevRight, 0, 1);
            previewWell.Child = prevGrid;
            p.Children.Add(previewWell);

            // Color Swatches
            p.Children.Add(L.Gap(L.Text("内置图标配色", 12.5, L.InkSecondary, true), 1, 16, 0, 8));
            var colorRow = new StackPanel { Orientation = Orientation.Horizontal };
            var colorRings = new Dictionary<string, Border>();
            p.Children.Add(colorRow);

            // Built-in Vector Presets Grid (8 x 2)
            p.Children.Add(L.Gap(L.Text("选择苹果风图标", 12.5, L.InkSecondary, true), 1, 14, 0, 8));
            var presetGrid = new UniformGrid { Columns = 8, Rows = 2 };
            p.Children.Add(presetGrid);

            Action rebuildPresets = null;
            refreshPreview = delegate
            {
                previewSlot.Children.Clear();
                if (pendingPng != null)
                {
                    var bmp = SiteIcons.DecodeBitmap(pendingPng);
                    if (bmp != null)
                    {
                        var tile = L.Box("#FFFFFF", 15, "#E2E2E8");
                        tile.Width = tile.Height = 56;
                        var img = new Image { Source = bmp, Width = 40, Height = 40, Stretch = Stretch.Uniform };
                        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                        tile.Child = img;
                        previewSlot.Children.Add(tile);
                        return;
                    }
                }
                if (!resetToSmart && selectedPreset != null)
                {
                    var pr = SiteIcons.Presets.First(x => x.Key == selectedPreset);
                    var co = SiteIcons.Colors.First(x => x.Key == selectedColor);
                    previewSlot.Children.Add(SiteIcons.VectorTile(co.Top, co.Bottom, pr.Glyph, 56, false));
                    return;
                }
                previewSlot.Children.Add(SiteIcons.RenderSmart(site.Name, Book.SiteUrl(site), 56));
            };

            rebuildPresets = delegate
            {
                presetGrid.Children.Clear();
                var co = SiteIcons.Colors.First(x => x.Key == selectedColor);
                foreach (var kv in colorRings)
                    kv.Value.BorderBrush = kv.Key == selectedColor ? L.B(L.Blue) : Brushes.Transparent;

                foreach (var pr in SiteIcons.Presets)
                {
                    var option = pr;
                    bool isPicked = !resetToSmart && pendingPng == null && selectedPreset == option.Key;
                    var itemBtn = new Button
                    {
                        Style = (Style)Application.Current.FindResource("Plain"),
                        Padding = new Thickness(3),
                        Margin = new Thickness(2),
                        MinHeight = 46,
                        ToolTip = option.Label
                    };
                    var ring = new Border
                    {
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(2.5),
                        BorderThickness = new Thickness(2),
                        BorderBrush = isPicked ? L.B(L.Blue) : Brushes.Transparent,
                        Child = SiteIcons.VectorTile(co.Top, co.Bottom, option.Glyph, 36, false)
                    };
                    itemBtn.Content = ring;
                    itemBtn.Click += delegate
                    {
                        selectedPreset = option.Key;
                        pendingPng = null;
                        resetToSmart = false;
                        statusLbl.Text = "已选择内置图标「" + option.Label + "」";
                        statusLbl.Foreground = L.B(L.Quiet);
                        rebuildPresets();
                        refreshPreview();
                    };
                    presetGrid.Children.Add(itemBtn);
                }
            };

            foreach (var c in SiteIcons.Colors)
            {
                var colOpt = c;
                var swatchBtn = new Button
                {
                    Style = (Style)Application.Current.FindResource("Plain"),
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 8, 0),
                    Width = 30,
                    Height = 30,
                    MinHeight = 30
                };
                var outer = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    BorderThickness = new Thickness(2),
                    BorderBrush = colOpt.Key == selectedColor ? L.B(L.Blue) : Brushes.Transparent,
                    Padding = new Thickness(2)
                };
                outer.Child = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = L.Grad(colOpt.Top, colOpt.Bottom)
                };
                colorRings[colOpt.Key] = outer;
                swatchBtn.Content = outer;
                swatchBtn.Click += delegate
                {
                    selectedColor = colOpt.Key;
                    if (selectedPreset == null && pendingPng == null)
                        selectedPreset = SiteIcons.Presets[0].Key;
                    pendingPng = null;
                    resetToSmart = false;
                    rebuildPresets();
                    refreshPreview();
                };
                colorRow.Children.Add(swatchBtn);
            }

            rebuildPresets();
            refreshPreview();

            var resetBtn = L.Button("恢复智能自动匹配", delegate
            {
                pendingPng = null;
                selectedPreset = null;
                resetToSmart = true;
                statusLbl.Text = "已恢复智能品牌/分类自动图标";
                statusLbl.Foreground = L.B(L.Quiet);
                rebuildPresets();
                refreshPreview();
            }, "Plain", "refresh");
            resetBtn.HorizontalAlignment = HorizontalAlignment.Left;
            resetBtn.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(resetBtn);

            Actions(p, "保存图标", delegate
            {
                book.Change(delegate
                {
                    var live = book.SiteById(id);
                    if (resetToSmart || (pendingPng == null && selectedPreset == null))
                        book.ClearSiteIcon(live);
                    else if (pendingPng != null)
                        book.SetSiteIconPng(live, pendingPng);
                    else
                        book.SetSitePresetIcon(live, selectedPreset, selectedColor);
                });
                AfterChange(id, "网站图标已更新");
            }, HideModal);
        }

        void SiteForm(PwGroup site, string defaultFolder = null)
        {
            if (!FinishCell())
                return;
            string id = site == null ? null : site.Uuid.ToHexString();
            var p = Modal(site == null ? "添加网站" : "编辑网站", site == null ? "按网站分组整理你的多个账号。" : "修改网站名称、默认网址、文件夹分类或图标。");

            if (site != null)
            {
                var iconBar = L.Box("#F5F5F7", 12, "#E8E8ED");
                iconBar.Padding = new Thickness(12, 10, 12, 10);
                iconBar.Margin = new Thickness(0, 0, 0, 14);
                var ig = L.Cols(46, -1, 0);
                L.At(ig, L.SiteIcon(book, site, 40), 0, 0);
                var itext = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0) };
                itext.Children.Add(L.Text("网站图标", 13.5, L.Ink, true));
                itext.Children.Add(L.Gap(L.Text("支持联网获取官方图标、本地图片或内置图标", 11.5, L.Quiet), 0, 2, 0, 0));
                L.At(ig, itext, 0, 1);
                var changeIconBtn = L.Button("更换图标", () => IconForm(book.SiteById(id)), "ButtonBase", "image");
                changeIconBtn.MinHeight = 32;
                changeIconBtn.Padding = new Thickness(10, 4, 10, 4);
                L.At(ig, changeIconBtn, 0, 2);
                iconBar.Child = ig;
                p.Children.Add(iconBar);
            }

            var name = L.Input(site == null ? "" : site.Name, "例如 Google、163邮箱");
            p.Children.Add(L.Field("网站名称", name));
            var url = L.Input(Book.SiteUrl(site), "例如 accounts.google.com");
            p.Children.Add(L.Gap(L.Field("默认登录网址（选填）", url), 0, 14, 0, 0));

            // Single-Level Folder Picker
            var folderBox = new ComboBox();
            var folderOptions = new List<string> { "未分组" };
            folderOptions.AddRange(book.Folders);
            string initialFolder = site == null ? (defaultFolder ?? "") : Book.SiteFolder(site);
            if (initialFolder.Length > 0 && !folderOptions.Contains(initialFolder, StringComparer.OrdinalIgnoreCase))
                folderOptions.Add(initialFolder);
            foreach (var f in folderOptions)
                folderBox.Items.Add(f);
            int selIdx = initialFolder.Length == 0 ? 0 : folderOptions.FindIndex(f => String.Equals(f, initialFolder, StringComparison.OrdinalIgnoreCase));
            folderBox.SelectedIndex = selIdx >= 0 ? selIdx : 0;
            p.Children.Add(L.Gap(L.Field("所属文件夹", folderBox), 0, 14, 0, 0));

            var toggleCard = L.Box("#F5F5F7", 12, "#E8E8ED");
            toggleCard.Padding = new Thickness(14, 9, 14, 9);
            toggleCard.Margin = new Thickness(0, 14, 0, 0);
            var useNotes = Choice("使用备注", Book.Columns(site).Contains(Book.Note));
            toggleCard.Child = useNotes;
            p.Children.Add(toggleCard);

            if (site != null)
            {
                var del = L.Button("删除网站", () => Confirm("删除「" + site.Name + "」？", "这个网站下的 " + site.Entries.UCount + " 个账号也会一起删除，且无法撤销。", "删除网站", delegate
                {
                    book.Change(() => book.Data.RootGroup.Groups.Remove(book.SiteById(id)));
                    AfterChange(null, "网站已删除");
                }), "Danger", "bin");
                del.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(L.Gap(del, 0, 12, 0, 0));
            }
            Actions(p, site == null ? "添加网站" : "保存网站", delegate
            {
                PwGroup result = null;
                string pickedFolder = folderBox.SelectedIndex <= 0 ? "" : (string)folderBox.SelectedItem;
                book.Change(delegate
                {
                    if (id == null)
                        result = book.AddSite(name.Text, url.Text);
                    else
                    {
                        result = book.SiteById(id);
                        book.EditSite(result, name.Text, url.Text);
                    }
                    Book.UseNotes(result, useNotes.IsChecked == true);
                    if (pickedFolder.Length > 0 && !book.Folders.Contains(pickedFolder, StringComparer.OrdinalIgnoreCase))
                        book.AddFolder(pickedFolder);
                    Book.SetSiteFolder(result, pickedFolder);
                });
                if (pickedFolder.Length > 0)
                    collapsedFolders.Remove(pickedFolder);
                AfterChange(result.Uuid.ToHexString(), "网站已保存");
            }, HideModal);
            Dispatcher.BeginInvoke(new Action(() => name.Focus()), DispatcherPriority.Input);
        }

        void Confirm(string title, string explanation, string label, Action action)
        {
            var p = Modal(title, explanation);
            Actions(p, label, action, HideModal);
        }

        void DeleteAccount(string id)
        {
            var e = LiveEntry(id);
            string site = e.ParentGroup.Uuid.ToHexString();
            Confirm("删除这个账号？", e.ParentGroup.Name + " · " + e.Strings.ReadSafe(Book.User), "删除账号", delegate
            {
                book.Change(delegate
                {
                    var live = LiveEntry(id);
                    live.ParentGroup.Entries.Remove(live);
                });
                AfterChange(site, "账号已删除");
            });
        }

        void UndoAccount(string id)
        {
            Confirm("恢复上次修改？", "这条账号记录会恢复为上一次修改前的内容。", "恢复", delegate
            {
                var e = LiveEntry(id);
                book.Change(delegate
                {
                    e.RestoreFromBackup(e.History.UCount - 1, book.Data);
                    e.Touch(true, false);
                });
                AfterChange(e.ParentGroup.Uuid.ToHexString(), "已恢复上次修改");
            });
        }

        void More()
        {
            if (!FinishCell())
                return;
            var p = Modal("更多", "管理本机加密库备份、数据导入与安全设置。");
            MenuRow(p, "备份账号本", "把所有网站、账号、文件夹、图标和自定义表格一起加密备份。", "backup", Backup);
            MenuRow(p, "导入密码文件", "读取旧版 KeePass (KDBX) 文件或账号本备份。", "import", ImportBook);
            MenuRow(p, "导入 CSV 表格", otherMode ? "按表头的列名导入自定义记录。" : "从浏览器或表格批量添加账号。", "columns", ImportCsv);
            MenuRow(p, "修改打开密码", "更换这台电脑上账号本的主密码。", "key", ChangeKey);
        }

        static void MenuRow(Panel p, string title, string description, string icon, Action action)
        {
            var btn = L.Button(title, action, "CardButton");
            btn.Padding = new Thickness(12, 11, 14, 11);
            btn.Margin = new Thickness(0, 0, 0, 9);

            var g = L.Cols(40, -1, 16);
            var iconTile = L.Box("#EBF4FF", 11);
            iconTile.Width = 38;
            iconTile.Height = 38;
            iconTile.HorizontalAlignment = HorizontalAlignment.Left;
            iconTile.Child = L.Icon(icon, 18, L.Blue);
            L.At(g, iconTile, 0, 0);

            var w = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) };
            w.Children.Add(L.Text(title, 14.5, L.Ink, true));
            var desc = L.Text(description, 12, L.Quiet);
            desc.TextWrapping = TextWrapping.Wrap;
            w.Children.Add(L.Gap(desc, 0, 2.5, 0, 0));
            L.At(g, w, 0, 1);

            L.At(g, L.Icon("chevron", 15, L.Faint), 0, 2);
            btn.Content = g;
            p.Children.Add(btn);
        }

        void Backup()
        {
            var d = new SaveFileDialog { Title = "备份账号本", Filter = "账号本备份 (*.kdbx)|*.kdbx", DefaultExt = ".kdbx", FileName = "账号本备份-" + DateTime.Now.ToString("yyyyMMdd-HHmm") };
            if (d.ShowDialog(this) != true)
                return;
            try
            {
                book.Backup(d.FileName);
                HideModal();
                Say("备份已保存");
            }
            catch (Exception ex) { Notice("备份未完成", Message(ex)); }
        }

        void Notice(string title, string info)
        {
            var p = Modal(title, info);
            Actions(p, "知道了", HideModal);
        }

        void ImportBook()
        {
            var d = new OpenFileDialog { Title = "选择旧版密码文件或备份", Filter = "密码文件 (*.kdbx)|*.kdbx" };
            if (d.ShowDialog(this) != true)
                return;
            string path = d.FileName;
            var p = Modal("导入密码文件", "输入「" + Path.GetFileName(path) + "」原来的打开密码。导入会保留原文件和当前账号。");
            var input = new PasswordBox();
            p.Children.Add(L.Field("原文件的密码", input));
            Actions(p, "导入", delegate
            {
                int n = book.ImportFile(path, input.Password);
                Home(null, otherMode);
                Say("已导入 " + n + " 条记录");
            }, HideModal);
            Dispatcher.BeginInvoke(new Action(() => input.Focus()), DispatcherPriority.Input);
        }

        void ImportCsv()
        {
            var d = new OpenFileDialog { Title = "选择 CSV 表格", Filter = "CSV 表格 (*.csv)|*.csv" };
            if (d.ShowDialog(this) != true)
                return;
            try
            {
                if (otherMode)
                {
                    string[] headers;
                    var records = Book.ReadCsvRows(d.FileName, false, out headers);
                    var group = ActiveRecordTable;
                    string name = group == null ? Path.GetFileNameWithoutExtension(d.FileName) : group.Name;
                    Confirm("导入自定义记录？", "表格「" + name + "」将按表头导入 " + records.Count + " 行内容，相同记录会跳过。", "导入记录", delegate
                    {
                        int count = 0;
                        book.Change(() => group = book.ImportRecordCsv(group == null ? null : book.RecordTableById(group.Uuid.ToHexString()), name, headers, records, out count));
                        Home(group.Uuid.ToHexString(), true);
                        Say("已新增 " + count + " 条记录");
                    });
                    return;
                }
                var rows = book.ReadCsv(d.FileName);
                Confirm("导入这张表格？", "读取到 " + rows.Count + " 行。会按网站分组，相同记录会跳过。", "导入账号", delegate
                {
                    int n = 0;
                    book.Change(() => n = book.AddCsv(rows));
                    AfterChange(null, "新增 " + n + " 个账号，跳过 " + (rows.Count - n) + " 行");
                });
            }
            catch (Exception ex) { Notice("表格未导入", ex is Microsoft.VisualBasic.FileIO.MalformedLineException ? "表格的引号或分隔符有误，请检查后重试。" : Message(ex)); }
        }

        void ChangeKey()
        {
            var p = Modal("修改打开密码", "更改后，下次解锁账号本请使用新的打开密码。");
            var old = new PasswordBox();
            var next = new PasswordBox();
            var again = new PasswordBox();
            p.Children.Add(L.Field("现在的密码", old));
            p.Children.Add(L.Gap(L.Field("新的密码", next), 0, 14, 0, 0));
            Action<string> updateMeter;
            var meter = L.StrengthMeter(out updateMeter);
            p.Children.Add(meter);
            next.PasswordChanged += delegate { updateMeter(next.Password); };
            p.Children.Add(L.Gap(L.Field("再输入一次新密码", again), 0, 14, 0, 0));
            Actions(p, "保存新密码", delegate
            {
                if (next.Password != again.Password)
                    throw new ArgumentException("两次输入的新密码不同。");
                book.ChangePassword(old.Password, next.Password);
                HideModal();
                Say("打开密码已更换");
            }, HideModal);
            Dispatcher.BeginInvoke(new Action(() => old.Focus()), DispatcherPriority.Input);
        }
    }
}
