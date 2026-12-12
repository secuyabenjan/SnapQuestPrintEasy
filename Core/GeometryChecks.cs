namespace SnapQuestPhotoPrint.Core;

public sealed record GeometryCheck(string Name, bool Passed, string Detail);
public static class GeometryChecks
{
    public static List<GeometryCheck> Run()
    {
        var checks=new List<GeometryCheck>();
        var inchId=new PrintJob { ItemWidthMm=2*25.4,ItemHeightMm=2*25.4,PaperName="A4",PaperWidthMm=210,PaperHeightMm=297,Items=[new PhotoItem { SourcePath="test.jpg",PixelWidth=1200,PixelHeight=1200,Quantity=1 }] };
        var id=LayoutEngine.Pack(inchId); var ip=id.Placements.FirstOrDefault();
        checks.Add(new("2 × 2 inch trim geometry",ip is not null&&Math.Abs(ip.Width-50.8)<.0001&&Math.Abs(ip.Height-50.8)<.0001,$"expected 50.8 × 50.8 mm; got {ip?.Width:0.####} × {ip?.Height:0.####} mm"));
        foreach(var (n,w,h) in new[]{("4R",101.6,152.4),("5R",127d,177.8)})
        {
            var j=new PrintJob{ItemWidthMm=w,ItemHeightMm=h,PaperWidthMm=210,PaperHeightMm=297,CutMarks=false,Items=[new PhotoItem{SourcePath="test.jpg",PixelWidth=3000,PixelHeight=4500,Quantity=2}]};var l=LayoutEngine.Pack(j);
            checks.Add(new($"{n} exact finished dimensions",l.Placements.Count==2&&l.Placements.All(p=>Math.Abs(Math.Min(p.Width,p.Height)-w)<.001&&Math.Abs(Math.Max(p.Width,p.Height)-h)<.001),$"{l.Placements.Count} placements at {w:0.##} × {h:0.##} mm"));
        }
        var multi=new PrintJob{ItemWidthMm=35,ItemHeightMm=45,PaperWidthMm=100,PaperHeightMm=100,CutMarks=false,Items=[new PhotoItem{SourcePath="one.jpg",PixelWidth=900,PixelHeight=1200,Quantity=7},new PhotoItem{SourcePath="two.jpg",PixelWidth=900,PixelHeight=1200,Quantity=5}]};var ml=LayoutEngine.Pack(multi);
        checks.Add(new("Mixed multi-page quantities preserved",ml.TotalCopies==12&&ml.Placements.Select(p=>p.Item.Id).GroupBy(x=>x).All(g=>g.Count()==(g.Key==multi.Items[0].Id?7:5))&&ml.PageCount>1,$"12 requested, {ml.TotalCopies} placed across {ml.PageCount} pages"));
        var rows=new PrintJob{ItemWidthMm=90,ItemHeightMm=54,PaperWidthMm=210,PaperHeightMm=297,CutMarks=true,Items=[new PhotoItem{SourcePath="card.jpg",PixelWidth=1200,PixelHeight=800,Quantity=8}]};var rl=LayoutEngine.Pack(rows);
        checks.Add(new("Calling cards flow in aligned straight rows",rl.Placements.Count==8&&rl.Placements.GroupBy(p=>Math.Round(p.Y,3)).All(g=>g.Select(p=>p.X).SequenceEqual(g.Select(p=>p.X).OrderBy(x=>x))),$"8 card placements on {rl.PageCount} sheet(s)"));
        rows.MarginMm = 7.5;
        rows.GapMm = 10;
        rows.PrintPhotoBorder = true;
        var grid = LayoutEngine.Pack(rows);
        checks.Add(new("Margin and two-axis gap", grid.Placements.Count == 8 &&
            grid.Placements.Select((p,i) => p.X == 7.5 + i%2*100 && p.Y == 7.5 + i/2*64 &&
                p.Width == 90 && p.Height == 54).All(ok => ok), "Border preserves 90 × 54 mm trim"));
        rows.MarginMm = 4;
        checks.Add(new("Short mark margin blocked", LayoutEngine.Pack(rows).Errors.Count > 0, "4 mm"));
        rows.MarginMm = 5;
        rows.GapMm = 8;
        checks.Add(new("Short mark gap blocked", LayoutEngine.Pack(rows).Errors.Count > 0, "8 mm"));
        rows.CutMarks = false;
        rows.MarginMm = rows.GapMm = 0;
        rows.SetPaper(new PaperPreset("Test", 108, 180), true);
        var exact = LayoutEngine.Pack(rows);
        checks.Add(new("Edge to edge landscape", exact.Errors.Count == 0 && exact.TotalCopies == 8 &&
            exact.PageCount == 2 && rows.ItemWidthMm == 90, "Four cards per sheet"));
        var restored = System.Text.Json.JsonSerializer.Deserialize<PrintJob>(System.Text.Json.JsonSerializer.Serialize(rows))!;
        checks.Add(new("Job settings round trip", restored.PrintPhotoBorder && restored.Landscape &&
            restored.MarginMm == 0 && restored.GapMm == 0, "Saved sheet settings"));
        var ticket = new System.Printing.PrintTicket();
        rows.ApplyPaper(ticket);
        checks.Add(new("Windows landscape ticket", ticket.PageOrientation == System.Printing.PageOrientation.Landscape &&
            Math.Abs(ticket.PageMediaSize!.Width!.Value * 25.4 / 96 - 108) < .01 &&
            Math.Abs(ticket.PageMediaSize.Height!.Value * 25.4 / 96 - 180) < .01, "108 × 180 mm media rotated once"));
        checks.AddRange(ProfileChecks.Run());
        checks.AddRange(TemplateChecks.Run());
        checks.AddRange(AdjustChecks.Run());
        checks.AddRange(CutLineChecks.Run());
        checks.AddRange(PrintSettingsChecks.Run());
        return checks;
    }
}
