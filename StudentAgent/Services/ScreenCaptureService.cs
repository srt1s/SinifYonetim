using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SinifYonetim.StudentAgent.Services;

public sealed class ScreenCaptureService
{
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private static readonly ImageCodecInfo? JpegCodec =
        ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);

    public (int Width, int Height) GetPrimaryScreenSize()
    {
        var w = GetSystemMetrics(SM_CXSCREEN);
        var h = GetSystemMetrics(SM_CYSCREEN);
        if (w <= 0 || h <= 0)
        {
            var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1280, 720);
            return (bounds.Width, bounds.Height);
        }
        return (w, h);
    }

    public (byte[] JpegBytes, int Width, int Height)? CaptureJpeg(int maxWidth, int quality)
    {
        try
        {
            var (screenW, screenH) = GetPrimaryScreenSize();
            if (screenW <= 0 || screenH <= 0)
                return null;

            using var fullBmp = new Bitmap(screenW, screenH, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(fullBmp))
            {
                g.CopyFromScreen(0, 0, 0, 0, new Size(screenW, screenH), CopyPixelOperation.SourceCopy);
            }

            int outW = screenW;
            int outH = screenH;
            Bitmap sourceToEncode = fullBmp;
            Bitmap? resized = null;

            if (maxWidth > 0 && screenW > maxWidth)
            {
                outW = maxWidth;
                outH = Math.Max(1, (int)Math.Round(screenH * ((double)maxWidth / screenW)));
                resized = new Bitmap(outW, outH, PixelFormat.Format24bppRgb);
                using var rg = Graphics.FromImage(resized);
                rg.CompositingQuality = CompositingQuality.HighSpeed;
                rg.InterpolationMode = InterpolationMode.Bilinear;
                rg.SmoothingMode = SmoothingMode.HighSpeed;
                rg.DrawImage(fullBmp, 0, 0, outW, outH);
                sourceToEncode = resized;
            }

            try
            {
                using var ms = new MemoryStream();
                if (JpegCodec is not null)
                {
                    using var ep = new EncoderParameters(1);
                    ep.Param[0] = new EncoderParameter(Encoder.Quality, Math.Clamp(quality, 20, 95));
                    sourceToEncode.Save(ms, JpegCodec, ep);
                }
                else
                {
                    sourceToEncode.Save(ms, ImageFormat.Jpeg);
                }

                return (ms.ToArray(), outW, outH);
            }
            finally
            {
                resized?.Dispose();
            }
        }
        catch
        {
            // Screen may be locked / UAC secure desktop active
            return null;
        }
    }
}
