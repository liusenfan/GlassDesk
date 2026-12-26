using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace GlassDesk
{
    public class SettingsWindow : Window
    {
        private readonly AppConfig _config;
        private readonly Action _onAppearanceChanged;
        private readonly Action _onDesktopIconsSettingChanged;
        private readonly Action _onCategoriesChanged;
        private readonly Action _onResetLayout;

        private StackPanel _categoryListPanel;
        private TextBlock _memoryLabel;

        public SettingsWindow(
            AppConfig config,
            Action onAppearanceChanged,
            Action onDesktopIconsSettingChanged,
            Action onCategoriesChanged,
            Action onResetLayout)
        {
            _config = config;
            _onAppearanceChanged = onAppearanceChanged;
            _onDesktopIconsSettingChanged = onDesktopIconsSettingChanged;
            _onCategoriesChanged = onCategoriesChanged;
            _onResetLayout = onResetLayout;

            Title = "桌面整理 · 设置";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            Width = 500;
            Height = 540;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = ThemeManager.GlassFont;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                GlassFrameThickness = new Thickness(-1),
                ResizeBorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0)
            });

            BuildUI();

            SourceInitialized += (s, e) =>
            {
                NativeMethods.ApplyGlassBackdrop(this, _config.IsDarkTheme, hideNativeBorder: false, useCrystalClearGlass: false);
            };
        }

        private void BuildUI()
        {
            var palette = ThemeManager.GetPalette(_config.IsDarkTheme, Math.Min(0.76, _config.CardGlassOpacity + 0.18));

            var root = new Border
            {
                Background = palette.CardTint,
                BorderBrush = palette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8)
            };

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });

            // Title bar
            var header = new Border
            {
                Background = palette.HeaderTint,
                BorderBrush = palette.DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 0, 14, 0)
            };
            header.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove();
            };

            var headerGrid = new Grid();
            headerGrid.Children.Add(new TextBlock
            {
                Text = "桌面整理 · 设置",
                Foreground = palette.PrimaryText,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });

            var closeBtn = new Button
            {
                Content = "✕",
                Width = 28,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                Foreground = palette.SecondaryText,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            closeBtn.Click += (s, e) => Close();
            headerGrid.Children.Add(closeBtn);
            header.Child = headerGrid;
            Grid.SetRow(header, 0);
            mainGrid.Children.Add(header);

            // Body
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(18, 14, 18, 14)
            };

            var body = new StackPanel();

            // Section 1: Appearance
            body.Children.Add(CreateSectionHeader("外观与毛玻璃", palette));

            var darkCheck = CreateCheckBox("深色透明玻璃（取消勾选为浅色清透玻璃）", _config.IsDarkTheme, palette);
            darkCheck.Checked += (s, e) => { _config.IsDarkTheme = true; _onAppearanceChanged(); RefreshThemeVisuals(); };
            darkCheck.Unchecked += (s, e) => { _config.IsDarkTheme = false; _onAppearanceChanged(); RefreshThemeVisuals(); };
            body.Children.Add(darkCheck);

            body.Children.Add(CreateSliderRow("玻璃透明度浓度（越低越透明，可清晰看到壁纸）", 0.04, 0.55, _config.CardGlassOpacity, palette, val =>
            {
                _config.CardGlassOpacity = Math.Round(val, 2);
                _onAppearanceChanged();
            }));

            var lockAllCheck = CreateCheckBox("固定全部文件夹位置（防止误拖乱动）", _config.LockAllCards, palette);
            lockAllCheck.Checked += (s, e) => { _config.LockAllCards = true; _onAppearanceChanged(); };
            lockAllCheck.Unchecked += (s, e) => { _config.LockAllCards = false; _onAppearanceChanged(); };
            body.Children.Add(lockAllCheck);

            var blurBgCheck = CreateCheckBox("文件夹展开时模糊背景（突出当前文件夹内容）", _config.BlurBackgroundOnExpand, palette);
            blurBgCheck.Checked += (s, e) => { _config.BlurBackgroundOnExpand = true; _onAppearanceChanged(); };
            blurBgCheck.Unchecked += (s, e) => { _config.BlurBackgroundOnExpand = false; _onAppearanceChanged(); };
            body.Children.Add(blurBgCheck);

            // Section 2: Desktop safety & behavior
            body.Children.Add(CreateSectionHeader("桌面虚拟映射与行为", palette));

            var hideNativeCheck = CreateCheckBox("隐藏 Windows 原生桌面图标（退出时自动安全还原）", _config.HideNativeDesktopIcons, palette);
            hideNativeCheck.Checked += (s, e) => { _config.HideNativeDesktopIcons = true; _onDesktopIconsSettingChanged(); };
            hideNativeCheck.Unchecked += (s, e) => { _config.HideNativeDesktopIcons = false; _onDesktopIconsSettingChanged(); };
            body.Children.Add(hideNativeCheck);

            var autoStartCheck = CreateCheckBox("开机自动启动 GlassDesk", DesktopService.IsAutoStartEnabled(), palette);
            autoStartCheck.Checked += (s, e) => DesktopService.SetAutoStart(true);
            autoStartCheck.Unchecked += (s, e) => DesktopService.SetAutoStart(false);
            body.Children.Add(autoStartCheck);

            body.Children.Add(new TextBlock
            {
                Text = "安全说明：所有归类均基于虚拟映射，不会移动、重命名或删除你桌面上的任何真实文件。",
                Foreground = palette.SecondaryText,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 12)
            });

            // Section 3: Categories
            body.Children.Add(CreateSectionHeader("分类收纳卡片管理", palette));
            _categoryListPanel = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            RebuildCategoryList(palette);
            body.Children.Add(_categoryListPanel);

            var addRow = new Grid { Margin = new Thickness(0, 4, 0, 12) };
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var newCatBox = new TextBox
            {
                Height = 30,
                Padding = new Thickness(8, 4, 8, 4),
                Background = palette.InputBackground,
                Foreground = palette.PrimaryText,
                CaretBrush = palette.PrimaryText,
                BorderBrush = palette.DividerBrush,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(newCatBox, 0);
            addRow.Children.Add(newCatBox);

            var addBtn = CreateActionButton("新建分类卡片", palette, true);
            addBtn.Margin = new Thickness(8, 0, 0, 0);
            addBtn.Click += (s, e) =>
            {
                string title = (newCatBox.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(title)) return;
                Rect wa = SystemParameters.WorkArea;
                string[] colors = { "#0A84FF", "#30D158", "#FF9F0A", "#BF5AF2", "#FF375F", "#64D2FF" };
                _config.Categories.Add(new CategoryConfig
                {
                    Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                    Title = title,
                    Glyph = "✦",
                    AccentHex = colors[_config.Categories.Count % colors.Length],
                    Left = wa.Left + 80 + (_config.Categories.Count * 24) % 240,
                    Top = wa.Top + 80 + (_config.Categories.Count * 24) % 160,
                    Width = OrganizerCardWindow.CompactCardWidth,
                    Height = OrganizerCardWindow.CompactCardHeight,
                    DrawerMode = true,
                    IsVisible = true
                });
                newCatBox.Text = string.Empty;
                _onCategoriesChanged();
                RebuildCategoryList(palette);
            };
            Grid.SetColumn(addBtn, 1);
            addRow.Children.Add(addBtn);

            var resetBtn = CreateActionButton("恢复默认排版", palette, false);
            resetBtn.Margin = new Thickness(8, 0, 0, 0);
            resetBtn.Click += (s, e) =>
            {
                _onResetLayout();
                RebuildCategoryList(palette);
            };
            Grid.SetColumn(resetBtn, 2);
            addRow.Children.Add(resetBtn);

            body.Children.Add(addRow);

            scroll.Content = body;
            Grid.SetRow(scroll, 1);
            mainGrid.Children.Add(scroll);

            // Footer: Lightweight resource status
            var footer = new Border
            {
                Background = palette.HeaderTint,
                BorderBrush = palette.DividerBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 0, 14, 0)
            };
            var footerGrid = new Grid();
            _memoryLabel = new TextBlock
            {
                Foreground = palette.SecondaryText,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            UpdateMemoryLabel();
            footerGrid.Children.Add(_memoryLabel);

            var trimBtn = CreateActionButton("释放空闲内存", palette, false);
            trimBtn.HorizontalAlignment = HorizontalAlignment.Right;
            trimBtn.VerticalAlignment = VerticalAlignment.Center;
            trimBtn.Click += (s, e) =>
            {
                NativeMethods.TrimWorkingSet();
                UpdateMemoryLabel();
            };
            footerGrid.Children.Add(trimBtn);

            footer.Child = footerGrid;
            Grid.SetRow(footer, 2);
            mainGrid.Children.Add(footer);

            root.Child = mainGrid;
            Content = root;
        }

        private void RefreshThemeVisuals()
        {
            BuildUI();
            if (IsLoaded)
            {
                NativeMethods.ApplyGlassBackdrop(this, _config.IsDarkTheme, hideNativeBorder: false, useCrystalClearGlass: false);
            }
        }

        private void RebuildCategoryList(GlassThemePalette palette)
        {
            _categoryListPanel.Children.Clear();
            foreach (var cat in _config.Categories.ToList())
            {
                var currentCat = cat;
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var cb = CreateCheckBox(string.Empty, currentCat.IsVisible, palette);
                cb.Margin = new Thickness(0, 0, 6, 0);
                cb.Checked += (s, e) => { currentCat.IsVisible = true; _onCategoriesChanged(); };
                cb.Unchecked += (s, e) => { currentCat.IsVisible = false; _onCategoriesChanged(); };
                Grid.SetColumn(cb, 0);
                row.Children.Add(cb);

                var nameBox = new TextBox
                {
                    Text = currentCat.Title,
                    Height = 26,
                    Padding = new Thickness(6, 2, 6, 2),
                    Background = palette.InputBackground,
                    Foreground = palette.PrimaryText,
                    CaretBrush = palette.PrimaryText,
                    BorderBrush = palette.DividerBrush,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                nameBox.LostFocus += (s, e) =>
                {
                    string renamed = (nameBox.Text ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(renamed) && renamed != currentCat.Title)
                    {
                        currentCat.Title = renamed;
                        _onCategoriesChanged();
                    }
                };
                Grid.SetColumn(nameBox, 1);
                row.Children.Add(nameBox);

                if (currentCat.Id.StartsWith("custom_"))
                {
                    var delBtn = CreateActionButton("删除", palette, false);
                    delBtn.Margin = new Thickness(6, 0, 0, 0);
                    delBtn.Padding = new Thickness(8, 2, 8, 2);
                    delBtn.Click += (s, e) =>
                    {
                        _config.Categories.Remove(currentCat);
                        _onCategoriesChanged();
                        RebuildCategoryList(palette);
                    };
                    Grid.SetColumn(delBtn, 2);
                    row.Children.Add(delBtn);
                }

                _categoryListPanel.Children.Add(row);
            }
        }

        private void UpdateMemoryLabel()
        {
            using (var proc = Process.GetCurrentProcess())
            {
                double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
                _memoryLabel.Text = string.Format("轻量原生引擎 · 当前内存占用：{0:F1} MB · 快捷键：Alt+Space", mb);
            }
        }

        private static TextBlock CreateSectionHeader(string text, GlassThemePalette palette)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = palette.PrimaryText,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 8)
            };
        }

        private static CheckBox CreateCheckBox(string text, bool isChecked, GlassThemePalette palette)
        {
            return new CheckBox
            {
                Content = text,
                IsChecked = isChecked,
                Foreground = palette.PrimaryText,
                FontSize = 12.5,
                Margin = new Thickness(0, 4, 0, 6),
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private static UIElement CreateSliderRow(string label, double min, double max, double value, GlassThemePalette palette, Action<double> onChanged)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            var top = new Grid();
            top.Children.Add(new TextBlock { Text = label, Foreground = palette.PrimaryText, FontSize = 12.5 });
            var valText = new TextBlock
            {
                Text = value < 2 ? ((int)(value * 100) + "%") : ((int)value + " px"),
                Foreground = palette.SecondaryText,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            top.Children.Add(valText);
            panel.Children.Add(top);

            var slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = value,
                Margin = new Thickness(0, 4, 0, 0)
            };
            slider.ValueChanged += (s, e) =>
            {
                valText.Text = max <= 2 ? ((int)(e.NewValue * 100) + "%") : ((int)e.NewValue + " px");
                onChanged(e.NewValue);
            };
            panel.Children.Add(slider);
            return panel;
        }

        private static Button CreateActionButton(string text, GlassThemePalette palette, bool primary)
        {
            return new Button
            {
                Content = text,
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 12,
                Foreground = primary ? Brushes.White : palette.PrimaryText,
                Background = primary ? palette.AccentBrush : palette.BadgeBackground,
                BorderBrush = palette.DividerBrush,
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }
    }
}
