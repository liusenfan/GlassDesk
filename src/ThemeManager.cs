using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GlassDesk
{
    public class GlassThemePalette
    {
        public bool IsDark { get; set; }
        public Brush CardTint { get; set; }
        public Brush HeaderTint { get; set; }
        public Brush CardBorder { get; set; }
        public Brush CardHoverBorder { get; set; }
        public Brush SpecularSheen { get; set; }
        public Brush GlassPrimaryText { get; set; }
        public Brush GlassSecondaryText { get; set; }
        public Brush PrimaryText { get; set; }
        public Brush SecondaryText { get; set; }
        public Brush BadgeBackground { get; set; }
        public Brush ItemHoverBackground { get; set; }
        public Brush ItemHoverBorder { get; set; }
        public Brush DividerBrush { get; set; }
        public Brush InputBackground { get; set; }
        public Brush AccentBrush { get; set; }
    }

    public static class ThemeManager
    {
        public static readonly FontFamily GlassFont = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");

        public static GlassThemePalette GetPalette(bool isDark, double cardOpacity)
        {
            // Crystal-clear transparent glass: 0.04 (ultra clear) to 0.55 (tinted glass)
            double clamped = Math.Max(0.04, Math.Min(0.55, cardOpacity));

            if (isDark)
            {
                byte topA = (byte)Math.Min(190, (clamped + 0.14) * 255);
                byte botA = (byte)Math.Max(18, (clamped + 0.04) * 255);

                var glassGrad = new LinearGradientBrush(
                    Color.FromArgb(topA, 22, 26, 36),
                    Color.FromArgb(botA, 12, 15, 22),
                    new Point(0, 0),
                    new Point(0.4, 1));
                glassGrad.Freeze();

                var rimGrad = new LinearGradientBrush(
                    Color.FromArgb(135, 255, 255, 255),
                    Color.FromArgb(45, 255, 255, 255),
                    new Point(0, 0),
                    new Point(1, 1));
                rimGrad.Freeze();

                var hoverRim = new LinearGradientBrush(
                    Color.FromArgb(190, 255, 255, 255),
                    Color.FromArgb(85, 255, 255, 255),
                    new Point(0, 0),
                    new Point(1, 1));
                hoverRim.Freeze();

                var sheen = new LinearGradientBrush(
                    Color.FromArgb(42, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    new Point(0, 0),
                    new Point(0, 1));
                sheen.Freeze();

                return new GlassThemePalette
                {
                    IsDark = true,
                    CardTint = glassGrad,
                    HeaderTint = FrozenBrush(Color.FromArgb(16, 255, 255, 255)),
                    CardBorder = rimGrad,
                    CardHoverBorder = hoverRim,
                    SpecularSheen = sheen,
                    GlassPrimaryText = FrozenBrush(Color.FromRgb(252, 252, 255)),
                    GlassSecondaryText = FrozenBrush(Color.FromArgb(228, 232, 238, 248)),
                    PrimaryText = FrozenBrush(Color.FromRgb(250, 250, 252)),
                    SecondaryText = FrozenBrush(Color.FromArgb(210, 224, 230, 240)),
                    BadgeBackground = FrozenBrush(Color.FromArgb(42, 255, 255, 255)),
                    ItemHoverBackground = FrozenBrush(Color.FromArgb(48, 255, 255, 255)),
                    ItemHoverBorder = FrozenBrush(Color.FromArgb(110, 255, 255, 255)),
                    DividerBrush = FrozenBrush(Color.FromArgb(42, 255, 255, 255)),
                    InputBackground = FrozenBrush(Color.FromArgb(52, 255, 255, 255)),
                    AccentBrush = FrozenBrush(Color.FromRgb(96, 165, 250))
                };
            }

            // Light Crystal Transparent Glass (wallpaper shines cleanly through!)
            byte lTopA = (byte)Math.Min(165, (clamped + 0.12) * 255);
            byte lBotA = (byte)Math.Max(14, clamped * 255);

            var lightGlassGrad = new LinearGradientBrush(
                Color.FromArgb(lTopA, 255, 255, 255),
                Color.FromArgb(lBotA, 240, 246, 255),
                new Point(0, 0),
                new Point(0.3, 1));
            lightGlassGrad.Freeze();

            var lightRimGrad = new LinearGradientBrush(
                Color.FromArgb(205, 255, 255, 255),
                Color.FromArgb(85, 255, 255, 255),
                new Point(0, 0),
                new Point(1, 1));
            lightRimGrad.Freeze();

            var lightHoverRim = new LinearGradientBrush(
                Color.FromArgb(245, 255, 255, 255),
                Color.FromArgb(135, 255, 255, 255),
                new Point(0, 0),
                new Point(1, 1));
            lightHoverRim.Freeze();

            var lightSheen = new LinearGradientBrush(
                Color.FromArgb(72, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                new Point(0, 0),
                new Point(0, 1));
            lightSheen.Freeze();

            return new GlassThemePalette
            {
                IsDark = false,
                CardTint = lightGlassGrad,
                HeaderTint = FrozenBrush(Color.FromArgb(26, 255, 255, 255)),
                CardBorder = lightRimGrad,
                CardHoverBorder = lightHoverRim,
                SpecularSheen = lightSheen,
                GlassPrimaryText = FrozenBrush(Color.FromRgb(255, 255, 255)),
                GlassSecondaryText = FrozenBrush(Color.FromArgb(238, 246, 250, 255)),
                PrimaryText = FrozenBrush(Color.FromRgb(26, 28, 34)),
                SecondaryText = FrozenBrush(Color.FromRgb(88, 94, 106)),
                BadgeBackground = FrozenBrush(Color.FromArgb(46, 0, 0, 0)),
                ItemHoverBackground = FrozenBrush(Color.FromArgb(62, 255, 255, 255)),
                ItemHoverBorder = FrozenBrush(Color.FromArgb(155, 255, 255, 255)),
                DividerBrush = FrozenBrush(Color.FromArgb(64, 255, 255, 255)),
                InputBackground = FrozenBrush(Color.FromArgb(120, 255, 255, 255)),
                AccentBrush = FrozenBrush(Color.FromRgb(56, 189, 248))
            };
        }

        public static SolidColorBrush FrozenBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Brush BrushFromHex(string hex, Color fallback)
        {
            try
            {
                if (!string.IsNullOrEmpty(hex))
                {
                    var obj = ColorConverter.ConvertFromString(hex);
                    if (obj is Color)
                    {
                        return FrozenBrush((Color)obj);
                    }
                }
            }
            catch { }
            return FrozenBrush(fallback);
        }

        public static ContextMenu CreateGlassContextMenu(bool isDark)
        {
            var menu = new ContextMenu
            {
                FontFamily = GlassFont,
                FontSize = 12.5,
                Padding = new Thickness(4)
            };
            if (isDark)
            {
                menu.Background = FrozenBrush(Color.FromRgb(34, 36, 44));
                menu.Foreground = FrozenBrush(Color.FromRgb(242, 242, 247));
                menu.BorderBrush = FrozenBrush(Color.FromArgb(72, 255, 255, 255));
                menu.BorderThickness = new Thickness(1);
            }
            else
            {
                menu.Background = FrozenBrush(Color.FromRgb(250, 250, 252));
                menu.Foreground = FrozenBrush(Color.FromRgb(28, 28, 30));
                menu.BorderBrush = FrozenBrush(Color.FromArgb(40, 0, 0, 0));
                menu.BorderThickness = new Thickness(1);
            }
            return menu;
        }
    }
}
