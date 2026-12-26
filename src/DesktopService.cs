using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GlassDesk
{
    public class DesktopService : IDisposable
    {
        private readonly AppConfig _config;
        private readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private readonly DispatcherTimer _debounceTimer;

        public List<DesktopItem> Items { get; private set; }
        public event Action ItemsUpdated;

        public DesktopService(AppConfig config)
        {
            _config = config;
            Items = new List<DesktopItem>();

            _debounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            _debounceTimer.Tick += (s, e) =>
            {
                _debounceTimer.Stop();
                Refresh();
            };

            SetupWatchers();
        }

        private void SetupWatchers()
        {
            TryAddWatcher(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            TryAddWatcher(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        }

        private void TryAddWatcher(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                var watcher = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };

                FileSystemEventHandler onChange = (s, e) => ScheduleRefresh();
                RenamedEventHandler onRename = (s, e) => ScheduleRefresh();

                watcher.Created += onChange;
                watcher.Deleted += onChange;
                watcher.Changed += onChange;
                watcher.Renamed += onRename;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch { }
        }

        private void ScheduleRefresh()
        {
            Application app = Application.Current;
            if (app == null) return;
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                _debounceTimer.Stop();
                _debounceTimer.Start();
            }), DispatcherPriority.Background);
        }

        public void Refresh()
        {
            var list = new List<DesktopItem>();
            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

            ScanDirectory(userDesktop, false, list);
            if (!string.Equals(userDesktop, publicDesktop, StringComparison.OrdinalIgnoreCase))
            {
                ScanDirectory(publicDesktop, true, list);
            }

            // Prune stale icon cache entries if cache grows large
            if (_iconCache.Count > 256)
            {
                var activePaths = new HashSet<string>(list.Select(i => i.FullPath), StringComparer.OrdinalIgnoreCase);
                var stale = _iconCache.Keys.Where(k => !activePaths.Contains(k)).ToList();
                foreach (var k in stale) _iconCache.Remove(k);
            }

            Items = list;
            if (ItemsUpdated != null)
            {
                ItemsUpdated();
            }
        }

        private void ScanDirectory(string dir, bool isPublic, List<DesktopItem> output)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

            try
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    try
                    {
                        string fileName = Path.GetFileName(entry);
                        if (string.IsNullOrEmpty(fileName)) continue;
                        if (string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                        FileAttributes attrs = File.GetAttributes(entry);
                        if ((attrs & FileAttributes.Hidden) != 0 || (attrs & FileAttributes.System) != 0)
                            continue;

                        bool isDir = (attrs & FileAttributes.Directory) != 0;
                        string ext = isDir ? string.Empty : Path.GetExtension(entry).ToLowerInvariant();
                        string displayName = isDir
                            ? fileName
                            : (ext == ".lnk" || ext == ".url" || ext == ".appref-ms"
                                ? Path.GetFileNameWithoutExtension(fileName)
                                : fileName);

                        var item = new DesktopItem
                        {
                            FullPath = entry,
                            DisplayName = displayName,
                            Extension = ext,
                            IsDirectory = isDir,
                            IsPublicDesktop = isPublic,
                            LastWriteTime = isDir ? Directory.GetLastWriteTime(entry) : File.GetLastWriteTime(entry),
                            CategoryId = ResolveCategoryId(entry, ext, isDir),
                            Icon = GetCachedIcon(entry)
                        };

                        output.Add(item);
                    }
                    catch { }
                }
            }
            catch { }
        }

        public string ResolveCategoryId(string fullPath, string ext, bool isDir)
        {
            string overrideId;
            if (_config.ManualItemCategories != null &&
                _config.ManualItemCategories.TryGetValue(fullPath, out overrideId))
            {
                if (_config.Categories.Any(c => c.Id == overrideId))
                    return overrideId;
            }

            if (isDir)
            {
                var dirCat = _config.Categories.FirstOrDefault(c => c.MatchDirectories);
                if (dirCat != null) return dirCat.Id;
            }

            foreach (var cat in _config.Categories)
            {
                if (cat.IsFallback) continue;
                if (cat.Extensions != null && cat.Extensions.Any(e => string.Equals(e, ext, StringComparison.OrdinalIgnoreCase)))
                {
                    return cat.Id;
                }
            }

            var fallback = _config.Categories.FirstOrDefault(c => c.IsFallback) ?? _config.Categories.FirstOrDefault();
            return fallback != null ? fallback.Id : "others";
        }

        public ImageSource GetCachedIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource cached;
            if (_iconCache.TryGetValue(path, out cached))
                return cached;

            ImageSource extracted = NativeMethods.ExtractHighResIcon(path, preferJumbo: false);
            if (extracted != null)
            {
                _iconCache[path] = extracted;
            }
            return extracted;
        }

        public List<DesktopItem> GetItemsForCategory(CategoryConfig cat)
        {
            var matched = Items.Where(i => string.Equals(i.CategoryId, cat.Id, StringComparison.OrdinalIgnoreCase)).ToList();

            if (string.Equals(cat.SortMode, "Recent", StringComparison.OrdinalIgnoreCase))
            {
                return matched
                    .OrderByDescending(i => i.LastWriteTime)
                    .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }

            if (string.Equals(cat.SortMode, "Name", StringComparison.OrdinalIgnoreCase))
            {
                return matched
                    .OrderBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }

            // Manual order: respect cat.ItemOrder first, then alphabetically for newly discovered items
            var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (cat.ItemOrder != null)
            {
                for (int i = 0; i < cat.ItemOrder.Count; i++)
                {
                    if (!string.IsNullOrEmpty(cat.ItemOrder[i]) && !orderIndex.ContainsKey(cat.ItemOrder[i]))
                        orderIndex[cat.ItemOrder[i]] = i;
                }
            }

            return matched
                .OrderBy(i => orderIndex.ContainsKey(i.FullPath) ? 0 : 1)
                .ThenBy(i => orderIndex.ContainsKey(i.FullPath) ? orderIndex[i.FullPath] : int.MaxValue)
                .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public void MoveItemToCategory(string fullPath, string targetCategoryId, string insertBeforePath = null)
        {
            if (string.IsNullOrEmpty(fullPath) || string.IsNullOrEmpty(targetCategoryId)) return;

            var targetCat = _config.Categories.FirstOrDefault(c => string.Equals(c.Id, targetCategoryId, StringComparison.OrdinalIgnoreCase));
            if (targetCat == null) return;

            // Remove from old category's manual order if moving across categories
            foreach (var c in _config.Categories)
            {
                if (c.ItemOrder != null && !string.Equals(c.Id, targetCategoryId, StringComparison.OrdinalIgnoreCase))
                {
                    c.ItemOrder.RemoveAll(p => string.Equals(p, fullPath, StringComparison.OrdinalIgnoreCase));
                }
            }

            _config.ManualItemCategories[fullPath] = targetCategoryId;
            foreach (var item in Items)
            {
                if (string.Equals(item.FullPath, fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    item.CategoryId = targetCategoryId;
                }
            }

            // Build clean current order list for target category and insert at desired slot
            var currentItems = GetItemsForCategory(targetCat).Select(x => x.FullPath).ToList();
            currentItems.RemoveAll(p => string.Equals(p, fullPath, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrEmpty(insertBeforePath))
            {
                int idx = currentItems.FindIndex(p => string.Equals(p, insertBeforePath, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                    currentItems.Insert(idx, fullPath);
                else
                    currentItems.Add(fullPath);
            }
            else
            {
                currentItems.Add(fullPath);
            }

            targetCat.ItemOrder = currentItems;
            targetCat.SortMode = "Manual";
            targetCat.SortByRecent = false;

            ConfigStore.Save(_config);
            if (ItemsUpdated != null) ItemsUpdated();
        }

        public void ReorderItemInCategory(CategoryConfig cat, string fullPath, int delta)
        {
            if (cat == null || string.IsNullOrEmpty(fullPath)) return;
            var current = GetItemsForCategory(cat).Select(x => x.FullPath).ToList();
            int idx = current.FindIndex(p => string.Equals(p, fullPath, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return;

            int newIdx = delta == int.MinValue ? 0 : Math.Max(0, Math.Min(current.Count - 1, idx + delta));
            if (newIdx == idx) return;

            current.RemoveAt(idx);
            current.Insert(newIdx, fullPath);
            cat.ItemOrder = current;
            cat.SortMode = "Manual";
            cat.SortByRecent = false;

            ConfigStore.Save(_config);
            if (ItemsUpdated != null) ItemsUpdated();
        }

        public static void LaunchItem(string path, string arguments = null)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = path,
                    Arguments = arguments ?? string.Empty,
                    UseShellExecute = true
                };
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    psi.WorkingDirectory = dir;
                }
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开项目：\n" + ex.Message, "GlassDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static void RevealInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "GlassDesk";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(RunValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch { }
        }

        public void Dispose()
        {
            _debounceTimer.Stop();
            foreach (var w in _watchers)
            {
                try
                {
                    w.EnableRaisingEvents = false;
                    w.Dispose();
                }
                catch { }
            }
            _watchers.Clear();
        }
    }
}
