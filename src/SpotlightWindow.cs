using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace GlassDesk
{
    public class SpotlightWindow : Window
    {
        private class SearchEntry
        {
            public string Title;
            public string Subtitle;
            public string Path;
            public ImageSource Icon;
        }

        private readonly AppConfig _config;
        private readonly DesktopService _desktopService;
        private readonly TextBox _searchBox;
        private readonly ListBox _resultsList;
        private readonly Border _rootBorder;
        private readonly TextBlock _placeholder;
        private List<SearchEntry> _currentMatches = new List<SearchEntry>();

        public SpotlightWindow(AppConfig config, DesktopService desktopService)
        {
            _config = config;
            _desktopService = desktopService;

            Title = "快速搜索";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Width = 560;
            SizeToContent = SizeToContent.Height;
            FontFamily = ThemeManager.GlassFont;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                GlassFrameThickness = new Thickness(-1),
                ResizeBorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0)
            });

            var palette = ThemeManager.GetPalette(_config.IsDarkTheme, Math.Min(0.75, _config.CardGlassOpacity + 0.16));

            _rootBorder = new Border
            {
                Background = palette.CardTint,
                BorderBrush = palette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 12, 14, 12)
            };

            var stack = new StackPanel();

            var inputGrid = new Grid { Height = 38 };
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconText = new TextBlock
            {
                Text = "⌕",
                FontSize = 22,
                Foreground = palette.SecondaryText,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(iconText, 0);
            inputGrid.Children.Add(iconText);

            _placeholder = new TextBlock
            {
                Text = "快速搜索桌面文件与应用...",
                FontSize = 16,
                Foreground = palette.SecondaryText,
                Opacity = 0.65,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0),
                IsHitTestVisible = false
            };
            Grid.SetColumn(_placeholder, 1);
            inputGrid.Children.Add(_placeholder);

            _searchBox = new TextBox
            {
                FontSize = 16,
                Foreground = palette.PrimaryText,
                CaretBrush = palette.PrimaryText,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2, 0, 2, 0)
            };
            _searchBox.TextChanged += (s, e) =>
            {
                _placeholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                UpdateResults(_searchBox.Text);
            };
            Grid.SetColumn(_searchBox, 1);
            inputGrid.Children.Add(_searchBox);

            stack.Children.Add(inputGrid);

            _resultsList = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                MaxHeight = 310,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _resultsList.MouseDoubleClick += (s, e) => LaunchSelected();
            stack.Children.Add(_resultsList);

            _rootBorder.Child = stack;
            Content = _rootBorder;

            SourceInitialized += (s, e) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.ApplyToolWindowStyle(hwnd);
                NativeMethods.ApplyGlassBackdrop(this, _config.IsDarkTheme, hideNativeBorder: false, useCrystalClearGlass: false);
                PositionWindow();
            };

            Loaded += (s, e) =>
            {
                PositionWindow();
                _searchBox.Focus();
                UpdateResults(string.Empty);
            };

            PreviewKeyDown += OnPreviewKeyDown;
            Deactivated += (s, e) =>
            {
                try { Close(); } catch { }
            };
        }

        private void PositionWindow()
        {
            Rect wa = SystemParameters.WorkArea;
            Left = Math.Round(wa.Left + (wa.Width - Width) / 2.0);
            Top = Math.Round(wa.Top + wa.Height * 0.18);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Down && _resultsList.Items.Count > 0)
            {
                _resultsList.SelectedIndex = Math.Min(_resultsList.Items.Count - 1, _resultsList.SelectedIndex + 1);
                _resultsList.ScrollIntoView(_resultsList.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && _resultsList.Items.Count > 0)
            {
                _resultsList.SelectedIndex = Math.Max(0, _resultsList.SelectedIndex - 1);
                _resultsList.ScrollIntoView(_resultsList.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                LaunchSelected();
                e.Handled = true;
            }
        }

        private void UpdateResults(string query)
        {
            string q = (query ?? string.Empty).Trim();
            var all = new List<SearchEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in _desktopService.Items)
            {
                if (seen.Add(item.FullPath))
                {
                    var cat = _config.Categories.FirstOrDefault(c => c.Id == item.CategoryId);
                    all.Add(new SearchEntry
                    {
                        Title = item.DisplayName,
                        Subtitle = (cat != null ? cat.Title : "桌面") + " · " + item.FullPath,
                        Path = item.FullPath,
                        Icon = item.Icon
                    });
                }
            }

            IEnumerable<SearchEntry> filtered = string.IsNullOrEmpty(q)
                ? all.Take(7)
                : all.Where(x =>
                    x.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    x.Subtitle.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(x => x.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                    .Take(10);

            _currentMatches = filtered.ToList();
            _resultsList.Items.Clear();

            var palette = ThemeManager.GetPalette(_config.IsDarkTheme, _config.CardGlassOpacity);
            foreach (var entry in _currentMatches)
            {
                var row = new Grid { Margin = new Thickness(2, 3, 2, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var img = new Image
                {
                    Source = entry.Icon,
                    Width = 28,
                    Height = 28,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Grid.SetColumn(img, 0);
                row.Children.Add(img);

                var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textStack.Children.Add(new TextBlock
                {
                    Text = entry.Title,
                    Foreground = palette.PrimaryText,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                textStack.Children.Add(new TextBlock
                {
                    Text = entry.Subtitle,
                    Foreground = palette.SecondaryText,
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(textStack, 1);
                row.Children.Add(textStack);

                _resultsList.Items.Add(new ListBoxItem
                {
                    Content = row,
                    Tag = entry,
                    Padding = new Thickness(6, 4, 6, 4),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                });
            }

            _resultsList.Visibility = _currentMatches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_currentMatches.Count > 0)
            {
                _resultsList.SelectedIndex = 0;
            }
        }

        private void LaunchSelected()
        {
            var lbi = _resultsList.SelectedItem as ListBoxItem;
            var entry = lbi != null ? lbi.Tag as SearchEntry : _currentMatches.FirstOrDefault();
            if (entry != null)
            {
                string path = entry.Path;
                Close();
                DesktopService.LaunchItem(path);
            }
        }
    }
}
