using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GlassDesk
{
    public class GlassDeskApp : Application
    {
        private const int SpotlightHotkeyId = 0x5101;
        private static Mutex _singleInstanceMutex;

        private AppConfig _config;
        private DesktopService _desktopService;
        private readonly Dictionary<string, OrganizerCardWindow> _cardWindows = new Dictionary<string, OrganizerCardWindow>(StringComparer.OrdinalIgnoreCase);
        private FocusBackdropWindow _focusBackdrop;
        private OrganizerCardWindow _activeFocusedCard;
        private bool _isDraggingAnyIcon;
        private HwndSource _hotkeySource;
        private SpotlightWindow _spotlightWindow;
        private SettingsWindow _settingsWindow;
        private TrayController _tray;
        private DispatcherTimer _saveDebounceTimer;
        private bool _nativeIconsWereVisibleBeforeStart = true;
        private bool _weHidNativeIcons = false;
        private bool _isSmokeTest = false;

        [STAThread]
        public static void Main(string[] args)
        {
            bool smokeTest = args != null && args.Any(a => string.Equals(a, "--smoke-test", StringComparison.OrdinalIgnoreCase));

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, smokeTest ? "GlassDesk_SmokeTest_Mutex" : "GlassDesk_SingleInstance_Mutex_v1", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("GlassDesk 已经在后台运行中，你可以在右下角系统托盘找到它的图标。", "GlassDesk", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var app = new GlassDeskApp { _isSmokeTest = smokeTest };
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Run();
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    _singleInstanceMutex.Dispose();
                }
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppDomain.CurrentDomain.UnhandledException += (s, ex) => RestoreDesktopIconsSafely();
            DispatcherUnhandledException += (s, ex) =>
            {
                RestoreDesktopIconsSafely();
                ex.Handled = false;
            };
            SystemEvents.SessionEnding += (s, ev) => RestoreDesktopIconsSafely();

            _config = ConfigStore.LoadOrCreate();
            _desktopService = new DesktopService(_config);

            _saveDebounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _saveDebounceTimer.Tick += (s, ev) =>
            {
                _saveDebounceTimer.Stop();
                ConfigStore.Save(_config);
            };

            _nativeIconsWereVisibleBeforeStart = NativeMethods.AreNativeDesktopIconsVisible();
            if (!_isSmokeTest && _config.HideNativeDesktopIcons && _nativeIconsWereVisibleBeforeStart)
            {
                NativeMethods.SetNativeDesktopIconsVisible(false);
                _weHidNativeIcons = true;
            }

            _desktopService.ItemsUpdated += OnDesktopItemsUpdated;
            _desktopService.Refresh();

            _focusBackdrop = new FocusBackdropWindow();

            BuildAndShowCards();

            if (!_isSmokeTest)
            {
                RegisterSpotlightHotkey();

                _tray = new TrayController(
                    onToggleCards: ToggleCardsVisibility,
                    onToggleLockAll: ToggleLockAllCards,
                    onCreateNewFolder: CreateNewFolderQuick,
                    onOpenSpotlight: OpenSpotlight,
                    onTidyLayout: TidyCardsLayout,
                    onToggleTheme: ToggleTheme,
                    onToggleNativeIcons: ToggleNativeDesktopIcons,
                    onRefresh: () => _desktopService.Refresh(),
                    onOpenSettings: OpenSettings,
                    onExit: ExitApplication);

                _tray.ShowBalloon("桌面整理已启动", "已按磨砂卡片归类桌面图标（虚拟映射，退出即还原原生桌面）。按 Alt+Space 可快速搜索。");
            }
            else
            {
                var smokeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
                smokeTimer.Tick += (s, ev) =>
                {
                    smokeTimer.Stop();
                    NativeMethods.TrimWorkingSet();
                    using (var proc = Process.GetCurrentProcess())
                    {
                        double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
                        string report = string.Format(
                            "SMOKE_OK | Items={0} | Cards={1} | WorkingSetMB={2:F1}",
                            _desktopService.Items.Count,
                            _cardWindows.Count,
                            mb);
                        System.IO.File.WriteAllText(
                            System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smoke_report.txt"),
                            report);
                    }
                    ExitApplication();
                };
                smokeTimer.Start();
            }

            var trimTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            trimTimer.Tick += (s, ev) =>
            {
                trimTimer.Stop();
                NativeMethods.TrimWorkingSet();
            };
            trimTimer.Start();
        }

        private void RegisterSpotlightHotkey()
        {
            try
            {
                var parameters = new HwndSourceParameters("GlassDeskHotkeySink")
                {
                    Width = 0,
                    Height = 0,
                    PositionX = 0,
                    PositionY = 0,
                    WindowStyle = 0
                };
                _hotkeySource = new HwndSource(parameters);
                _hotkeySource.AddHook(HotkeyHook);
                NativeMethods.RegisterHotKey(
                    _hotkeySource.Handle,
                    SpotlightHotkeyId,
                    NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
                    NativeMethods.VK_SPACE);
            }
            catch { }
        }

        private IntPtr HotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == SpotlightHotkeyId)
            {
                OpenSpotlight();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void ScheduleSave()
        {
            if (_isSmokeTest) return;
            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }

        private void BuildAndShowCards()
        {
            var validIds = new HashSet<string>(_config.Categories.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var staleId in _cardWindows.Keys.Where(k => !validIds.Contains(k)).ToList())
            {
                _cardWindows[staleId].Close();
                _cardWindows.Remove(staleId);
            }

            foreach (var cat in _config.Categories)
            {
                OrganizerCardWindow win;
                if (!_cardWindows.TryGetValue(cat.Id, out win))
                {
                    win = new OrganizerCardWindow(
                        cat,
                        _config,
                        _desktopService,
                        onConfigChanged: ScheduleSave,
                        onToggleLockAll: ToggleLockAllCards,
                        onCreateNewFolder: CreateNewFolderQuick,
                        onDrawerOpened: OnCardDrawerOpened,
                        onDrawerClosed: OnCardDrawerClosed,
                        onDragStateChanged: OnIconDragStateChanged);
                    _cardWindows[cat.Id] = win;
                }

                win.SyncHeaderMetadata();
                win.RefreshItems();

                if (_config.ShowCards && cat.IsVisible)
                {
                    if (!win.IsVisible) win.Show();
                }
                else
                {
                    if (win.IsVisible) win.Hide();
                }
            }
        }

        private void OnDesktopItemsUpdated()
        {
            foreach (var win in _cardWindows.Values)
            {
                win.RefreshItems();
            }
        }

        private void OpenSpotlight()
        {
            if (_spotlightWindow != null && _spotlightWindow.IsVisible)
            {
                _spotlightWindow.Close();
                _spotlightWindow = null;
                return;
            }

            _spotlightWindow = new SpotlightWindow(_config, _desktopService);
            _spotlightWindow.Closed += (s, e) => _spotlightWindow = null;
            _spotlightWindow.Show();
            _spotlightWindow.Activate();
        }

        private void OpenSettings()
        {
            if (_settingsWindow != null && _settingsWindow.IsVisible)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(
                _config,
                onAppearanceChanged: () =>
                {
                    ApplyThemeAll();
                    ScheduleSave();
                },
                onDesktopIconsSettingChanged: () =>
                {
                    ApplyNativeDesktopIconsPolicy();
                    ScheduleSave();
                },
                onCategoriesChanged: () =>
                {
                    _desktopService.Refresh();
                    BuildAndShowCards();
                    ScheduleSave();
                },
                onResetLayout: () =>
                {
                    TidyCardsLayout();
                    ScheduleSave();
                });
            _settingsWindow.Closed += (s, e) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        private void ApplyThemeAll()
        {
            foreach (var win in _cardWindows.Values)
            {
                win.ApplyTheme();
            }
            if (_focusBackdrop != null)
            {
                if (!_config.BlurBackgroundOnExpand && _focusBackdrop.IsVisible)
                {
                    HideFocusBackdrop();
                }
            }
        }

        private void ToggleTheme()
        {
            _config.IsDarkTheme = !_config.IsDarkTheme;
            ApplyThemeAll();
            ScheduleSave();
        }

        private void ToggleLockAllCards()
        {
            _config.LockAllCards = !_config.LockAllCards;
            foreach (var win in _cardWindows.Values)
            {
                win.ApplyLockState();
            }
            ScheduleSave();
            if (_tray != null)
            {
                _tray.ShowBalloon(
                    _config.LockAllCards ? "已固定全部卡片位置" : "已解锁全部卡片位置",
                    _config.LockAllCards ? "卡片位置与大小已锁定，不会误拖乱动。" : "现在可以自由拖动和缩放卡片了。");
            }
        }

        private void ToggleCardsVisibility()
        {
            _config.ShowCards = !_config.ShowCards;
            foreach (var kv in _cardWindows)
            {
                if (_config.ShowCards && kv.Value.Category.IsVisible)
                    kv.Value.Show();
                else
                    kv.Value.Hide();
            }
            ScheduleSave();
        }

        private void ToggleNativeDesktopIcons()
        {
            bool currentlyVisible = NativeMethods.AreNativeDesktopIconsVisible();
            bool targetVisible = !currentlyVisible;
            NativeMethods.SetNativeDesktopIconsVisible(targetVisible);
            _config.HideNativeDesktopIcons = !targetVisible;
            if (!targetVisible && _nativeIconsWereVisibleBeforeStart)
            {
                _weHidNativeIcons = true;
            }
            ScheduleSave();
        }

        private void ApplyNativeDesktopIconsPolicy()
        {
            if (_config.HideNativeDesktopIcons)
            {
                NativeMethods.SetNativeDesktopIconsVisible(false);
                if (_nativeIconsWereVisibleBeforeStart) _weHidNativeIcons = true;
            }
            else
            {
                NativeMethods.SetNativeDesktopIconsVisible(true);
            }
        }

        private void CreateNewFolderQuick()
        {
            Rect wa = SystemParameters.WorkArea;
            string[] colors = { "#38BDF8", "#34D399", "#FBBF24", "#C084FC", "#FB7185", "#60A5FA" };
            int idx = _config.Categories.Count;
            var newCat = new CategoryConfig
            {
                Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                Title = "新建文件夹 " + (idx + 1),
                Glyph = "✦",
                AccentHex = colors[idx % colors.Length],
                Left = wa.Left + 24 + ((idx / 4) * 274),
                Top = wa.Top + 24 + ((idx % 4) * 146),
                Width = OrganizerCardWindow.CompactCardWidth,
                Height = OrganizerCardWindow.CompactCardHeight,
                DrawerMode = true,
                IsVisible = true
            };
            _config.Categories.Add(newCat);
            ScheduleSave();
            BuildAndShowCards();

            OrganizerCardWindow win;
            if (_cardWindows.TryGetValue(newCat.Id, out win))
            {
                win.BeginInlineRename();
            }
        }

        private void OnIconDragStateChanged(bool isDragging)
        {
            _isDraggingAnyIcon = isDragging;
            if (isDragging)
            {
                // Clear blur backdrop during cross-folder drag so all target folders are clearly visible
                HideFocusBackdrop();
            }
        }

        private void OnCardDrawerOpened(OrganizerCardWindow activeCard)
        {
            _activeFocusedCard = activeCard;

            // Close any other drawer-mode cards that might still be open
            foreach (var other in _cardWindows.Values)
            {
                if (other != activeCard && other.Category.DrawerMode && other.IsDrawerOpen)
                {
                    other.CloseDrawer();
                }
            }

            if (_config.BlurBackgroundOnExpand && !_isDraggingAnyIcon && _focusBackdrop != null && !_isSmokeTest)
            {
                // Capture clean unblurred desktop BEFORE showing backdrop (if not already blurred)
                if (!_focusBackdrop.IsVisible)
                {
                    _focusBackdrop.CaptureAndShowBlur(activeCard);
                }

                // Stack Z-order strictly inside desktop layer:
                // ActiveCard (razor sharp focus) -> FocusBackdrop (real Gaussian blurred wallpaper + other cards) -> Other Cards
                try
                {
                    IntPtr activeHwnd = new WindowInteropHelper(activeCard).Handle;
                    IntPtr backdropHwnd = new WindowInteropHelper(_focusBackdrop).Handle;

                    if (activeHwnd != IntPtr.Zero && backdropHwnd != IntPtr.Zero)
                    {
                        NativeMethods.SetWindowPos(
                            backdropHwnd,
                            activeHwnd,
                            0, 0, 0, 0,
                            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

                        foreach (var other in _cardWindows.Values)
                        {
                            if (other == activeCard || !other.IsVisible) continue;
                            IntPtr otherHwnd = new WindowInteropHelper(other).Handle;
                            if (otherHwnd != IntPtr.Zero)
                            {
                                NativeMethods.SetWindowPos(
                                    otherHwnd,
                                    backdropHwnd,
                                    0, 0, 0, 0,
                                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                            }
                        }
                    }
                }
                catch { }
            }
            else
            {
                BringCardAboveSiblings(activeCard);
            }
        }

        private void OnCardDrawerClosed(OrganizerCardWindow closedCard)
        {
            if (_activeFocusedCard == closedCard)
            {
                _activeFocusedCard = null;
                HideFocusBackdrop();
            }
        }

        private void HideFocusBackdrop()
        {
            if (_focusBackdrop != null)
            {
                _focusBackdrop.HideAndRelease();
            }
        }

        private void BringCardAboveSiblings(OrganizerCardWindow activeCard)
        {
            try
            {
                IntPtr activeHwnd = new WindowInteropHelper(activeCard).Handle;
                if (activeHwnd == IntPtr.Zero) return;
                foreach (var other in _cardWindows.Values)
                {
                    if (other == activeCard || !other.IsVisible) continue;
                    IntPtr otherHwnd = new WindowInteropHelper(other).Handle;
                    if (otherHwnd == IntPtr.Zero) continue;
                    NativeMethods.SetWindowPos(
                        otherHwnd,
                        activeHwnd,
                        0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                }
            }
            catch { }
        }

        private void TidyCardsLayout()
        {
            var visibleCats = _config.Categories.Where(c => c.IsVisible).ToList();
            if (visibleCats.Count == 0) return;

            Rect wa = SystemParameters.WorkArea;
            double marginX = 20;
            double marginY = 20;
            double gapX = 4;
            double gapY = 4;
            double cardW = OrganizerCardWindow.CompactCardWidth;
            double cardH = OrganizerCardWindow.CompactCardHeight;
            int maxRows = Math.Max(1, (int)Math.Floor((wa.Height - marginY * 2 + gapY) / (cardH + gapY)));

            for (int i = 0; i < visibleCats.Count; i++)
            {
                var cat = visibleCats[i];
                if (_config.LockAllCards || cat.IsLocked) continue;

                int col = i / maxRows;
                int row = i % maxRows;
                cat.Left = wa.Left + marginX + col * (cardW + gapX);
                cat.Top = wa.Top + marginY + row * (cardH + gapY);
                cat.Width = cardW;
                cat.Height = cardH;
                cat.IsCollapsed = false;

                OrganizerCardWindow win;
                if (_cardWindows.TryGetValue(cat.Id, out win))
                {
                    win.ResetToCompactBounds();
                    win.RefreshItems();
                    if (_config.ShowCards && !win.IsVisible) win.Show();
                }
            }

            ScheduleSave();
        }

        private void RestoreDesktopIconsSafely()
        {
            if (_isSmokeTest) return;
            if (_weHidNativeIcons || (_config != null && _config.HideNativeDesktopIcons))
            {
                try
                {
                    NativeMethods.SetNativeDesktopIconsVisible(true);
                    _weHidNativeIcons = false;
                }
                catch { }
            }
        }

        private void ExitApplication()
        {
            try
            {
                if (!_isSmokeTest) ConfigStore.Save(_config);
            }
            catch { }

            RestoreDesktopIconsSafely();

            if (_hotkeySource != null)
            {
                try
                {
                    NativeMethods.UnregisterHotKey(_hotkeySource.Handle, SpotlightHotkeyId);
                    _hotkeySource.Dispose();
                    _hotkeySource = null;
                }
                catch { }
            }

            foreach (var win in _cardWindows.Values.ToList())
            {
                try { win.Close(); } catch { }
            }
            _cardWindows.Clear();

            if (_focusBackdrop != null)
            {
                try { _focusBackdrop.Close(); } catch { }
            }
            if (_settingsWindow != null)
            {
                try { _settingsWindow.Close(); } catch { }
            }
            if (_spotlightWindow != null)
            {
                try { _spotlightWindow.Close(); } catch { }
            }
            if (_tray != null)
            {
                _tray.Dispose();
                _tray = null;
            }
            if (_desktopService != null)
            {
                _desktopService.Dispose();
                _desktopService = null;
            }

            Shutdown();
        }
    }
}
