using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    public class FocusBackdropWindow : Window
    {
        private readonly System.Windows.Controls.Image _blurImage;

        public FocusBackdropWindow()
        {
            Title = "GlassDesk Focus Backdrop";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Opacity = 0;

            _blurImage = new System.Windows.Controls.Image
            {
                Stretch = Stretch.Fill,
                Margin = new Thickness(-18),
                IsHitTestVisible = false,
                SnapsToDevicePixels = false,
                Effect = new BlurEffect
                {
                    Radius = 26,
                    KernelType = KernelType.Gaussian,
                    RenderingBias = RenderingBias.Performance
                }
            };
            RenderOptions.SetBitmapScalingMode(_blurImage, BitmapScalingMode.Linear);

            Content = new Grid
            {
                ClipToBounds = true,
                IsHitTestVisible = false,
                Children = { _blurImage }
            };

            SourceInitialized += OnSourceInitialized;
            SyncBoundsToWorkArea();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.ApplyClickThroughToolStyle(hwnd);
            NativeMethods.PinToDesktopOwner(hwnd);
        }

        public void SyncBoundsToWorkArea()
        {
            Rect wa = SystemParameters.WorkArea;
            Left = wa.Left;
            Top = wa.Top;
            Width = wa.Width;
            Height = wa.Height;
        }

        public void CaptureAndShowBlur(Visual dpiReferenceVisual)
        {
            Rect wa = SystemParameters.WorkArea;
            SyncBoundsToWorkArea();

            double scaleX = 1.0;
            double scaleY = 1.0;
            try
            {
                PresentationSource ps = dpiReferenceVisual != null
                    ? PresentationSource.FromVisual(dpiReferenceVisual)
                    : PresentationSource.FromVisual(this);
                if (ps != null && ps.CompositionTarget != null)
                {
                    scaleX = ps.CompositionTarget.TransformToDevice.M11;
                    scaleY = ps.CompositionTarget.TransformToDevice.M22;
                }
            }
            catch { }

            int physX = (int)Math.Round(wa.Left * scaleX);
            int physY = (int)Math.Round(wa.Top * scaleY);
            int physW = Math.Max(1, (int)Math.Round(wa.Width * scaleX));
            int physH = Math.Max(1, (int)Math.Round(wa.Height * scaleY));

            ImageSource snapshot = CaptureDownscaledDesktop(physX, physY, physW, physH);
            if (snapshot == null) return;

            _blurImage.Source = snapshot;

            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }

            var fadeIn = new DoubleAnimation(Opacity, 1.0, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(Window.OpacityProperty, fadeIn);
        }

        public void HideAndRelease()
        {
            BeginAnimation(Window.OpacityProperty, null);
            Opacity = 0;
            if (IsVisible)
            {
                Hide();
            }
            _blurImage.Source = null;
        }

        private static ImageSource CaptureDownscaledDesktop(int x, int y, int width, int height)
        {
            IntPtr hBitmap = IntPtr.Zero;
            try
            {
                // Downscale by 50% with mirrored edge padding so Gaussian blur has zero dark edge vignette
                int smallW = Math.Max(1, width / 2);
                int smallH = Math.Max(1, height / 2);
                int pad = 9; // corresponds to 18 DIP margin at 100% DPI

                using (var fullBmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                using (var gFull = Graphics.FromImage(fullBmp))
                {
                    gFull.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(width, height), CopyPixelOperation.SourceCopy);

                    using (var paddedBmp = new Bitmap(smallW + pad * 2, smallH + pad * 2, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    using (var gSmall = Graphics.FromImage(paddedBmp))
                    using (var attrs = new ImageAttributes())
                    {
                        attrs.SetWrapMode(WrapMode.TileFlipXY);
                        gSmall.InterpolationMode = InterpolationMode.Bilinear;
                        gSmall.DrawImage(
                            fullBmp,
                            new Rectangle(0, 0, paddedBmp.Width, paddedBmp.Height),
                            -pad * 2,
                            -pad * 2,
                            width + pad * 4,
                            height + pad * 4,
                            GraphicsUnit.Pixel,
                            attrs);

                        hBitmap = paddedBmp.GetHbitmap();
                        BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                {
                    NativeMethods.DeleteObject(hBitmap);
                }
            }
        }
    }
}
