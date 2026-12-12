using SnapQuestPhotoPrint.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint;

internal sealed class CropWindow : Window
{
    public PhotoItem Item { get; }
    private readonly StackPanel _root=new(){Margin=new Thickness(22)};
    private readonly Image _preview = new() { Width=420, Height=330, Stretch=Stretch.Uniform };
    private readonly Slider _zoom, _cx, _cy;
    private readonly CheckBox _fit=new(){Content="Fit entire image and show white borders when aspect ratios differ",Margin=new Thickness(0,8,0,2)};
    private readonly double _outW,_outH;
    private readonly string _tmp=Path.Combine(Path.GetTempPath(),"SnapQuestPhotoPrint","crop-dialog");
    public CropWindow(PhotoItem original)
    {
        Item=System.Text.Json.JsonSerializer.Deserialize<PhotoItem>(System.Text.Json.JsonSerializer.Serialize(original))!;
        _outW=Item.FinishedWidthMm>0?Item.FinishedWidthMm:50.8;_outH=Item.FinishedHeightMm>0?Item.FinishedHeightMm:50.8;_fit.IsChecked=Item.FitMode;
        Title="Adjust crop · "+original.Name; Width=600; Height=620; WindowStartupLocation=WindowStartupLocation.CenterOwner; ResizeMode=ResizeMode.NoResize; Background=Brushes.White;
        _zoom=Slider(1,3,Item.Zoom); _cx=Slider(-1,1,Item.CropX); _cy=Slider(-1,1,Item.CropY);
        var root=_root;
        root.Children.Add(new TextBlock { Text="CROP PREVIEW", FontWeight=FontWeights.Bold, Foreground=Brushes.DimGray, Margin=new Thickness(0,0,0,8) });
        var box=new Border { Width=420,Height=330,Background=new SolidColorBrush(Color.FromRgb(241,244,247)),BorderBrush=new SolidColorBrush(Color.FromRgb(219,225,233)),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Center,Child=_preview}; root.Children.Add(box);
        AddRow("Zoom",_zoom); AddRow("Horizontal position",_cx); AddRow("Vertical position",_cy);
        _fit.Checked+=ChangedFit;_fit.Unchecked+=ChangedFit;root.Children.Add(_fit);
        var rotate=new Button { Content=$"Rotate 90° · current {Item.Rotation}°", HorizontalAlignment=HorizontalAlignment.Left, Margin=new Thickness(0,8,0,8) };
        rotate.Click+=(s,e)=>{Item.Rotation=(Item.Rotation+90)%360;rotate.Content=$"Rotate 90° · current {Item.Rotation}°";Update();}; root.Children.Add(rotate);
        root.Children.Add(new TextBlock { Text="Fill mode crops to the finished aspect ratio. Source file remains untouched.",Foreground=new SolidColorBrush(Color.FromRgb(110,122,139)),FontSize=11,Margin=new Thickness(0,4,0,12) });
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var cancel=new Button { Content="Cancel" };cancel.Click+=(s,e)=>{DialogResult=false;};var ok=new Button { Content="Apply crop",Background=new SolidColorBrush(Color.FromRgb(23,59,43)),Foreground=Brushes.White };ok.Click+=(s,e)=>{Item.Zoom=_zoom.Value;Item.CropX=_cx.Value;Item.CropY=_cy.Value;Item.FitMode=_fit.IsChecked==true;DialogResult=true;};buttons.Children.Add(cancel);buttons.Children.Add(ok);root.Children.Add(buttons);Content=root;
        _zoom.ValueChanged+=Changed;_cx.ValueChanged+=Changed;_cy.ValueChanged+=Changed;Update();
    }
    private static Slider Slider(double min,double max,double value)=>new(){Minimum=min,Maximum=max,Value=Math.Clamp(value,min,max),TickFrequency=.1,IsSnapToTickEnabled=false};
    private void AddRow(string label,Slider slider){var g=new Grid{Margin=new Thickness(0,5,0,0)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(145)});g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(42)});g.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,FontSize=12});Grid.SetColumn(slider,1);g.Children.Add(slider);var val=new TextBlock{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetColumn(val,2);g.Children.Add(val);slider.ValueChanged+=(s,e)=>val.Text=slider.Value.ToString("0.0");val.Text=slider.Value.ToString("0.0");_root.Children.Add(g);}
    private void Changed(object? sender,RoutedPropertyChangedEventArgs<double> e)=>Update();
    private void ChangedFit(object sender,RoutedEventArgs e)=>Update();
    private void Update(){try{Item.Zoom=_zoom.Value;Item.CropX=_cx.Value;Item.CropY=_cy.Value;Item.FitMode=_fit.IsChecked==true;var path=ImagePipeline.RenderCropJpeg(Item,_outW,_outH,_tmp);var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.UriSource=new Uri(path);b.EndInit();b.Freeze();_preview.Source=b;}catch{}}
}

