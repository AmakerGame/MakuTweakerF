using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace MakuTweakerNew
{
    public static class SpecImageRenderer
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SystemParametersInfo(int uiAction, int uiParam, System.Text.StringBuilder pvParam, int fWinIni);

        private class Section { public string Title = ""; public List<string> Lines = new List<string>(); }

        private static List<Section> Gather(PCI page)
        {
            string T(string s) => string.IsNullOrWhiteSpace(s) ? "—" : s.Trim();
            var sections = new List<Section>
            {
                new Section { Title = "Processor", Lines = new List<string>
                {
                    T(page.cpue.Text),
                    $"Cores / threads: {T(page.cpucore.Text)} / {T(page.threads.Text)}",
                    $"Frequency: {T(page.corespeed.Text)}",
                    $"Cache: {T(page.l3cash.Text)}"
                }},
                new Section { Title = "Memory", Lines = new List<string>
                {
                    T(page.summaryRamText.Text)
                }},
                new Section { Title = "Motherboard", Lines = new List<string>
                {
                    T(page.mbname.Text),
                    $"BIOS: {T(page.biosver.Text)} ({T(page.biosdate.Text)})",
                    $"TPM: {T(page.tpmStatus.Text)}"
                }},
                new Section { Title = "Graphics", Lines = new List<string>
                {
                    T(page.videon.Text),
                    $"Video memory: {T(page.vram.Text)}",
                    $"Driver: {T(page.gpudriver.Text)} ({T(page.gpudriverdate.Text)})"
                }},
                new Section { Title = "Storage", Lines = new List<string>
                {
                    T(page.ssdnValue.Text),
                    $"Capacity: {T(page.ssdcValue.Text)}   •   Type: {T(page.ssdtypeValue.Text)}",
                    T(page.ssdSmartValue.Text),
                    $"Total storage: {T(page.summaryStorageText.Text)}"
                }}
            };
            return sections;
        }

        private static BitmapImage LoadWallpaper(out bool ok)
        {
            ok = false;
            try
            {
                var sb = new System.Text.StringBuilder(1024);
                if (SystemParametersInfo(0x0073, sb.Capacity, sb, 0))
                {
                    string path = sb.ToString();
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.UriSource = new Uri(path);
                        bmp.EndInit();
                        bmp.Freeze();
                        ok = true;
                        return bmp;
                    }
                }
            }
            catch { }
            return null;
        }

        public static BitmapSource Render(PCI page, bool square, int categoryIndex)
        {
            int W = square ? 1080 : 1920;
            int H = square ? 1080 : 1080;

            // 1. Blurred wallpaper background
            var bgVisual = new DrawingVisual();
            var wallpaper = LoadWallpaper(out bool hasWallpaper);
            using (var dc = bgVisual.RenderOpen())
            {
                if (hasWallpaper)
                {
                    dc.DrawImage(wallpaper, new Rect(-40, -40, W + 80, H + 80));
                }
                else
                {
                    var grad = new LinearGradientBrush(Color.FromRgb(24, 32, 54), Color.FromRgb(8, 12, 24), 45);
                    dc.DrawRectangle(grad, null, new Rect(0, 0, W, H));
                }
            }
            bgVisual.Effect = hasWallpaper ? new BlurEffect { Radius = 42, KernelType = KernelType.Gaussian } : null;

            var blurred = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            blurred.Render(bgVisual);

            var sections = Gather(page);
            var chosen = new List<Section>();
            if (categoryIndex <= 0) chosen.AddRange(sections);
            else if (categoryIndex - 1 < sections.Count) chosen.Add(sections[categoryIndex - 1]);

            var visual = new DrawingVisual();
            double dpi = 1.0;
            var titleTypeface = new Typeface(new FontFamily("Segoe UI Semibold"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var textTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(blurred, new Rect(0, 0, W, H));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(hasWallpaper ? (byte)128 : (byte)80, 0, 0, 0)), null, new Rect(0, 0, W, H));

                var accent = new SolidColorBrush(Color.FromRgb(120, 190, 255));
                var white = Brushes.White;
                var dim = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255));

                var header = new FormattedText("MakuTweaker • PC Information", System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, titleTypeface, 46, white, dpi);
                dc.DrawText(header, new Point(64, 48));
                var date = new FormattedText(DateTime.Now.ToString("dd.MM.yyyy HH:mm"), System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, textTypeface, 22, dim, dpi);
                dc.DrawText(date, new Point(66, 106));
                dc.DrawLine(new Pen(accent, 3), new Point(64, 142), new Point(W - 64, 142));

                if (chosen.Count == 0) chosen.AddRange(sections);

                bool twoColumns = chosen.Count > 1;
                double startY = 170;
                double gap = 22;
                double colW = twoColumns ? (W - 64 * 2 - gap) / 2 : W - 128;

                // Measure card heights
                var cardData = new List<(Section s, FormattedText[] lines, double height)>();
                foreach (var sec in chosen)
                {
                    var texts = new List<FormattedText>();
                    double h = 58;
                    foreach (var line in sec.Lines)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        var ft = new FormattedText(line, System.Globalization.CultureInfo.CurrentUICulture,
                            FlowDirection.LeftToRight, textTypeface, 23, white, dpi)
                        { MaxTextWidth = colW - 48, MaxLineCount = 3, Trimming = TextTrimming.CharacterEllipsis };
                        texts.Add(ft);
                        h += ft.Height + 6;
                    }
                    h += 14;
                    cardData.Add((sec, texts.ToArray(), h));
                }

                // Layout: stack in columns, balancing height
                var heights = new double[2];
                int cols = twoColumns ? 2 : 1;
                foreach (var card in cardData)
                {
                    int col = 0;
                    if (cols == 2 && heights[1] < heights[0]) col = 1;
                    double x = 64 + col * (colW + gap);
                    double y = startY + heights[col];
                    var cardBrush = new SolidColorBrush(Color.FromArgb(120, 16, 20, 30));
                    dc.DrawRoundedRectangle(cardBrush, new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1.5), new Rect(x, y, colW, card.height), 18, 18);
                    var secTitle = new FormattedText(card.s.Title, System.Globalization.CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight, titleTypeface, 28, accent, dpi);
                    dc.DrawText(secTitle, new Point(x + 24, y + 16));
                    double ly = y + 60;
                    foreach (var ft in card.lines)
                    {
                        dc.DrawText(ft, new Point(x + 24, ly));
                        ly += ft.Height + 6;
                    }
                    heights[col] += card.height + gap;
                }

                var footer = new FormattedText("Generated by MakuTweaker 5.9", System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, textTypeface, 18, dim, dpi);
                dc.DrawText(footer, new Point(W - footer.Width - 48, H - 42));
            }

            var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }
    }
}
