using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    public class DesktopItem
    {
        public string FullPath { get; set; }
        public string DisplayName { get; set; }
        public string Extension { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsPublicDesktop { get; set; }
        public string CategoryId { get; set; }
        public string TargetPath { get; set; }
        public DateTime LastWriteTime { get; set; }
        public ImageSource Icon { get; set; }
    }

    public class CategoryConfig
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Glyph { get; set; }
        public string AccentHex { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool IsCollapsed { get; set; }
        public bool IsVisible { get; set; }
        public bool IsLocked { get; set; }
        public bool DrawerMode { get; set; }
        public bool SortByRecent { get; set; }
        public string SortMode { get; set; }
        public List<string> ItemOrder { get; set; }
        public List<string> Extensions { get; set; }
        public bool MatchDirectories { get; set; }
        public bool IsFallback { get; set; }

        public CategoryConfig()
        {
            Extensions = new List<string>();
            ItemOrder = new List<string>();
            IsVisible = true;
            DrawerMode = true;
            SortMode = "Manual";
            Width = 266;
            Height = 154;
        }
    }

    public class AppConfig
    {
        public int ConfigVersion { get; set; }
        public bool IsDarkTheme { get; set; }
        public bool HideNativeDesktopIcons { get; set; }
        public double CardGlassOpacity { get; set; }
        public bool ShowCards { get; set; }
        public bool LockAllCards { get; set; }
        public bool BlurBackgroundOnExpand { get; set; }
        public List<CategoryConfig> Categories { get; set; }
        public Dictionary<string, string> ManualItemCategories { get; set; }

        public AppConfig()
        {
            ConfigVersion = 3;
            IsDarkTheme = false;
            HideNativeDesktopIcons = true;
            CardGlassOpacity = 0.14;
            ShowCards = true;
            LockAllCards = false;
            BlurBackgroundOnExpand = true;
            Categories = new List<CategoryConfig>();
            ManualItemCategories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static class ConfigStore
    {
        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GlassDesk");

        public static string ConfigPath
        {
            get { return Path.Combine(ConfigDir, "config.json"); }
        }

        public static AppConfig LoadOrCreate()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    var serializer = new JavaScriptSerializer();
                    var cfg = serializer.Deserialize<AppConfig>(json);
                    if (cfg != null && cfg.Categories != null && cfg.Categories.Count > 0)
                    {
                        if (cfg.ManualItemCategories == null)
                            cfg.ManualItemCategories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        else
                            cfg.ManualItemCategories = new Dictionary<string, string>(cfg.ManualItemCategories, StringComparer.OrdinalIgnoreCase);

                        bool migrated = cfg.ConfigVersion < 2;
                        foreach (var cat in cfg.Categories)
                        {
                            if (cat.ItemOrder == null) cat.ItemOrder = new List<string>();
                            if (cat.Extensions == null) cat.Extensions = new List<string>();
                            if (string.IsNullOrEmpty(cat.SortMode))
                                cat.SortMode = cat.SortByRecent ? "Recent" : "Manual";
                            if (migrated)
                            {
                                cat.DrawerMode = true;
                                cat.Width = 266;
                                cat.Height = 154;
                                cat.IsCollapsed = false;
                            }
                        }

                        if (migrated)
                        {
                            cfg.ConfigVersion = 3;
                            cfg.CardGlassOpacity = 0.14;
                            cfg.BlurBackgroundOnExpand = true;
                            ApplyCompactGridPositions(cfg.Categories);
                            Save(cfg);
                        }
                        else if (cfg.ConfigVersion < 3)
                        {
                            cfg.ConfigVersion = 3;
                            cfg.BlurBackgroundOnExpand = true;
                            Save(cfg);
                        }

                        return cfg;
                    }
                }
            }
            catch { }

            return CreateDefault();
        }

        public static void Save(AppConfig config)
        {
            try
            {
                if (!Directory.Exists(ConfigDir))
                {
                    Directory.CreateDirectory(ConfigDir);
                }
                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(config);
                File.WriteAllText(ConfigPath, json);
            }
            catch { }
        }

        public static AppConfig CreateDefault()
        {
            var cfg = new AppConfig();
            cfg.Categories = CreateDefaultCategories();
            return cfg;
        }

        public static void ApplyCompactGridPositions(List<CategoryConfig> categories)
        {
            Rect wa = SystemParameters.WorkArea;
            double marginX = 20;
            double marginY = 20;
            double gapX = 4;
            double gapY = 4;
            double cardW = 266;
            double cardH = 154;

            int maxRows = Math.Max(1, (int)Math.Floor((wa.Height - marginY * 2 + gapY) / (cardH + gapY)));
            for (int i = 0; i < categories.Count; i++)
            {
                int col = i / maxRows;
                int row = i % maxRows;
                var cat = categories[i];
                cat.Width = cardW;
                cat.Height = cardH;
                cat.Left = wa.Left + marginX + col * (cardW + gapX);
                cat.Top = wa.Top + marginY + row * (cardH + gapY);
            }
        }

        public static List<CategoryConfig> CreateDefaultCategories()
        {
            var list = new List<CategoryConfig>
            {
                new CategoryConfig
                {
                    Id = "apps",
                    Title = "常用应用",
                    Glyph = "⌘",
                    AccentHex = "#38BDF8",
                    Extensions = new List<string> { ".lnk", ".exe", ".url", ".appref-ms", ".bat", ".cmd" }
                },
                new CategoryConfig
                {
                    Id = "docs",
                    Title = "文档资料",
                    Glyph = "▤",
                    AccentHex = "#34D399",
                    Extensions = new List<string>
                    {
                        ".doc", ".docx", ".pdf", ".xls", ".xlsx", ".ppt", ".pptx",
                        ".txt", ".md", ".csv", ".wps", ".rtf", ".json", ".xml", ".yaml", ".yml", ".epub"
                    }
                },
                new CategoryConfig
                {
                    Id = "folders",
                    Title = "文件夹",
                    Glyph = "▣",
                    AccentHex = "#60A5FA",
                    MatchDirectories = true
                },
                new CategoryConfig
                {
                    Id = "media",
                    Title = "图片与影音",
                    Glyph = "◈",
                    AccentHex = "#FBBF24",
                    Extensions = new List<string>
                    {
                        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg", ".bmp", ".ico", ".heic",
                        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".mp3", ".wav", ".flac", ".m4a", ".psd", ".ai"
                    }
                },
                new CategoryConfig
                {
                    Id = "others",
                    Title = "压缩与其它",
                    Glyph = "◎",
                    AccentHex = "#C084FC",
                    IsFallback = true,
                    Extensions = new List<string> { ".zip", ".rar", ".7z", ".tar", ".gz", ".iso", ".msi" }
                }
            };

            ApplyCompactGridPositions(list);
            return list;
        }
    }
}
