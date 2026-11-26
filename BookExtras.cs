using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KeePassLib;

namespace AccountBook
{
    internal sealed partial class Book
    {
        bool pendingUseStats;
        public bool HasPendingUseStats { get { return pendingUseStats; } }

        // --- Sorting: "frequent" (default) vs "alpha" (A-Z / Chinese Pinyin) ---
        public bool SortByAlpha
        {
            get { return IsOpen && Data.CustomData.Get(SortKey) == "alpha"; }
        }

        public void SetSortByAlpha(bool alpha)
        {
            Data.CustomData.Set(SortKey, alpha ? "alpha" : "frequent");
        }

        public int SiteUseCount(PwGroup g)
        {
            if (g == null) return 0;
            int stored = 0;
            int.TryParse(g.CustomData.Get(UseCountKey) ?? "0", out stored);
            int extra;
            return sessionUses.TryGetValue(g.Uuid.ToHexString(), out extra) ? Math.Max(stored, extra) : stored;
        }

        public long SiteLastUse(PwGroup g)
        {
            if (g == null) return 0;
            long stored = 0;
            long.TryParse(g.CustomData.Get(LastUseKey) ?? "0", out stored);
            long extra;
            return sessionLastUse.TryGetValue(g.Uuid.ToHexString(), out extra) ? Math.Max(stored, extra) : stored;
        }

        // In-memory zero-latency usage tracking; flushed automatically on next Change() or Lock/Close.
        public void RecordUse(PwGroup g)
        {
            if (g == null || !IsOpen) return;
            string id = g.Uuid.ToHexString();
            int next = SiteUseCount(g) + 1;
            long now = DateTime.UtcNow.Ticks;
            sessionUses[id] = next;
            sessionLastUse[id] = now;
            g.CustomData.Set(UseCountKey, next.ToString());
            g.CustomData.Set(LastUseKey, now.ToString());
            pendingUseStats = true;
        }

        public void FlushUseStats()
        {
            if (!pendingUseStats || !IsOpen) return;
            try
            {
                Write();
                pendingUseStats = false;
            }
            catch { /* Non-fatal if locked or read-only */ }
        }

        public List<PwGroup> SortedSites(IEnumerable<PwGroup> source = null)
        {
            var items = (source ?? Sites).ToList();
            if (SortByAlpha)
                return items.OrderBy(g => g.Name, ZhComparer).ToList();
            return items.Select((g, idx) => new { Group = g, Uses = SiteUseCount(g), Last = SiteLastUse(g), Index = idx })
                .OrderByDescending(x => x.Uses)
                .ThenByDescending(x => x.Last)
                .ThenBy(x => x.Index)
                .Select(x => x.Group)
                .ToList();
        }

        // --- Single-Level Folder Management (Zero KDBX Nesting Risk) ---
        public List<string> Folders
        {
            get
            {
                if (!IsOpen) return new List<string>();
                string raw = Data.CustomData.Get(FoldersKey) ?? "";
                var list = raw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var g in Sites)
                {
                    string f = SiteFolder(g);
                    if (f.Length > 0 && !list.Contains(f, StringComparer.OrdinalIgnoreCase))
                        list.Add(f);
                }
                return list;
            }
        }

