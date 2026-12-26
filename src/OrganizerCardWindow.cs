using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GlassDesk
{
    public class OrganizerCardWindow : Window
    {
        public const string DragFormat = "GlassDesk.DesktopItemPath";

        // Outer shadow margin around the transparent glass card
        private const double OuterMargin = 8;
        // Exact compact footprint of 3 desktop app icons (3 cols x 1 row)
        public const double CompactCardWidth = 266;
        private const double HeaderHeight = 34;
        private const double TileWidth = 76;
        private const double TileHeight = 84;
        private const double DrawerHandleHeight = 10;
        public const double CompactCardHeight = OuterMargin * 2 + HeaderHeight + TileHeight + DrawerHandleHeight + 10; // 154px (visual 138px)

        public CategoryConfig Category { get; private set; }
        private readonly AppConfig _config;
        private readonly DesktopService _desktopService;
        private readonly Action _onConfigChanged;
        private readonly Action _onToggleLockAll;
        private readonly Action _onCreateNewFolder;
        private readonly Action<OrganizerCardWindow> _onDrawerOpened;
        private readonly Action<OrganizerCardWindow> _onDrawerClosed;
        private readonly Action<bool> _onDragStateChanged;

        private Border _rootBorder;
        private Border _sheenOverlay;
        private Border _headerBorder;
        private TextBlock _titleText;
        private TextBox _renameBox;
        private Border _countBadge;
        private TextBlock _countText;
        private Border _lockBtnBorder;
        private TextBlock _lockBtnIcon;
        private Border _moreBtnBorder;
        private TextBlock _moreBtnIcon;
        private ScrollViewer _scrollViewer;
        private WrapPanel _itemsPanel;
        private TextBlock _emptyHint;
        private Border _drawerCueBar;

        private readonly DispatcherTimer _collapseDelayTimer;
        private bool _isDrawerOpen;
        private bool _isContextMenuOpen;
        private bool _isRenaming;
        private bool _isDraggingItem;
        private int _currentItemCount;
        private Point _dragStartPoint;
        private DesktopItem _dragCandidate;
        private GlassThemePalette _palette;

        public bool IsEffectivelyLocked
        {
            get { return _config.LockAllCards || Category.IsLocked; }
        }

        public OrganizerCardWindow(
            CategoryConfig category,
            AppConfig config,
            DesktopService desktopService,
            Action onConfigChanged,
            Action onToggleLockAll,
            Action onCreateNewFolder,
            Action<OrganizerCardWindow> onDrawerOpened,
            Action<OrganizerCardWindow> onDrawerClosed,
            Action<bool> onDragStateChanged)
        {
            Category = category;
            _config = config;
            _desktopService = desktopService;
            _onConfigChanged = onConfigChanged;
            _onToggleLockAll = onToggleLockAll;
            _onCreateNewFolder = onCreateNewFolder;
            _onDrawerOpened = onDrawerOpened;
            _onDrawerClosed = onDrawerClosed;
            _onDragStateChanged = onDragStateChanged;

            Title = "GlassDesk - " + category.Title;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            // Fixed NoResize prevents Win32 style mutations that cause color flicker on lock/unlock
            ResizeMode = ResizeMode.NoResize;

            Left = category.Left;
            Top = category.Top;
            Width = CompactCardWidth;
            Height = CompactCardHeight;
            AllowDrop = true;
            FontFamily = ThemeManager.GlassFont;

            _collapseDelayTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(260)
            };
            _collapseDelayTimer.Tick += (s, e) =>
            {
                _collapseDelayTimer.Stop();
                if (!IsMouseOver && !_isContextMenuOpen && !_isRenaming && !_isDraggingItem && Category.DrawerMode)
                {
                    CloseDrawer();
                }
            };

            BuildVisualTree();
            ApplyTheme();

            SourceInitialized += OnSourceInitialized;
            MouseEnter += OnCardMouseEnter;
            MouseLeave += OnCardMouseLeave;
            DragEnter += OnCardDragEnter;
            DragOver += OnCardDragOver;
            DragLeave += OnCardDragLeave;
            Drop += OnCardDrop;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.ApplyToolWindowStyle(hwnd);
            NativeMethods.PinToDesktopOwner(hwnd);
        }

        private void BuildVisualTree()
        {
            var outerHost = new Grid
            {
                Margin = new Thickness(OuterMargin),
                Background = Brushes.Transparent
            };

            _rootBorder = new Border
            {
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1.2),
                ClipToBounds = true,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 3,
                    Opacity = 0.28
                }
            };

            var glassContainer = new Grid();

            // Subtle upper crystal glass sheen layer
            _sheenOverlay = new Border
            {
                Height = 46,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(15, 15, 0, 0),
                IsHitTestVisible = false
            };
            glassContainer.Children.Add(_sheenOverlay);

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderHeight) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(DrawerHandleHeight) });

            // Sleek Transparent Glass Header
            _headerBorder = new Border
            {
                Padding = new Thickness(11, 0, 8, 0),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Cursor = Cursors.SizeAll
            };
            _headerBorder.MouseLeftButtonDown += OnHeaderMouseDown;

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: Accent Pill + Title (Double-click to rename!) + Count Badge
            var titleStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var accentPill = new Border
            {
                Width = 3.5,
                Height = 13,
                CornerRadius = new CornerRadius(2),
                Background = ThemeManager.BrushFromHex(Category.AccentHex, Color.FromRgb(56, 189, 248)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            titleStack.Children.Add(accentPill);

            _titleText = new TextBlock
            {
                Text = Category.Title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 115,
                ToolTip = "双击可重命名文件夹"
            };
            _titleText.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                {
                    e.Handled = true;
                    BeginInlineRename();
                }
            };
            titleStack.Children.Add(_titleText);

            _renameBox = new TextBox
            {
                Width = 116,
                Height = 22,
                FontSize = 12,
                Padding = new Thickness(4, 1, 4, 1),
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _renameBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitInlineRename();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    CancelInlineRename();
                    e.Handled = true;
                }
            };
            _renameBox.LostFocus += (s, e) => CommitInlineRename();
            titleStack.Children.Add(_renameBox);

            _countBadge = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(5, 0.5, 5, 0.5),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countText = new TextBlock
            {
                Text = "0",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };
            _countBadge.Child = _countText;
            titleStack.Children.Add(_countBadge);

            Grid.SetColumn(titleStack, 0);
            headerGrid.Children.Add(titleStack);

            // Right: Lock + More buttons (minimalist, zero color shift!)
            var actionsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _lockBtnBorder = CreateHeaderIconButton(
                IsEffectivelyLocked ? "🔒" : "🔓",
                IsEffectivelyLocked ? "位置已固定（点击解锁）" : "固定此文件夹位置，防止乱动",
                out _lockBtnIcon,
                ToggleCardLock);
            actionsPanel.Children.Add(_lockBtnBorder);

            _moreBtnBorder = CreateHeaderIconButton(
                "⋯",
                "文件夹选项（重命名、排序、固定、抽屉模式）",
                out _moreBtnIcon,
                OpenCardHeaderMenu);
            actionsPanel.Children.Add(_moreBtnBorder);

            Grid.SetColumn(actionsPanel, 1);
            headerGrid.Children.Add(actionsPanel);

            _headerBorder.Child = headerGrid;
            Grid.SetRow(_headerBorder, 0);
            mainGrid.Children.Add(_headerBorder);

            // Content Area (3 icons per row)
            var contentHost = new Grid();
            _itemsPanel = new WrapPanel
            {
                Margin = new Thickness(6, 4, 6, 2),
                Orientation = Orientation.Horizontal
            };

            _scrollViewer = new ScrollViewer
            {
                Content = _itemsPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            contentHost.Children.Add(_scrollViewer);

            _emptyHint = new TextBlock
            {
                Text = "可拖入任意桌面图标",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            contentHost.Children.Add(_emptyHint);

            Grid.SetRow(contentHost, 1);
            mainGrid.Children.Add(contentHost);

            // Subtle drawer pill handle at bottom center when >3 items exist
            _drawerCueBar = new Border
            {
                Width = 34,
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.65,
                Visibility = Visibility.Collapsed
            };
            Grid.SetRow(_drawerCueBar, 2);
            mainGrid.Children.Add(_drawerCueBar);

            glassContainer.Children.Add(mainGrid);
            _rootBorder.Child = glassContainer;
            outerHost.Children.Add(_rootBorder);
            Content = outerHost;
        }

        private Border CreateHeaderIconButton(string glyph, string tooltip, out TextBlock iconText, Action onClick)
        {
            iconText = new TextBlock
            {
                Text = glyph,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var btn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Margin = new Thickness(2, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Opacity = 0.72,
                Child = iconText
            };
            btn.MouseEnter += (s, e) =>
            {
                btn.Opacity = 1.0;
                if (_palette != null) btn.Background = _palette.ItemHoverBackground;
            };
            btn.MouseLeave += (s, e) =>
            {
                btn.Opacity = (btn == _lockBtnBorder && IsEffectivelyLocked) ? 0.95 : 0.72;
                btn.Background = Brushes.Transparent;
            };
            btn.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                onClick();
            };
            return btn;
        }

        public void BeginInlineRename()
        {
            _isRenaming = true;
            _collapseDelayTimer.Stop();
            _titleText.Visibility = Visibility.Collapsed;
            _renameBox.Text = Category.Title;
            _renameBox.Visibility = Visibility.Visible;
            Activate();
            _renameBox.Focus();
            _renameBox.SelectAll();
        }

        private void CommitInlineRename()
        {
            if (!_isRenaming) return;
            _isRenaming = false;
            string newTitle = (_renameBox.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(newTitle) && newTitle != Category.Title)
            {
                Category.Title = newTitle;
                SyncHeaderMetadata();
                _onConfigChanged();
            }
            _renameBox.Visibility = Visibility.Collapsed;
            _titleText.Visibility = Visibility.Visible;
            if (!IsMouseOver && Category.DrawerMode) _collapseDelayTimer.Start();
        }

        private void CancelInlineRename()
        {
            _isRenaming = false;
            _renameBox.Visibility = Visibility.Collapsed;
            _titleText.Visibility = Visibility.Visible;
            if (!IsMouseOver && Category.DrawerMode) _collapseDelayTimer.Start();
        }

        private void OpenCardHeaderMenu()
        {
            var menu = ThemeManager.CreateGlassContextMenu(_config.IsDarkTheme);
            _isContextMenuOpen = true;
            menu.Closed += (s, e) =>
            {
                _isContextMenuOpen = false;
                if (!IsMouseOver && Category.DrawerMode) _collapseDelayTimer.Start();
            };

            var renameMi = new MenuItem { Header = "重命名文件夹" };
            renameMi.Click += (s, e) => BeginInlineRename();
            menu.Items.Add(renameMi);

            var newFolderMi = new MenuItem { Header = "新建分类文件夹" };
            newFolderMi.Click += (s, e) =>
            {
                if (_onCreateNewFolder != null) _onCreateNewFolder();
            };
            menu.Items.Add(newFolderMi);

            menu.Items.Add(new Separator());

            var lockMi = new MenuItem { Header = Category.IsLocked ? "解锁此文件夹位置" : "固定此文件夹位置" };
            lockMi.Click += (s, e) => ToggleCardLock();
            menu.Items.Add(lockMi);

            var lockAllMi = new MenuItem { Header = _config.LockAllCards ? "解锁全部文件夹位置" : "固定全部文件夹位置" };
            lockAllMi.Click += (s, e) =>
            {
                if (_onToggleLockAll != null) _onToggleLockAll();
            };
            menu.Items.Add(lockAllMi);

            var drawerMi = new MenuItem { Header = Category.DrawerMode ? "保持常驻展开（暂停抽屉收起）" : "恢复悬停抽屉模式（占3图标位）" };
            drawerMi.Click += (s, e) =>
            {
                Category.DrawerMode = !Category.DrawerMode;
                if (!Category.DrawerMode)
                    OpenDrawer();
                else if (!IsMouseOver)
                    CloseDrawer();
                _onConfigChanged();
            };
            menu.Items.Add(drawerMi);

            menu.Items.Add(new Separator());

            var sortMenu = new MenuItem { Header = "内部图标排序" };
            AddSortOption(sortMenu, "自定义拖拽排序", "Manual");
            AddSortOption(sortMenu, "按名称排序", "Name");
            AddSortOption(sortMenu, "按最近修改排序", "Recent");
            menu.Items.Add(sortMenu);

            menu.Items.Add(new Separator());

            var hideMi = new MenuItem { Header = "隐藏此文件夹" };
            hideMi.Click += (s, e) =>
            {
                Category.IsVisible = false;
                Hide();
                _onConfigChanged();
            };
            menu.Items.Add(hideMi);

            _moreBtnBorder.ContextMenu = menu;
            menu.PlacementTarget = _moreBtnBorder;
            menu.IsOpen = true;
        }

        private void AddSortOption(MenuItem parent, string label, string mode)
        {
            bool active = string.Equals(Category.SortMode ?? "Manual", mode, StringComparison.OrdinalIgnoreCase);
            var mi = new MenuItem { Header = (active ? "✓ " : "    ") + label };
            mi.Click += (s, e) =>
            {
                Category.SortMode = mode;
                Category.SortByRecent = mode == "Recent";
                RefreshItems();
                _onConfigChanged();
            };
            parent.Items.Add(mi);
        }

        public void ToggleCardLock()
        {
            if (_config.LockAllCards && !Category.IsLocked)
            {
                if (_onToggleLockAll != null) _onToggleLockAll();
                return;
            }
            Category.IsLocked = !Category.IsLocked;
            ApplyLockState();
            _onConfigChanged();
        }

        public void ApplyLockState()
        {
            bool locked = IsEffectivelyLocked;
            _headerBorder.Cursor = locked ? Cursors.Arrow : Cursors.SizeAll;
            if (_lockBtnIcon != null && _lockBtnBorder != null)
            {
                _lockBtnIcon.Text = locked ? "🔒" : "🔓";
                _lockBtnBorder.ToolTip = locked ? "位置已固定（点击解锁）" : "固定此文件夹位置，防止乱动";
                _lockBtnBorder.Opacity = locked ? 0.95 : 0.72;
            }
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_isRenaming) return;
            if (IsEffectivelyLocked) return;

            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try
                {
                    // Clear any running layout animations so DragMove works freely
                    StopDrawerAnimations();
                    DragMove();
                    SnapToWorkArea();
                    Category.Left = Left;
                    Category.Top = Top;
                    _onConfigChanged();
                }
                catch { }
            }
        }

        private void SnapToWorkArea()
        {
            Rect wa = SystemParameters.WorkArea;
            double snap = 12;
            if (Math.Abs(Left - (wa.Left + 16)) < snap) Left = wa.Left + 16;
            if (Math.Abs(Top - (wa.Top + 16)) < snap) Top = wa.Top + 16;
            if (Left < wa.Left - OuterMargin) Left = wa.Left;
            if (Top < wa.Top - OuterMargin) Top = wa.Top;
            if (Left + Width > wa.Right + OuterMargin) Left = Math.Max(wa.Left, wa.Right - Width);
            if (Top + CompactCardHeight > wa.Bottom + OuterMargin) Top = Math.Max(wa.Top, wa.Bottom - CompactCardHeight);
        }

        private void ComputeDynamicDrawerBounds(out double targetLeft, out double targetTop, out double targetWidth, out double targetHeight)
        {
            Rect wa = SystemParameters.WorkArea;
            double overheadH = OuterMargin * 2 + HeaderHeight + DrawerHandleHeight + 10;
            double overheadW = OuterMargin * 2 + 12 + 10; // matches CompactCardWidth (266) at 3 cols

            int maxRowsOnScreen = Math.Max(1, (int)Math.Floor((wa.Height - 16 - overheadH) / TileHeight));
            int maxColsOnScreen = Math.Max(3, (int)Math.Floor((wa.Width - 16 - overheadW) / TileWidth));

            int count = Math.Max(1, _currentItemCount);
            int bestCols = 3;
            int bestRows = (int)Math.Ceiling(count / 3.0);

            if (count > 3)
            {
                // Choose columns & rows across both horizontal and vertical axes to approximate a balanced square!
                double bestScore = double.MaxValue;
                int minCols = 3;
                int maxCandidateCols = Math.Min(maxColsOnScreen, Math.Max(3, count));

                for (int c = minCols; c <= maxCandidateCols; c++)
                {
                    int r = (int)Math.Ceiling(count / (double)c);
                    if (r > maxRowsOnScreen && c < maxCandidateCols) continue;

                    double w = overheadW + c * TileWidth;
                    double h = overheadH + r * TileHeight;
                    double aspectDiff = Math.Abs(w - h);
                    int emptySlots = (c * r) - count;
                    // Strongly favor square aspect ratio, with a gentle tie-breaker against excessive empty cells
                    double score = aspectDiff + emptySlots * 14.0;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestCols = c;
                        bestRows = r;
                    }
                }
            }

            targetWidth = Math.Max(CompactCardWidth, overheadW + bestCols * TileWidth);
            targetHeight = Math.Max(CompactCardHeight, overheadH + bestRows * TileHeight);

            // Expand outward smoothly centered horizontally around resting card, clamped cleanly inside screen
            double extraW = targetWidth - CompactCardWidth;
            double extraH = targetHeight - CompactCardHeight;

            targetLeft = Category.Left - Math.Round(extraW / 2.0);
            targetTop = Category.Top - Math.Round(extraH * 0.18);

            // Clamp inside WorkArea
            if (targetLeft < wa.Left + 8) targetLeft = wa.Left + 8;
            if (targetLeft + targetWidth > wa.Right - 8) targetLeft = Math.Max(wa.Left + 8, wa.Right - 8 - targetWidth);

            if (targetTop < wa.Top + 8) targetTop = wa.Top + 8;
            if (targetTop + targetHeight > wa.Bottom - 8) targetTop = Math.Max(wa.Top + 8, wa.Bottom - 8 - targetHeight);

            // Guarantee the expanded drawer still covers the original compact card horizontally & vertically
            // so the mouse pointer never falls outside during hover!
            if (targetLeft > Category.Left) targetLeft = Category.Left;
            if (targetTop > Category.Top) targetTop = Category.Top;
        }

        public bool IsDrawerOpen
        {
            get { return _isDrawerOpen; }
        }

        private void OnCardMouseEnter(object sender, MouseEventArgs e)
        {
            _collapseDelayTimer.Stop();
            if (_palette != null) _rootBorder.BorderBrush = _palette.CardHoverBorder;
            OpenDrawer();
        }

        private void OnCardMouseLeave(object sender, MouseEventArgs e)
        {
            if (_palette != null) _rootBorder.BorderBrush = _palette.CardBorder;
            if (Category.DrawerMode && !_isContextMenuOpen && !_isRenaming && !_isDraggingItem)
            {
                _collapseDelayTimer.Stop();
                _collapseDelayTimer.Start();
            }
        }

        public void OpenDrawer()
        {
            double targetLeft, targetTop, targetW, targetH;
            ComputeDynamicDrawerBounds(out targetLeft, out targetTop, out targetW, out targetH);

            bool needsExpand = targetH > CompactCardHeight + 1 || targetW > CompactCardWidth + 1;
            if (!needsExpand)
            {
                _isDrawerOpen = false;
                return;
            }

            _isDrawerOpen = true;
            if (_onDrawerOpened != null) _onDrawerOpened(this);

            _drawerCueBar.Visibility = Visibility.Collapsed;

            Rect wa = SystemParameters.WorkArea;
            _scrollViewer.VerticalScrollBarVisibility = targetH > wa.Height - 16
                ? ScrollBarVisibility.Auto
                : ScrollBarVisibility.Disabled;

            AnimateBounds(targetLeft, targetTop, targetW, Math.Min(targetH, wa.Height - 16));
        }

        public void CloseDrawer()
        {
            bool wasOpen = _isDrawerOpen;
            if (!wasOpen &&
                Math.Abs(Height - CompactCardHeight) < 1 &&
                Math.Abs(Width - CompactCardWidth) < 1 &&
                Math.Abs(Top - Category.Top) < 1 &&
                Math.Abs(Left - Category.Left) < 1)
            {
                return;
            }

            _isDrawerOpen = false;
            _scrollViewer.ScrollToTop();
            _scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _drawerCueBar.Visibility = (Category.DrawerMode && _currentItemCount > 3) ? Visibility.Visible : Visibility.Collapsed;

            AnimateBounds(Category.Left, Category.Top, CompactCardWidth, CompactCardHeight);

            if (wasOpen && _onDrawerClosed != null) _onDrawerClosed(this);
        }

        private void StopDrawerAnimations()
        {
            double curL = Left, curT = Top, curW = Width, curH = Height;
            BeginAnimation(Window.LeftProperty, null);
            BeginAnimation(Window.TopProperty, null);
            BeginAnimation(Window.WidthProperty, null);
            BeginAnimation(Window.HeightProperty, null);
            Left = curL;
            Top = curT;
            Width = curW;
            Height = curH;
        }

        private void AnimateBounds(double targetLeft, double targetTop, double targetW, double targetH)
        {
            AnimateProp(Window.HeightProperty, Height, targetH);
            if (Math.Abs(Width - targetW) > 0.5) AnimateProp(Window.WidthProperty, Width, targetW);
            if (Math.Abs(Top - targetTop) > 0.5) AnimateProp(Window.TopProperty, Top, targetTop);
            if (Math.Abs(Left - targetLeft) > 0.5) AnimateProp(Window.LeftProperty, Left, targetLeft);
        }

        private void AnimateProp(DependencyProperty prop, double from, double to)
        {
            var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            SetValue(prop, to);
            BeginAnimation(prop, anim);
        }

        public void ResetToCompactBounds()
        {
            _isDrawerOpen = false;
            StopDrawerAnimations();
            if (Category.DrawerMode)
            {
                Left = Category.Left;
                Top = Category.Top;
                Width = CompactCardWidth;
                Height = CompactCardHeight;
            }
            else
            {
                double l, t, w, h;
                ComputeDynamicDrawerBounds(out l, out t, out w, out h);
                Left = l;
                Top = t;
                Width = w;
                Height = h;
            }
        }

        public void ApplyTheme()
        {
            _palette = ThemeManager.GetPalette(_config.IsDarkTheme, _config.CardGlassOpacity);
            _rootBorder.Background = _palette.CardTint;
            _rootBorder.BorderBrush = IsMouseOver ? _palette.CardHoverBorder : _palette.CardBorder;
            _sheenOverlay.Background = _palette.SpecularSheen;
            _headerBorder.Background = _palette.HeaderTint;
            _headerBorder.BorderBrush = _palette.DividerBrush;

            _titleText.Foreground = _palette.GlassPrimaryText;
            _titleText.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 6,
                ShadowDepth = 1,
                Opacity = 0.72
            };

            _renameBox.Background = _palette.InputBackground;
            _renameBox.Foreground = _palette.IsDark ? _palette.GlassPrimaryText : _palette.PrimaryText;
            _renameBox.CaretBrush = _renameBox.Foreground;
            _renameBox.BorderBrush = _palette.AccentBrush;

            _countBadge.Background = _palette.BadgeBackground;
            _countText.Foreground = _palette.GlassSecondaryText;
            _lockBtnIcon.Foreground = _palette.GlassSecondaryText;
            _moreBtnIcon.Foreground = _palette.GlassSecondaryText;
            _emptyHint.Foreground = _palette.GlassSecondaryText;
            _drawerCueBar.Background = _palette.GlassSecondaryText;

            ApplyLockState();
            RefreshItems();
        }

        public void SyncHeaderMetadata()
        {
            _titleText.Text = Category.Title;
            Title = "GlassDesk - " + Category.Title;
        }

        public void RefreshItems()
        {
            if (_palette == null)
                _palette = ThemeManager.GetPalette(_config.IsDarkTheme, _config.CardGlassOpacity);

            var items = _desktopService.GetItemsForCategory(Category);
            _currentItemCount = items.Count;
            _countText.Text = items.Count.ToString();
            _itemsPanel.Children.Clear();

            foreach (var item in items)
            {
                _itemsPanel.Children.Add(CreateItemTile(item));
            }

            _emptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _drawerCueBar.Visibility = (Category.DrawerMode && !_isDrawerOpen && items.Count > 3) ? Visibility.Visible : Visibility.Collapsed;

            if (!Category.DrawerMode || _isDrawerOpen)
            {
                double l, t, w, h;
                ComputeDynamicDrawerBounds(out l, out t, out w, out h);
                if (Math.Abs(Height - h) > 2 || Math.Abs(Width - w) > 2 || Math.Abs(Top - t) > 2)
                {
                    AnimateBounds(l, t, w, h);
                }
            }
        }

        private UIElement CreateItemTile(DesktopItem item)
        {
            var scale = new ScaleTransform(1.0, 1.0);
            var tile = new Border
            {
                Width = TileWidth,
                Height = TileHeight,
                Margin = new Thickness(0),
                Padding = new Thickness(4, 6, 4, 4),
                CornerRadius = new CornerRadius(11),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                AllowDrop = true,
                ToolTip = item.DisplayName + "\n（拖拽可调整位置或跨文件夹移动）",
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale
            };

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };

            var img = new Image
            {
                Source = item.Icon,
                Width = 40,
                Height = 40,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            stack.Children.Add(img);

            var label = new TextBlock
            {
                Text = item.DisplayName,
                Foreground = _palette.GlassPrimaryText,
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 29,
                LineHeight = 14,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Width = 66,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 6,
                    ShadowDepth = 1,
                    Opacity = 0.82
                }
            };
            stack.Children.Add(label);

            tile.Child = stack;

            tile.MouseEnter += (s, e) =>
            {
                tile.Background = _palette.ItemHoverBackground;
                tile.BorderBrush = _palette.ItemHoverBorder;
                AnimateScale(scale, 1.07);
            };
            tile.MouseLeave += (s, e) =>
            {
                tile.Background = Brushes.Transparent;
                tile.BorderBrush = Brushes.Transparent;
                AnimateScale(scale, 1.0);
            };

            tile.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                {
                    DesktopService.LaunchItem(item.FullPath);
                    e.Handled = true;
                    return;
                }
                _dragStartPoint = e.GetPosition(this);
                _dragCandidate = item;
            };

            tile.MouseMove += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && _dragCandidate == item)
                {
                    Point pos = e.GetPosition(this);
                    if (Math.Abs(pos.X - _dragStartPoint.X) > 6 || Math.Abs(pos.Y - _dragStartPoint.Y) > 6)
                    {
                        var data = new DataObject();
                        data.SetData(DragFormat, item.FullPath);
                        data.SetData(DataFormats.FileDrop, new string[] { item.FullPath });
                        _dragCandidate = null;
                        _isDraggingItem = true;
                        if (_onDragStateChanged != null) _onDragStateChanged(true);
                        try
                        {
                            DragDrop.DoDragDrop(tile, data, DragDropEffects.Move | DragDropEffects.Copy);
                        }
                        finally
                        {
                            _isDraggingItem = false;
                            if (_onDragStateChanged != null) _onDragStateChanged(false);
                            if (!IsMouseOver && Category.DrawerMode) _collapseDelayTimer.Start();
                        }
                    }
                }
            };

            // Drop directly onto another icon tile to reorder or insert at exact slot!
            tile.DragOver += (s, e) =>
            {
                if (e.Data.GetDataPresent(DragFormat))
                {
                    e.Effects = DragDropEffects.Move;
                    tile.BorderBrush = _palette.AccentBrush;
                    tile.BorderThickness = new Thickness(2, 1, 1, 1);
                    e.Handled = true;
                }
            };
            tile.DragLeave += (s, e) =>
            {
                tile.BorderBrush = Brushes.Transparent;
                tile.BorderThickness = new Thickness(1);
            };
            tile.Drop += (s, e) =>
            {
                tile.BorderBrush = Brushes.Transparent;
                tile.BorderThickness = new Thickness(1);
                if (e.Data.GetDataPresent(DragFormat))
                {
                    string draggedPath = e.Data.GetData(DragFormat) as string;
                    if (!string.IsNullOrEmpty(draggedPath) &&
                        !string.Equals(draggedPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        _desktopService.MoveItemToCategory(draggedPath, Category.Id, insertBeforePath: item.FullPath);
                    }
                    e.Handled = true;
                }
            };

            tile.MouseRightButtonUp += (s, e) =>
            {
                e.Handled = true;
                var menu = BuildItemContextMenu(item);
                _isContextMenuOpen = true;
                menu.Closed += (ms, me) =>
                {
                    _isContextMenuOpen = false;
                    if (!IsMouseOver && Category.DrawerMode) _collapseDelayTimer.Start();
                };
                tile.ContextMenu = menu;
                tile.ContextMenu.IsOpen = true;
            };

            return tile;
        }

        private ContextMenu BuildItemContextMenu(DesktopItem item)
        {
            var menu = ThemeManager.CreateGlassContextMenu(_config.IsDarkTheme);

            var openMi = new MenuItem { Header = "打开" };
            openMi.Click += (s, e) => DesktopService.LaunchItem(item.FullPath);
            menu.Items.Add(openMi);

            menu.Items.Add(new Separator());

            var topMi = new MenuItem { Header = "置顶（排入前 3 预览位）" };
            topMi.Click += (s, e) => _desktopService.ReorderItemInCategory(Category, item.FullPath, int.MinValue);
            menu.Items.Add(topMi);

            var prevMi = new MenuItem { Header = "向前移一位" };
            prevMi.Click += (s, e) => _desktopService.ReorderItemInCategory(Category, item.FullPath, -1);
            menu.Items.Add(prevMi);

            var nextMi = new MenuItem { Header = "向后移一位" };
            nextMi.Click += (s, e) => _desktopService.ReorderItemInCategory(Category, item.FullPath, 1);
            menu.Items.Add(nextMi);

            menu.Items.Add(new Separator());

            var moveMenu = new MenuItem { Header = "移动到文件夹..." };
            foreach (var cat in _config.Categories)
            {
                var targetCat = cat;
                var catMi = new MenuItem
                {
                    Header = (targetCat.Id == Category.Id ? "✓ " : "    ") + targetCat.Title,
                    IsEnabled = targetCat.Id != Category.Id
                };
                catMi.Click += (s, e) => _desktopService.MoveItemToCategory(item.FullPath, targetCat.Id);
                moveMenu.Items.Add(catMi);
            }
            menu.Items.Add(moveMenu);

            menu.Items.Add(new Separator());

            var revealMi = new MenuItem { Header = "在资源管理器中显示" };
            revealMi.Click += (s, e) => DesktopService.RevealInExplorer(item.FullPath);
            menu.Items.Add(revealMi);

            var propMi = new MenuItem { Header = "属性" };
            propMi.Click += (s, e) => NativeMethods.ShowFileProperties(item.FullPath);
            menu.Items.Add(propMi);

            return menu;
        }

        private void OnCardDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragFormat))
            {
                e.Effects = DragDropEffects.Move;
                _collapseDelayTimer.Stop();
                _rootBorder.BorderBrush = _palette.AccentBrush;
                _rootBorder.BorderThickness = new Thickness(1.8);
                // Auto-open drawer when dragging an icon over this folder!
                OpenDrawer();
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void OnCardDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragFormat))
            {
                e.Effects = DragDropEffects.Move;
                _collapseDelayTimer.Stop();
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void OnCardDragLeave(object sender, DragEventArgs e)
        {
            _rootBorder.BorderBrush = _palette.CardBorder;
            _rootBorder.BorderThickness = new Thickness(1.2);
            if (Category.DrawerMode && !IsMouseOver)
            {
                _collapseDelayTimer.Start();
            }
        }

        private void OnCardDrop(object sender, DragEventArgs e)
        {
            _rootBorder.BorderBrush = _palette.CardBorder;
            _rootBorder.BorderThickness = new Thickness(1.2);

            if (e.Data.GetDataPresent(DragFormat))
            {
                string path = e.Data.GetData(DragFormat) as string;
                if (!string.IsNullOrEmpty(path))
                {
                    _desktopService.MoveItemToCategory(path, Category.Id);
                }
            }
            e.Handled = true;
        }

        private static void AnimateScale(ScaleTransform transform, double target)
        {
            var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
    }
}
