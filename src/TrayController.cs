using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MacDesk
{
    public class TrayController : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _generatedIcon;

        public TrayController(
            Action onToggleCards,
            Action onToggleLockAll,
            Action onCreateNewFolder,
            Action onOpenSpotlight,
            Action onTidyLayout,
            Action onToggleTheme,
            Action onToggleNativeIcons,
            Action onRefresh,
            Action onOpenSettings,
            Action onExit)
        {
            _generatedIcon = CreateMacStyleTrayIcon();
            var menu = new ContextMenuStrip();

            menu.Items.Add("快速搜索 (Alt+Space)", null, (s, e) => onOpenSpotlight());
            menu.Items.Add("新建分类文件夹", null, (s, e) => onCreateNewFolder());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("显示 / 隐藏整理卡片", null, (s, e) => onToggleCards());
            menu.Items.Add("固定 / 解锁全部卡片位置", null, (s, e) => onToggleLockAll());
            menu.Items.Add("一键整理卡片排版", null, (s, e) => onTidyLayout());
            menu.Items.Add("切换深色 / 浅色透明玻璃", null, (s, e) => onToggleTheme());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("显示 / 隐藏原生桌面图标", null, (s, e) => onToggleNativeIcons());
            menu.Items.Add("立即刷新桌面图标", null, (s, e) => onRefresh());
            menu.Items.Add("偏好设置...", null, (s, e) => onOpenSettings());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出并恢复原生桌面", null, (s, e) => onExit());

            _notifyIcon = new NotifyIcon
            {
                Icon = _generatedIcon,
                Text = "MacDesk - 轻量级毛玻璃桌面整理",
                Visible = true,
                ContextMenuStrip = menu
            };

            _notifyIcon.DoubleClick += (s, e) => onOpenSettings();
        }

        public void ShowBalloon(string title, string message)
        {
            try
            {
                _notifyIcon.ShowBalloonTip(2500, title, message, ToolTipIcon.Info);
            }
            catch { }
        }

        private static Icon CreateMacStyleTrayIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = CreateRoundedRect(2, 2, 28, 28, 8))
                using (var brush = new LinearGradientBrush(
                    new Point(0, 0),
                    new Point(32, 32),
                    Color.FromArgb(255, 10, 132, 255),
                    Color.FromArgb(255, 138, 92, 246)))
                {
                    g.FillPath(brush, path);
                }

                // Minimalist 2x2 organizer squares
                using (var white = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                {
                    g.FillRectangle(white, 8, 8, 7, 7);
                    g.FillRectangle(white, 17, 8, 7, 7);
                    g.FillRectangle(white, 8, 17, 7, 7);
                    g.FillRectangle(white, 17, 17, 7, 7);
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        private static GraphicsPath CreateRoundedRect(int x, int y, int w, int h, int r)
        {
            var path = new GraphicsPath();
            int d = r * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public void Dispose()
        {
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch { }
            try
            {
                if (_generatedIcon != null) _generatedIcon.Dispose();
            }
            catch { }
        }
    }
}
