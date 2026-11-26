using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Security;
using KeePassLib.Serialization;

namespace AccountBook
{
    internal sealed class BookRow
    {
        readonly Book owner;
        PwEntry entry;
        int revision;
        public BookRow(Book book, PwEntry row)
        {
            owner = book;
            entry = row;
            revision = owner.Revision;
        }
        public PwEntry Entry
        {
            get
            {
                if (revision != owner.Revision)
                {
                    entry = owner.Data.RootGroup.FindEntry(entry.Uuid, true);
                    revision = owner.Revision;
                }
                return entry;
            }
        }
        public PwGroup Group
        {
            get
            {
                return Entry.ParentGroup;
            }
        }
        public string Value(string key)
        {
            return Entry.Strings.ReadSafe(key);
        }
    }

    internal sealed partial class Book : IDisposable
    {
        public const string User = "UserName", Pass = "Password", Url = "URL", Note = "Notes";
        public static readonly string[] Basic = { User, Pass, Url, Note };
        static readonly string[] RequiredColumns = { User, Pass };
        static readonly string[] NewSiteColumns = { User, Pass, Url };
        const string Layout = "AccountBook.Columns", HomeUrl = "AccountBook.Home", Format = "AccountBook.Format";
        const string FoldersKey = "AccountBook.Folders", SiteFolderKey = "AccountBook.Folder", SortKey = "AccountBook.Sort";
        const string UseCountKey = "AccountBook.Uses", LastUseKey = "AccountBook.LastUse", PresetIconKey = "AccountBook.Icon";
        static readonly StringComparer ZhComparer = StringComparer.Create(new System.Globalization.CultureInfo("zh-CN"), true);
        readonly Dictionary<string, int> sessionUses = new Dictionary<string, int>();
        readonly Dictionary<string, long> sessionLastUse = new Dictionary<string, long>();
        public readonly string PathName;
        public PwDatabase Data
        {
            get; private set;
        }
        private FileStream lease;
        public int Revision
        {
            get; private set;
        }
        public bool IsOpen
        {
            get
            {
                return Data != null && Data.IsOpen;
            }
        }
        public bool Exists
        {
            get
            {
                return File.Exists(PathName);
            }
        }
        public string Previous
        {
            get
            {
                return Path.Combine(Path.GetDirectoryName(PathName), "上次保存.kdbx");
            }
        }
        public IEnumerable<PwGroup> Sites
        {
            get
            {
                return Data.RootGroup.Groups.Where(g => !IsRecordTable(g));
            }
        }
        public IEnumerable<BookRow> Accounts
        {
            get
            {
                return Sites.SelectMany(g => g.Entries).Select(e => new BookRow(this, e));
            }
        }
        public Book(string file)
        {
            PathName = Path.GetFullPath(file);
        }