internal sealed class TextPromptWindow : Window
{
    private readonly TextBox _box;
    public string Value=>_box.Text;
    public TextPromptWindow(string title,string label,string initial)
    {
        Title=title;Width=390;Height=170;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var p=new StackPanel{Margin=new Thickness(18)};p.Children.Add(new TextBlock{Text=label});_box=new TextBox{Text=initial,Margin=new Thickness(0,8,0,12)};p.Children.Add(_box);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var c=new Button{Content="Cancel"};c.Click+=(s,e)=>DialogResult=false;var ok=new Button{Content="Save",IsDefault=true};ok.Click+=(s,e)=>{if(!string.IsNullOrWhiteSpace(_box.Text))DialogResult=true;};row.Children.Add(c);row.Children.Add(ok);p.Children.Add(row);Content=p;Loaded+=(s,e)=>{_box.Focus();_box.SelectAll();};
    }
}

internal sealed class ChoiceWindow : Window
{
    private readonly ListBox _list;
    public int SelectedIndex=>_list.SelectedIndex;
    public bool Duplicate {get;private set;}
    public ChoiceWindow(string title,List<string> choices)
    {
        Title=title;Width=550;Height=430;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var p=new DockPanel{Margin=new Thickness(16)};_list=new ListBox{ItemsSource=choices,SelectedIndex=0};DockPanel.SetDock(_list,Dock.Top);p.Children.Add(_list);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(row,Dock.Bottom);
        var cancel=new Button{Content="Cancel"};cancel.Click+=(s,e)=>DialogResult=false;var open=new Button{Content="Open"};open.Click+=(s,e)=>{Duplicate=false;DialogResult=true;};var dup=new Button{Content="Duplicate"};dup.Click+=(s,e)=>{Duplicate=true;DialogResult=true;};row.Children.Add(cancel);row.Children.Add(open);row.Children.Add(dup);p.Children.Add(row);Content=p;
    }
}

internal sealed class AdvancedWindow : Window
{
    private readonly StackPanel _root=new(){Margin=new Thickness(20)};
    private readonly TextBox _presetName=new(),_pw=new(),_ph=new(),_paperName=new(),_paperW=new(),_paperH=new();
    private readonly CheckBox _savePaper=new(){Content="Save paper only (keep photo sizes)"};
    public SizePreset? Preset {get;private set;} public PaperPreset? Paper {get;private set;}
    public AdvancedWindow(List<SizePreset> presets,List<PaperPreset> papers)
    {
        Title="Advanced · reusable sizes and paper";Width=470;Height=520;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var p=_root;p.Children.Add(new TextBlock{Text="SAVE FINISHED SIZE PRESET",FontWeight=FontWeights.Bold,Foreground=Brushes.DimGray});
        Add("Preset name",_presetName,"My custom size");Add("Finished width (mm)",_pw,"90");Add("Finished height (mm)",_ph,"54");
        p.Children.Add(new Separator{Margin=new Thickness(0,15,0,12)});p.Children.Add(new TextBlock{Text="CUSTOM PAPER",FontWeight=FontWeights.Bold,Foreground=Brushes.DimGray});
        Add("Paper name",_paperName,"Custom paper");Add("Paper width (mm)",_paperW,"210");Add("Paper height (mm)",_paperH,"297");p.Children.Add(_savePaper);
        var note=new TextBlock{Text="First release supports automatic row packing. Fixed-position template editing and saved printer calibration profiles are planned for the next milestone.",TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(112,123,139)),FontSize=11,Margin=new Thickness(0,8,0,12)};p.Children.Add(note);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var c=new Button{Content="Cancel"};c.Click+=(s,e)=>DialogResult=false;var ok=new Button{Content="Save settings"};ok.Click+=(s,e)=>Save();row.Children.Add(c);row.Children.Add(ok);p.Children.Add(row);
        Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
    private void Add(string label,TextBox box,string value){box.Text=value;var g=new StackPanel{Margin=new Thickness(0,7,0,0)};g.Children.Add(new TextBlock{Text=label,FontSize=11});g.Children.Add(box);_root.Children.Add(g);}
    private void Save()
    {
        bool paper = _savePaper.IsChecked == true;
        string name = (paper ? _paperName : _presetName).Text.Trim();
        if (name.Length == 0 || !double.TryParse((paper ? _paperW : _pw).Text, out double w)
            || !double.TryParse((paper ? _paperH : _ph).Text, out double h)
            || !double.IsFinite(w) || !double.IsFinite(h) || w < 1 || h < 1)
        {
            MessageBox.Show(this, "Enter a name and dimensions of at least 1 mm.");
            return;
        }
        if (paper) Paper = new PaperPreset(name, w, h);
        else Preset = new SizePreset(name, w, h);
        DialogResult = true;
    }
}
