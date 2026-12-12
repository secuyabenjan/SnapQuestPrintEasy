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
        try
        {
            if (image.Metadata is BitmapMetadata meta && meta.GetQuery("/app1/ifd/{ushort=274}") is ushort orientation)
            {
                var angle = orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
                if (angle != 0) image = new TransformedBitmap(image, new RotateTransform(angle));
            }
        }
        catch { /* Metadata is optional; decoder still produced a valid image. */ }
        image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0); image.Freeze(); return image;
    }
    public static BitmapSource Thumbnail(string path)
    {
        var source = Decode(path); var scale = Math.Min(160d / source.PixelWidth, 160d / source.PixelHeight);
        var thumb = new TransformedBitmap(source, new ScaleTransform(scale, scale)); thumb.Freeze(); return thumb;
    }
    public static string RenderCropJpeg(PhotoItem item, double outWidthMm, double outHeightMm, string tempDir, bool autoRotate=false)
    {
        double cropWidthMm=autoRotate?outHeightMm:outWidthMm, cropHeightMm=autoRotate?outWidthMm:outHeightMm;
        var source = Decode(item.SourcePath);
        if (item.Rotation % 360 != 0) { source = new TransformedBitmap(source, new RotateTransform((item.Rotation % 360 + 360) % 360)); source.Freeze(); }
        double targetAspect = cropWidthMm / cropHeightMm;
        double scale = Math.Max((double)source.PixelWidth * 0 + targetAspect / ((double)source.PixelWidth / source.PixelHeight), 1);
        double visibleW = source.PixelWidth / scale, visibleH = source.PixelHeight / scale;
        if (targetAspect > (double)source.PixelWidth / source.PixelHeight) { visibleH = source.PixelWidth / targetAspect; visibleW = source.PixelWidth; }
        else { visibleW = source.PixelHeight * targetAspect; visibleH = source.PixelHeight; }
        visibleW /= Math.Max(1, item.Zoom); visibleH /= Math.Max(1, item.Zoom);
        double maxLeft = source.PixelWidth - visibleW, maxTop = source.PixelHeight - visibleH;
        double left = maxLeft * Math.Clamp(0.5 + item.CropX * 0.5, 0, 1);
        double top = maxTop * Math.Clamp(0.5 + item.CropY * 0.5, 0, 1);
        int pxW = Math.Clamp((int)Math.Round(cropWidthMm / 25.4 * 300), 8, 5000);
        int pxH = Math.Clamp((int)Math.Round(cropHeightMm / 25.4 * 300), 8, 5000);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, pxW, pxH)));
            if (item.FitMode)
            {
                dc.DrawRectangle(Brushes.White,null,new Rect(0,0,pxW,pxH));
                double fit=Math.Min((double)pxW/source.PixelWidth,(double)pxH/source.PixelHeight),fw=source.PixelWidth*fit,fh=source.PixelHeight*fit;
                dc.DrawImage(source,new Rect((pxW-fw)/2,(pxH-fh)/2,fw,fh));
            }
            else dc.DrawImage(source, new Rect(-left * pxW / visibleW, -top * pxH / visibleH, source.PixelWidth * pxW / visibleW, source.PixelHeight * pxH / visibleH));
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(pxW, pxH, 96 * pxW / Math.Max(pxW, pxH), 96 * pxH / Math.Max(pxW, pxH), PixelFormats.Pbgra32);
        bitmap.Render(visual);
        BitmapSource final=bitmap;
        if(autoRotate){final=new TransformedBitmap(bitmap,new RotateTransform(90));final.Freeze();}
        Directory.CreateDirectory(tempDir); var file = Path.Combine(tempDir, item.Id + "_crop.jpg");
        using var output = File.Create(file); var encoder = new JpegBitmapEncoder { QualityLevel = 98 }; encoder.Frames.Add(BitmapFrame.Create(final)); encoder.Save(output); return file;
    }
}
