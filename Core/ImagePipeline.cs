using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint.Core;

public static class ImagePipeline
{
    public static BitmapSource Decode(string path)
    {
        using var stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource image = decoder.Frames[0];
        int angle = ExifAngle(decoder.Frames[0]); if (angle != 0) image = new TransformedBitmap(image, new RotateTransform(angle));
        image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0); image.Freeze(); return image;
    }
    public static BitmapSource Thumbnail(string path) => Load(path).Thumbnail;
    /// <summary>A photo ready for the screen: its real size, plus small copies for the preview and the list.</summary>
    public sealed record LoadedPhoto(int PixelWidth, int PixelHeight, BitmapSource Preview, BitmapSource Thumbnail);
    private const int PreviewPx = 1000, KeepPhotos = 150;
    private static readonly Dictionary<(string, DateTime), (LoadedPhoto Photo, long Used)> Loaded = [];
    private static readonly Dictionary<string, BitmapSource> Previews = []; private static long _clock;

    /// <summary>Reads a photo once and keeps the small copies. Large JPEGs are decoded small, which is many times faster. Safe on any thread.</summary>
    public static LoadedPhoto Load(string path)
    {
        var key = (Path.GetFullPath(path), File.GetLastWriteTimeUtc(path));
        lock (Loaded) if (Loaded.TryGetValue(key, out var hit)) { Loaded[key] = (hit.Photo, ++_clock); return hit.Photo; }
        int w, h, angle = 0;
        using (var stream = File.OpenRead(path))
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; w = frame.PixelWidth; h = frame.PixelHeight; angle = ExifAngle(frame);
        }
        BitmapSource small;
        using (var stream = File.OpenRead(path))
        {
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.CreateOptions = BitmapCreateOptions.PreservePixelFormat; image.StreamSource = stream;
            if (Math.Max(w, h) > PreviewPx) { if (w >= h) image.DecodePixelWidth = PreviewPx; else image.DecodePixelHeight = PreviewPx; }
            image.EndInit(); small = image;
        }
        if (angle != 0) small = new TransformedBitmap(small, new RotateTransform(angle)); if (angle % 180 != 0) (w, h) = (h, w);
        small = Own(small, 1); var photo = new LoadedPhoto(w, h, small, Own(small, Math.Min(1, 160d / Math.Max(small.PixelWidth, small.PixelHeight))));
        lock (Loaded)
        {
            Loaded[key] = (photo, ++_clock);
            if (Loaded.Count > KeepPhotos) foreach (var old in Loaded.OrderBy(p => p.Value.Used).Take(KeepPhotos / 3).Select(p => p.Key).ToList()) Loaded.Remove(old);
        }
        return photo;
        // Copies the pixels, so nothing keeps the full-size image or the file alive.
        static BitmapSource Own(BitmapSource from, double scale)
        {
            if (scale < 1) from = new TransformedBitmap(from, new ScaleTransform(scale, scale)); var converted = new FormatConvertedBitmap(from, PixelFormats.Bgra32, null, 0); int stride = converted.PixelWidth * 4;
            var pixels = new byte[stride * converted.PixelHeight]; converted.CopyPixels(pixels, stride, 0); var own = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride); own.Freeze(); return own;
        }
    }
    private static int ExifAngle(BitmapFrame frame)
    {
        try { return frame.Metadata is BitmapMetadata meta && meta.GetQuery("/app1/ifd/{ushort=274}") is ushort orientation ? orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 } : 0; } catch { return 0; }
    }

    /// <summary>The same crop and adjustments as the print, at screen size. Kept until the photo's settings change. Screen thread only.</summary>
    public static BitmapSource PreviewCrop(PhotoItem item, double outWidthMm, double outHeightMm, bool autoRotate)
    {
        double w = autoRotate ? outHeightMm : outWidthMm, h = autoRotate ? outWidthMm : outHeightMm;
        var key = $"{item.SourcePath}|{File.GetLastWriteTimeUtc(item.SourcePath).Ticks}|{w:0.###}|{h:0.###}|{autoRotate}|{item.CropX:R}|{item.CropY:R}|{item.Zoom:R}|{item.Rotation}|{item.FitMode}|{System.Text.Json.JsonSerializer.Serialize(item.Adjust)}";
        if (Previews.TryGetValue(key, out var ready)) return ready;
        double scale = Math.Min(700 / Math.Max(w, h), 8); int pxW = Math.Max(8, (int)(w * scale)), pxH = Math.Max(8, (int)(h * scale));
        BitmapSource image = Finish(item, RenderCrop(item, Load(item.SourcePath).Preview, pxW, pxH), pxW, pxH); if (autoRotate) { image = new TransformedBitmap(image, new RotateTransform(90)); image.Freeze(); }
        if (Previews.Count >= 200) Previews.Clear(); return Previews[key] = image;
    }
    /// <summary>Crop files are overwritten per item, so WPF's per-path image cache must be bypassed.</summary>
    public static BitmapImage LoadFresh(string path)
    {
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        image.UriSource = new Uri(Path.GetFullPath(path)); image.EndInit(); image.Freeze(); return image;
    }
    public static string RenderCropJpeg(PhotoItem item, double outWidthMm, double outHeightMm, string tempDir, bool autoRotate=false)
    {
        double cropWidthMm=autoRotate?outHeightMm:outWidthMm, cropHeightMm=autoRotate?outWidthMm:outHeightMm;
        int pxW = Math.Clamp((int)Math.Round(cropWidthMm / 25.4 * 300), 8, 5000);
        int pxH = Math.Clamp((int)Math.Round(cropHeightMm / 25.4 * 300), 8, 5000);
        BitmapSource final = Finish(item, RenderCrop(item, Decode(item.SourcePath), pxW, pxH), pxW, pxH);
        if(autoRotate){final=new TransformedBitmap(final,new RotateTransform(90));final.Freeze();}
        Directory.CreateDirectory(tempDir); var file = Path.Combine(tempDir, item.Id + "_crop.jpg");
        using var output = File.Create(file); var encoder = new JpegBitmapEncoder { QualityLevel = 98 }; encoder.Frames.Add(BitmapFrame.Create(final)); encoder.Save(output); return file;
    }
    /// <summary>The cropped photo as premultiplied BGRA before adjustments. Areas the photo does not cover stay transparent.</summary>
    public static byte[] RenderCrop(PhotoItem item, BitmapSource source, int pxW, int pxH)
    {
        if (item.Rotation % 360 != 0) { source = new TransformedBitmap(source, new RotateTransform((item.Rotation % 360 + 360) % 360)); source.Freeze(); }
        double targetAspect = (double)pxW / pxH, visibleW, visibleH;
        if (targetAspect > (double)source.PixelWidth / source.PixelHeight) { visibleH = source.PixelWidth / targetAspect; visibleW = source.PixelWidth; }
        else { visibleW = source.PixelHeight * targetAspect; visibleH = source.PixelHeight; }
        visibleW /= Math.Max(1, item.Zoom); visibleH /= Math.Max(1, item.Zoom);
        double maxLeft = source.PixelWidth - visibleW, maxTop = source.PixelHeight - visibleH;
        double left = maxLeft * Math.Clamp(0.5 + item.CropX * 0.5, 0, 1);
        double top = maxTop * Math.Clamp(0.5 + item.CropY * 0.5, 0, 1);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, pxW, pxH)));
            if (item.FitMode)
            {
                double fit=Math.Min((double)pxW/source.PixelWidth,(double)pxH/source.PixelHeight),fw=source.PixelWidth*fit,fh=source.PixelHeight*fit;
                dc.DrawImage(source,new Rect((pxW-fw)/2,(pxH-fh)/2,fw,fh));
            }
            else dc.DrawImage(source, new Rect(-left * pxW / visibleW, -top * pxH / visibleH, source.PixelWidth * pxW / visibleW, source.PixelHeight * pxH / visibleH));
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
        var pixels = new byte[pxW * pxH * 4]; bitmap.CopyPixels(pixels, pxW * 4, 0); return pixels;
    }
    public static BitmapSource Finish(PhotoItem item, byte[] pixels, int pxW, int pxH)
    {
        item.Adjust.Apply(pixels);
        var image = BitmapSource.Create(pxW, pxH, 96, 96, PixelFormats.Bgr32, null, pixels, pxW * 4); image.Freeze(); return image;
    }
}