        void SaveFolders(IEnumerable<string> folders)
        {
            Data.CustomData.Set(FoldersKey, String.Join("\n", folders.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)));
        }

        public static string SiteFolder(PwGroup g)
        {
            return g == null ? "" : (g.CustomData.Get(SiteFolderKey) ?? "").Trim();
        }

        public static void SetSiteFolder(PwGroup g, string folder)
        {
            if (g == null) return;
            folder = (folder ?? "").Trim();
            if (folder.Length == 0) g.CustomData.Remove(SiteFolderKey);
            else g.CustomData.Set(SiteFolderKey, folder);
            g.Touch(true, false);
        }

        public void AddFolder(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.IndexOfAny(new[] { '\n', '\r', '\t' }) >= 0)
                throw new ArgumentException("请填写单行文件夹名称。");
            var list = Folders;
            if (list.Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("已有同名文件夹，请换一个名称。");
            list.Add(name);
            SaveFolders(list);
        }

        public void RenameFolder(string oldName, string newName)
        {
            newName = (newName ?? "").Trim();
            if (newName.Length == 0 || newName.IndexOfAny(new[] { '\n', '\r', '\t' }) >= 0)
                throw new ArgumentException("请填写单行文件夹名称。");
            var list = Folders;
            if (!String.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) && list.Contains(newName, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("已有同名文件夹，请换一个名称。");
            int idx = list.FindIndex(f => String.Equals(f, oldName, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) list[idx] = newName;
            else list.Add(newName);
            SaveFolders(list);
            foreach (var g in Sites)
                if (String.Equals(SiteFolder(g), oldName, StringComparison.OrdinalIgnoreCase))
                    SetSiteFolder(g, newName);
        }

        public void DeleteFolder(string name)
        {
            var list = Folders.Where(f => !String.Equals(f, name, StringComparison.OrdinalIgnoreCase)).ToList();
            SaveFolders(list);
            foreach (var g in Sites)
                if (String.Equals(SiteFolder(g), name, StringComparison.OrdinalIgnoreCase))
                    SetSiteFolder(g, "");
        }

        // --- Encrypted KDBX Custom & Preset Site Icons ---
        public static string SitePresetIcon(PwGroup g)
        {
            return g == null ? "" : (g.CustomData.Get(PresetIconKey) ?? "").Trim();
        }

        public byte[] GetSiteIconPng(PwGroup g)
        {
            if (g == null || !IsOpen || g.CustomIconUuid == null || g.CustomIconUuid.IsZero) return null;
            var icon = Data.CustomIcons.FirstOrDefault(i => i.Uuid.Equals(g.CustomIconUuid));
            return icon == null ? null : icon.ImageDataPng;
        }

        public void SetSiteIconPng(PwGroup g, byte[] png)
        {
            if (g == null) return;
            RemoveUnusedIcon(g);
            var uuid = new PwUuid(true);
            var icon = new PwCustomIcon(uuid, png) { Name = g.Name, LastModificationTime = DateTime.UtcNow };
            Data.CustomIcons.Add(icon);
            g.CustomIconUuid = uuid;
            g.CustomData.Remove(PresetIconKey);
            g.Touch(true, false);
            SiteIcons.InvalidateCache(uuid.ToHexString());
        }

        public void SetSitePresetIcon(PwGroup g, string presetKey, string colorKey)
        {
            if (g == null) return;
            RemoveUnusedIcon(g);
            g.CustomIconUuid = PwUuid.Zero;
            g.CustomData.Set(PresetIconKey, presetKey + ":" + colorKey);
            g.Touch(true, false);
        }

        public void ClearSiteIcon(PwGroup g)
        {
            if (g == null) return;
            RemoveUnusedIcon(g);
            g.CustomIconUuid = PwUuid.Zero;
            g.CustomData.Remove(PresetIconKey);
            g.Touch(true, false);
        }

        void RemoveUnusedIcon(PwGroup g)
        {
            if (g.CustomIconUuid == null || g.CustomIconUuid.IsZero) return;
            var old = g.CustomIconUuid;
            bool shared = Data.RootGroup.GetGroups(true).Any(other => other != g && old.Equals(other.CustomIconUuid));
            if (!shared)
            {
                Data.CustomIcons.RemoveAll(i => i.Uuid.Equals(old));
                SiteIcons.InvalidateCache(old.ToHexString());
            }
        }

        void CopySiteMetadata(PwDatabase source, PwGroup src, PwGroup mapped)
        {
            string srcFolder = SiteFolder(src);
            if (srcFolder.Length > 0)
            {
                if (!Folders.Contains(srcFolder, StringComparer.OrdinalIgnoreCase))
                    AddFolder(srcFolder);
                SetSiteFolder(mapped, srcFolder);
            }
            string srcPreset = SitePresetIcon(src);
            if (srcPreset.Length > 0)
                mapped.CustomData.Set(PresetIconKey, srcPreset);
            if (src.CustomIconUuid != null && !src.CustomIconUuid.IsZero)
            {
                var srcIcon = source.CustomIcons.FirstOrDefault(ci => ci.Uuid.Equals(src.CustomIconUuid));
                if (srcIcon != null && srcIcon.ImageDataPng != null)
                    SetSiteIconPng(mapped, srcIcon.ImageDataPng);
            }
        }
    }
}
