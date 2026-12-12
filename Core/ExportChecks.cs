namespace SnapQuestPhotoPrint.Core;

public static class ExportChecks
{
    public static List<GeometryCheck> Run(string output,string basePath)
    {
        var checks=GeometryChecks.Run(); var samples=Path.Combine(basePath,"Samples"); var img1=Path.Combine(samples,"sample-portrait.jpg"); var img2=Path.Combine(samples,"sample-landscape.jpg");
        try
        {
            var a=ImagePipeline.Decode(img1); var b=ImagePipeline.Decode(img2);
            checks.Add(new("JPEG sample decode",a.PixelWidth==1200&&b.PixelWidth==1800,$"decoded {a.PixelWidth} × {a.PixelHeight} and {b.PixelWidth} × {b.PixelHeight} px"));
            checks.Add(CropFillsFrame(img2,output));
            var job=new PrintJob{Name="Export validation",PaperName="A4",PaperWidthMm=210,PaperHeightMm=297,CutMarks=true,Items=[
                new(){SourcePath=img1,PixelWidth=a.PixelWidth,PixelHeight=a.PixelHeight,Quantity=1,FinishedWidthMm=50.8,FinishedHeightMm=50.8},
                new(){SourcePath=img2,PixelWidth=b.PixelWidth,PixelHeight=b.PixelHeight,Quantity=2,FinishedWidthMm=90,FinishedHeightMm=54},
                new(){SourcePath=img2,PixelWidth=b.PixelWidth,PixelHeight=b.PixelHeight,Quantity=1,FinishedWidthMm=101.6,FinishedHeightMm=152.4}]};
            var layout=LayoutEngine.Pack(job); checks.Add(new("Mixed-size export layout complete",layout.Errors.Count==0&&layout.TotalCopies==4&&layout.PageCount==1,$"{layout.TotalCopies} items on {layout.PageCount} sheet(s); {layout.Errors.Count} geometry errors"));
            if(layout.Errors.Count==0)
            {
                var pdf=Path.Combine(output,"mixed-size-proof.pdf"); PdfExporter.Write(job,layout,pdf,Path.Combine(output,"crop-cache"));
                var pdfText=System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf));
                checks.Add(new("PDF page uses exact A4 MediaBox",pdfText.Contains("/MediaBox [0 0 595.2756 841.8898]")||pdfText.Contains("/MediaBox [0 0 595.2756 841.8897]"),"expected 210 × 297 mm (595.2756 × 841.8898 pt) page size"));
                checks.Add(new("PDF page drawing is readable",!pdfText.Contains("obj\n /Length")&&pdfText.Contains("obj\n<< /Length"),"page streams have a valid header"));
                checks.AddRange(ProfileChecks.Output(job,layout,output,Path.Combine(output,"crop-cache")));
            }
            job.SetPaper(new PaperPreset("Letter", 215.9, 279.4), true);
            job.CutMarks = false;
            foreach (bool border in new[] { false, true })
            {
                job.PrintPhotoBorder = border;
                var sheet = LayoutEngine.Pack(job);
                var path = Path.Combine(output, $"letter-border-{border}.pdf");
                var cache = Path.Combine(output, "crop-cache");
                PdfExporter.Write(job, sheet, path, cache);
                var data = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path));
                int expected = border ? 4 : 0;
                checks.Add(new($"Landscape Letter PDF border {border}", data.Contains("/MediaBox [0 0 792 612]") &&
                    data.Split(" re S Q").Length - 1 == expected, "11 × 8.5 inches"));
                var pages = MainWindow.BuildPrintPages(job, sheet, cache);
                var strokes = pages.SelectMany(v => v.Drawing.Children).OfType<System.Windows.Media.GeometryDrawing>()
                    .Count(d => d.Pen != null);
                checks.Add(new($"Native border {border}", strokes == expected && pages.All(v =>
                    Math.Abs(v.Drawing.Bounds.Width - 1056) < .01 && Math.Abs(v.Drawing.Bounds.Height - 816) < .01),
                    $"{strokes} borders on landscape Letter"));
            }
            checks.AddRange(TemplateChecks.Output(img1,img2,output,Path.Combine(output,"crop-cache")));
            checks.AddRange(AdjustChecks.Output(img2,output,Path.Combine(output,"crop-cache")));
            checks.AddRange(PrintSettingsChecks.Output(img1,img2,output,Path.Combine(output,"crop-cache")));
            checks.AddRange(CutLineChecks.Output(img2,output,Path.Combine(output,"crop-cache")));
            var calibration=Path.Combine(output,"calibration-proof.pdf");PdfExporter.WriteCalibration(210,297,calibration);
            checks.Add(new("Calibration proof exported",File.Exists(calibration)&&new FileInfo(calibration).Length>300,"includes 100 mm references and Actual size / 100% text"));
        }
        catch(Exception ex){checks.Add(new("PDF export workflow",false,ex.ToString()));}
        return checks;
    }
    private static GeometryCheck CropFillsFrame(string photo,string output)
    {
        bool ok=true;
        foreach(var (w,h,turn) in new[]{(90d,54d,false),(101.6,152.4,false),(101.6,152.4,true),(50.8,50.8,false)})
        {
            var crop=ImagePipeline.Decode(ImagePipeline.RenderCropJpeg(new PhotoItem{SourcePath=photo},w,h,Path.Combine(output,"crop-cache"),turn));
            foreach(var (x,y) in new[]{(4,4),(crop.PixelWidth-5,4),(4,crop.PixelHeight-5),(crop.PixelWidth-5,crop.PixelHeight-5)})
            {var px=new byte[4];crop.CopyPixels(new System.Windows.Int32Rect(x,y,1,1),px,4,0);ok&=px[0]+px[1]+px[2]>30;}
        }
        return new("Photo fills the whole frame",ok,"No black band on wide, tall or turned photos");
    }
}