        static CompositeKey Key(string password)
        {
            var k = new CompositeKey();
            k.AddUserKey(new KcpPassword(password));
            return k;
        }
        void Acquire()
        {
            if (lease != null)
                return;
            string dir = Path.GetDirectoryName(PathName);
            Directory.CreateDirectory(dir);
            try
            {
                lease = new FileStream(Path.Combine(dir, "账号本.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) { throw new InvalidOperationException("另一个窗口正在使用账号本。请回到那个窗口。"); }
        }
        public void Create(string password)
        {
            if (String.IsNullOrWhiteSpace(password))
                throw new ArgumentException("请输入打开密码。");
            Acquire();
            try
            {
                if (Exists)
                    throw new InvalidOperationException("账号本已经存在，请输入原来的打开密码。");
                Data = new PwDatabase();
                Data.New(IOConnectionInfo.FromPath(PathName), Key(password));
                Data.Name = "账号本";
                Data.RootGroup.Name = "我的网站";
                Data.CustomData.Set(Format, "1");
                Write();
            }
            catch { Dispose(); throw; }
        }
        public void Open(string password)
        {
            Acquire();
            try
            {
                Data = new PwDatabase();
                Data.Open(IOConnectionInfo.FromPath(PathName), Key(password), null);
            }
            catch { Dispose(); throw; }
        }
        public void Dispose()
        {
            if (Data != null)
            {
                Data.Close();
                Data = null;
            }
            if (lease != null)
            {
                lease.Dispose();
                lease = null;
            }
        }
        void Write()
        {
            string temp = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    new KdbxFile(Data).Save(f, null, KdbxFormat.Default, null);
                if (Exists)
                    File.Replace(temp, PathName, Previous);
                else
                    File.Move(temp, PathName);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public void Change(Action action)
        {
            var prior = Data.RootGroup.CloneDeep();
            try
            {
                action();
                Write();
            }
            catch { Data.RootGroup = prior; Revision++; throw; }
        }
        public void ChangePassword(string current, string next)
        {
            if (String.IsNullOrWhiteSpace(next))
                throw new ArgumentException("请输入新的打开密码。");
            var verify = new PwDatabase();
            try
            {
                verify.Open(IOConnectionInfo.FromPath(PathName), Key(current), null);
            }
            finally { verify.Close(); }
            var old = Data.MasterKey;
            var date = Data.MasterKeyChanged;
            try
            {
                Data.MasterKey = Key(next);
                Data.MasterKeyChanged = DateTime.UtcNow;
                Write();
            }
            catch { Data.MasterKey = old; Data.MasterKeyChanged = date; throw; }
        }
        public static string Label(string key)
        {
            switch (key)
            {
                case User:
                    return "账号";
                case Pass:
                    return "密码";
                case Url:
                    return "登录网址";
                case Note:
                    return "备注";
                default:
                    return key;
            }
        }
        public static string Web(string input)
        {
            input = (input ?? "").Trim();
            if (input.Length == 0)
                return "";
            Uri uri;
            if (!input.Contains("://"))
                input = "https://" + input;
            if (!Uri.TryCreate(input, UriKind.Absolute, out uri) ||
                (uri.Scheme != "https" && uri.Scheme != "http") || String.IsNullOrWhiteSpace(uri.Host) || !String.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException("请填写有效的网址，例如 accounts.google.com。");
            return input;
        }
        public static string Host(string url)
        {
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http") ? u.Host : "";
        }
        public static string GuessSite(string url)
        {
            string h = Host(url);
            if (h.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                h = h.Substring(4);
            if (h == "google.com" || h.EndsWith(".google.com"))
                return "Google";
            if (h == "github.com" || h.EndsWith(".github.com"))
                return "GitHub";
            return h;
        }
        public static string SiteUrl(PwGroup g)
        {
            if (g == null)
                return "";
            return g.CustomData.Get(HomeUrl) ?? g.Entries.Select(e => e.Strings.ReadSafe(Url)).FirstOrDefault(s => Host(s) != "") ?? "";
        }
        public PwGroup Find(string name)
        {
            return Sites.FirstOrDefault(g => String.Equals(g.Name, (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        }
        public PwGroup SiteById(string id)
        {
            return Sites.FirstOrDefault(g => g.Uuid.ToHexString() == id);
        }
        public static List<string> Columns(PwGroup group)
        {
            string raw = group == null ? null : group.CustomData.Get(Layout);
            // Version 1.0 showed all four fields when a populated site had no saved layout.
            if (raw == null)
                return (group != null && group.Entries.UCount > 0 ? Basic : NewSiteColumns).ToList();
            return raw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Concat(RequiredColumns).Distinct(StringComparer.Ordinal).ToList();
        }
        public static string NewColumnName(string key, IEnumerable<string> existing)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0 || key.IndexOfAny(new[] { '\n', '\r', '\t' }) >= 0)
                throw new ArgumentException("请填写单行列名。");
            var reserved = Basic.Concat(Basic.Select(Label)).Concat(new[] { PwDefs.TitleField, "网站", "操作" });
            if (reserved.Concat(existing).Contains(key, StringComparer.OrdinalIgnoreCase) || key.StartsWith("#", StringComparison.Ordinal))
                throw new ArgumentException("这个列名已存在，请换一个名称。");
            return key;
        }
        public static void AddColumn(PwGroup group, string key)
        {
            var keys = Columns(group);
            keys.Add(NewColumnName(key, keys));
            SetColumns(group, keys);
        }
        public static void SetColumns(PwGroup group, IEnumerable<string> keys)
        {
            group.CustomData.Set(Layout, String.Join("\n", keys));
        }
        public static void ToggleOptional(List<string> keys, string key, bool show)
        {
            if (key != Note && key != Url)
                throw new ArgumentException("这个字段是账号表的固定列。");
            if (!show)
                keys.Remove(key);
            else if (!keys.Contains(key))
                keys.Insert(keys.FindLastIndex(k => Basic.Contains(k)) + 1, key);
        }
        public static void UseNotes(PwGroup group, bool enabled)
        {
            var keys = Columns(group);
            ToggleOptional(keys, Note, enabled);
            SetColumns(group, keys);
        }
        public void ApplyColumns(PwGroup group, List<string> next)
        {
            var removed = Columns(group).Where(k => !Basic.Contains(k) && !next.Contains(k)).ToList();
            if (removed.Count > 0)
            {
                foreach (var entry in group.Entries)
                {
                    if (!removed.Any(entry.Strings.Exists))
                        continue;
                    if (removed.Any(k => !entry.Strings.GetSafe(k).IsEmpty))
                        entry.CreateBackup(Data);
                    foreach (string key in removed)
                        entry.Strings.Remove(key);
                    entry.Touch(true, false);
                }
            }
            SetColumns(group, next);
        }
        public PwGroup AddSite(string name, string url)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0)
                throw new ArgumentException("请填写网站名称。");
            if (Find(name) != null)
                throw new ArgumentException("这个网站已经在左侧列表中了。");
            var g = new PwGroup(true, true, name, PwIcon.Folder);
            g.CustomData.Set(HomeUrl, Web(url));
            SetColumns(g, NewSiteColumns);
            Data.RootGroup.AddGroup(g, true);
            return g;
        }
        public void EditSite(PwGroup g, string name, string url)
        {
            name = (name ?? "").Trim();
            var other = Find(name);
            if (name.Length == 0)
                throw new ArgumentException("请填写网站名称。");
            if (other != null && other != g)
                throw new ArgumentException("已有同名网站。");
            g.Name = name;
            g.CustomData.Set(HomeUrl, Web(url));
            g.Touch(true, false);
        }
        public static void Set(PwEntry e, string key, string value)
        {
            bool protectedValue = key == Pass || e.Strings.GetSafe(key).IsProtected;
            e.Strings.Set(key, new ProtectedString(protectedValue, value ?? ""));
        }
        public PwEntry SaveAccount(PwEntry old, string siteName, string url, string user, string pass, string note, IDictionary<string, string> extras)
        {
            url = Web(url);
            siteName = (siteName ?? "").Trim();
            user = (user ?? "").Trim();
            if (siteName.Length == 0)
                siteName = GuessSite(url);
            if (siteName.Length == 0)
                throw new ArgumentException("请填写网站名称或登录网址。");
            if (user.Length == 0)
                throw new ArgumentException("请填写账号，例如邮箱或用户名。");
            var g = Find(siteName) ?? AddSite(siteName, url);
            PwEntry e = old ?? new PwEntry(true, true);
            if (old != null)
            {
                e.CreateBackup(Data);
                if (e.ParentGroup != g)
                    e.ParentGroup.Entries.Remove(e);
            }
            if (e.ParentGroup != g)
                g.AddEntry(e, true);
            if (old == null || e.Strings.ReadSafe(PwDefs.TitleField) == e.Strings.ReadSafe(User))
                Set(e, PwDefs.TitleField, user);
            Set(e, User, user);
            Set(e, Pass, pass);
            Set(e, Url, url);
            // A hidden notes box supplies null. Keep its stored value until the user edits it.
            if (note != null)
                Set(e, Note, note);
            if (extras != null)
                foreach (var kv in extras)
                {
                    if (!Columns(g).Contains(kv.Key))
                        AddColumn(g, kv.Key);
                    Set(e, kv.Key, kv.Value);
                }
            e.Touch(true, false);
            return e;
        }
        public void SetCell(PwEntry e, string key, string value)
        {
            if (key == Url)
                value = Web(value);
            if (key == User)
            {
                value = (value ?? "").Trim();
                if (value.Length == 0)
                    throw new ArgumentException("账号不能为空。");
            }
            if (e.Strings.ReadSafe(key) == value)
                return;
            e.CreateBackup(Data);
            if (key == User && e.Strings.ReadSafe(PwDefs.TitleField) == e.Strings.ReadSafe(User))
                Set(e, PwDefs.TitleField, value);
            Set(e, key, value);
            e.Touch(true, false);
        }
        public void Backup(string dest)
        {
            if (String.Equals(Path.GetFullPath(dest), PathName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择另一个位置保存备份。");
            string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(PathName, tmp);
                if (File.Exists(dest))
                    File.Replace(tmp, dest, null);
                else
                    File.Move(tmp, dest);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        public static string Generated()
        {
            const string chars = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789!$%*+-_";
            var result = new StringBuilder();
            var bytes = new byte[32];
            int limit = 256 - 256 % chars.Length;
            using (var rng = RandomNumberGenerator.Create())
                while (result.Length < 24)
                {
                    rng.GetBytes(bytes);
                    foreach (byte b in bytes)
                    {
                        if (b < limit)
                            result.Append(chars[b % chars.Length]);
                        if (result.Length == 24)
                            break;
                    }
                }
            return result.ToString();
        }
        static string CsvKey(string header)
        {
            switch (header.Trim().ToLowerInvariant())
            {
                case "网站":
                case "网站名称":
                case "站点":
                case "group":
                case "site":
                case "website name":
                    return "#site";
                case "用户名":
                case "账号":
                case "邮箱":
                case "username":
                case "user name":
                case "login name":
                case "login":
                    return User;
                case "密码":
                case "password":
                    return Pass;
                case "网址":
                case "登录网址":
                case "url":
                case "website":
                case "web site":
                    return Url;
                case "备注":
                case "notes":
                case "note":
                case "comments":
                case "comment":
                    return Note;
                case "title":
                case "name":
                case "名称":
                case "标题":
                    return "#title";
                default:
                    return header.Trim();
            }
        }
        public List<Dictionary<string, string>> ReadCsv(string path)
        {
            string[] headers;
            return ReadCsvRows(path, true, out headers);
        }
        public static List<Dictionary<string, string>> ReadCsvRows(string path, bool accounts, out string[] keys)
        {
            var rows = new List<Dictionary<string, string>>();
            using (var p = new TextFieldParser(path, Encoding.UTF8, true))
            {
                p.SetDelimiters(",");
                p.HasFieldsEnclosedInQuotes = true;
                p.TrimWhiteSpace = false;
                if (p.EndOfData)
                    throw new ArgumentException("这个表格是空的。");
                keys = p.ReadFields().Select(h => accounts ? CsvKey(h) : h.Trim()).ToArray();
                if (keys.Any(k => k == "" || k.Any(char.IsControl)) || keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != keys.Length)
                    throw new ArgumentException("请给第一行的每一列填上不同的单行名称。");
                if (accounts && !keys.Contains(User))
                    throw new ArgumentException("第一行需要一个「账号」或 username 列。");
                while (!p.EndOfData)
                {
                    var values = p.ReadFields();
                    if (values.All(String.IsNullOrWhiteSpace))
                        continue;
                    if (values.Length != keys.Length)
                        throw new ArgumentException("第 " + (rows.Count + 2) + " 行与表头的列数不同。");
                    var d = new Dictionary<string, string>();
                    for (int i = 0; i < keys.Length; i++)
                        d[keys[i]] = values[i];
                    if (accounts && String.IsNullOrWhiteSpace(d[User]))
                        throw new ArgumentException("第 " + (rows.Count + 2) + " 行没有账号。");
                    rows.Add(d);
                }
            }
            return rows;
        }
        static string V(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }
        public int AddCsv(List<Dictionary<string, string>> rows)
        {
            int added = 0;
            var created = new HashSet<PwGroup>();
            foreach (var d in rows)
            {
                string url = Web(V(d, Url)), site = V(d, "#site");
                if (String.IsNullOrWhiteSpace(site))
                    site = GuessSite(url);
                if (String.IsNullOrWhiteSpace(site))
                    site = V(d, "#title");
                if (String.IsNullOrWhiteSpace(site))
                    site = "其他网站";
                var g = Find(site);
                if (g == null)
                {
                    g = AddSite(site, url);
                    created.Add(g);
                }
                if (created.Contains(g) && V(d, Note).Length > 0)
                    UseNotes(g, true);
                var extras = d.Where(kv => !Basic.Contains(kv.Key) && kv.Key != "#site" && kv.Key != "#title").ToDictionary(kv => kv.Key, kv => kv.Value);
                if (g.Entries.Any(e => e.Strings.ReadSafe(User) == V(d, User).Trim() && e.Strings.ReadSafe(Pass) == V(d, Pass) &&
                    e.Strings.ReadSafe(Url) == url && e.Strings.ReadSafe(Note) == V(d, Note) && extras.All(kv => e.Strings.ReadSafe(kv.Key) == kv.Value)))
                    continue;
                foreach (var k in extras.Keys)
                    if (!Columns(g).Contains(k))
                        AddColumn(g, k);
                var entry = SaveAccount(null, g.Name, url, V(d, User), V(d, Pass), V(d, Note), extras);
                if (V(d, "#title") != "")
                    Set(entry, PwDefs.TitleField, V(d, "#title"));
                added++;
            }
            return added;
        }
        public int ImportFile(string path, string password)
        {
            if (String.Equals(Path.GetFullPath(path), PathName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("这是当前使用的账号本。请选择另一份文件。");
            var source = new PwDatabase();
            try
            {
                source.Open(IOConnectionInfo.FromPath(path), Key(password), null);
                bool native = source.CustomData.Get(Format) == "1";
                int added = 0;
                var ids = new HashSet<string>(Data.RootGroup.GetEntries(true).Select(e => e.Uuid.ToHexString()));
                var created = new HashSet<PwGroup>();
                Change(delegate
                {
                    foreach (var src in new[] { source.RootGroup }.Concat(source.RootGroup.GetGroups(true)))
                    {
                        if (InGroup(src, source.RecycleBinUuid) || InGroup(src, source.EntryTemplatesGroup))
                            continue;
                        if (IsRecordTable(src))
                        {
                            added += ImportRecordTable(src, ids);
                            continue;
                        }
                        PwGroup mapped = null;
                        if (native && src != source.RootGroup)
                        {
                            mapped = Find(src.Name);
                            if (mapped == null)
                            {
                                mapped = AddSite(src.Name, SiteUrl(src));
                                SetColumns(mapped, Columns(src));
                                CopySiteMetadata(source, src, mapped);
                            }
                            else if (src.Entries.Any(e => !ids.Contains(e.Uuid.ToHexString())))
                                SetColumns(mapped, Columns(mapped).Concat(Columns(src).Where(k => !Basic.Contains(k))).Distinct());
                        }
                        foreach (var entry in src.Entries)
                        {
                            if (!ids.Add(entry.Uuid.ToHexString()))
                                continue;
                            var url = entry.Strings.ReadSafe(Url);
                            string site = src.Name;
                            if (src == source.RootGroup || GenericGroups.Contains(site))
                            {
                                string guess = GuessSite(url);
                                if (guess != "" || src == source.RootGroup)
                                    site = guess;
                            }
                            if (String.IsNullOrWhiteSpace(site))
                                site = "其他网站";
                            var to = mapped ?? Find(site);
                            if (to == null)
                            {
                                to = AddSite(site, Host(url) == "" ? "" : url);
                                created.Add(to);
                            }
                            if (created.Contains(to) && !entry.Strings.GetSafe(Note).IsEmpty)
                                UseNotes(to, true);
                            to.AddEntry(entry.CloneDeep(), true);
                            if (!native)
                                foreach (var kv in entry.Strings)
                                    if (!PwDefs.IsStandardField(kv.Key) && !kv.Value.IsProtected && !Columns(to).Contains(kv.Key) && !kv.Key.Contains("\n"))
                                        SetColumns(to, Columns(to).Concat(new[] { kv.Key }));
                            added++;
                        }
                    }
                });
                return added;
            }
            finally { source.Close(); }
        }
        static bool InGroup(PwGroup g, PwUuid id)
        {
            if (id == null || id.IsZero)
                return false;
            for (; g != null; g = g.ParentGroup)
                if (g.Uuid.Equals(id))
                    return true;
            return false;
        }
        static readonly HashSet<string> GenericGroups = new HashSet<string>(new[] { "General", "Internet", "eMail", "Network", "Windows", "Homebanking", "常规", "互联网", "电子邮件", "网络", "窗口", "网上银行" }, StringComparer.OrdinalIgnoreCase);
    }
}
