using System;
using System.Collections.Generic;
using System.Linq;
using KeePassLib;

namespace AccountBook
{
    internal sealed class RecordField
    {
        public readonly string Key;
        public string Name;
        public RecordField(string key, string name)
        {
            Key = key;
            Name = name;
        }
        public static RecordField New(string name)
        {
            return new RecordField("AccountBook.Field." + Guid.NewGuid().ToString("N"), name);
        }
    }

    internal sealed partial class Book
    {
        const string Kind = "AccountBook.Kind", FieldOrder = "AccountBook.RecordColumns";
        public static bool IsRecordTable(PwGroup group)
        {
            return group != null && group.CustomData.Get(Kind) == "table";
        }
        public IEnumerable<PwGroup> RecordTables
        {
            get
            {
                return Data.RootGroup.Groups.Where(IsRecordTable);
            }
        }
        public PwGroup RecordTableById(string id)
        {
            return RecordTables.FirstOrDefault(g => g.Uuid.ToHexString() == id);
        }
        public static List<RecordField> Fields(PwGroup group)
        {
            if (!IsRecordTable(group))
                throw new ArgumentException("请选择一张自定义表格。");
            string order = group.CustomData.Get(FieldOrder) ?? "";
            return order.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(key => new RecordField(key, group.CustomData.Get(key) ?? "")).ToList();
        }
        public static void CheckRecordFields(IList<RecordField> fields)
        {
            if (fields.Count == 0)
                throw new ArgumentException("请至少添加一列，并为它起个名字。");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in fields)
            {
                f.Name = (f.Name ?? "").Trim();
                if (f.Name.Length == 0 || f.Name.Any(char.IsControl))
                    throw new ArgumentException("请为每一列填写单行列名。");
                if (!names.Add(f.Name))
                    throw new ArgumentException("列名「" + f.Name + "」重复了。");
                Guid id;
                const string prefix = "AccountBook.Field.";
                if (!f.Key.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(f.Key.Substring(prefix.Length), "N", out id) || !keys.Add(f.Key))
                    throw new ArgumentException("表格中的列标识无效。");
            }
        }
        public PwGroup SaveRecordTable(PwGroup group, string name, List<RecordField> fields)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0)
                throw new ArgumentException("请填写表格名称。");
            if (RecordTables.Any(t => t != group && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("已经有同名表格，请换一个名称。");
            CheckRecordFields(fields);
            if (group == null)
            {
                group = new PwGroup(true, true, name, PwIcon.Folder);
                group.CustomData.Set(Kind, "table");
                Data.RootGroup.AddGroup(group, true);
            }
            var removed = Fields(group).Select(f => f.Key).Except(fields.Select(f => f.Key)).ToArray();
            foreach (var entry in group.Entries)
            {
                if (!removed.Any(entry.Strings.Exists))
                    continue;
                entry.CreateBackup(Data);
                foreach (string key in removed)
                    entry.Strings.Remove(key);
                entry.Touch(true, false);
            }
            foreach (string key in removed)
                group.CustomData.Remove(key);
            group.Name = name;
            foreach (var f in fields)
                group.CustomData.Set(f.Key, f.Name);
            group.CustomData.Set(FieldOrder, string.Join("\n", fields.Select(f => f.Key)));
            group.Touch(true, false);
            return group;
        }
        public PwEntry SaveRecord(PwGroup table, PwEntry entry, IDictionary<string, string> values)
        {
            var keys = new HashSet<string>(Fields(table).Select(f => f.Key));
            if (values.Keys.Any(key => !keys.Contains(key)) || (entry != null && entry.ParentGroup != table))
                throw new InvalidOperationException("表格已发生变化，请重新打开记录。");
            if (entry == null)
            {
                entry = new PwEntry(true, true);
                table.AddEntry(entry, true);
            }
            else
                entry.CreateBackup(Data);
            foreach (var kv in values)
                Set(entry, kv.Key, kv.Value);
            entry.Touch(true, false);
            return entry;
        }
        public void ReorderRecordTable(PwGroup table, IEnumerable<string> ordered)
        {
            var keys = ordered.ToArray();
            var valid = new HashSet<string>(Fields(table).Select(f => f.Key));
            if (valid.Count != keys.Length || !valid.SetEquals(keys))
                throw new InvalidOperationException("列顺序无效。");
            table.CustomData.Set(FieldOrder, string.Join("\n", keys));
        }
        static string UniqueName(string name, IEnumerable<string> used)
        {
            var names = new HashSet<string>(used, StringComparer.OrdinalIgnoreCase);
            string result = name;
            for (int n = 2; names.Contains(result); n++)
                result = name + " (" + n + ")";
            return result;
        }
        public PwGroup ImportRecordCsv(PwGroup table, string name, string[] headers, List<Dictionary<string, string>> rows, out int added)
        {
            var fields = table == null ? new List<RecordField>() : Fields(table);
            var mapping = new Dictionary<string, string>();
            foreach (string header in headers)
            {
                var field = fields.FirstOrDefault(f => string.Equals(f.Name, header, StringComparison.OrdinalIgnoreCase));
                if (field == null)
                {
                    field = RecordField.New(header);
                    fields.Add(field);
                }
                mapping[header] = field.Key;
            }
            table = SaveRecordTable(table, table == null ? UniqueName(name, RecordTables.Select(t => t.Name)) : table.Name, fields);
            added = 0;
            foreach (var row in rows)
            {
                var values = row.ToDictionary(kv => mapping[kv.Key], kv => kv.Value);
                if (table.Entries.Any(e => fields.All(f => e.Strings.ReadSafe(f.Key) == V(values, f.Key))))
                    continue;
                SaveRecord(table, null, values);
                added++;
            }
            return table;
        }
        int ImportRecordTable(PwGroup source, HashSet<string> ids)
        {
            var incoming = Fields(source);
            CheckRecordFields(incoming);
            var target = RecordTableById(source.Uuid.ToHexString());
            var fresh = source.Entries.Where(e => !ids.Contains(e.Uuid.ToHexString())).ToList();
            if (target == null)
            {
                if (Data.RootGroup.FindGroup(source.Uuid, true) != null)
                    throw new InvalidOperationException("表格标识与已有群组冲突。");
                target = SaveRecordTable(null, UniqueName(source.Name, RecordTables.Select(t => t.Name)), incoming);
                target.Uuid = source.Uuid;
            }
            else if (fresh.Count > 0)
            {
                var current = Fields(target);
                var known = new HashSet<string>(current.Select(f => f.Key));
                foreach (var field in incoming.Where(f => !known.Contains(f.Key)))
                    current.Add(new RecordField(field.Key, UniqueName(field.Name, current.Select(f => f.Name))));
                SaveRecordTable(target, target.Name, current);
            }
            int added = 0;
            foreach (var entry in fresh)
            {
                if (!ids.Add(entry.Uuid.ToHexString()))
                    continue;
                target.AddEntry(entry.CloneDeep(), true);
                added++;
            }
            return added;
        }
    }
}
