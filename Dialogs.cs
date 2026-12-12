using SnapQuestPhotoPrint.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapQuestPhotoPrint;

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
        var note=new TextBlock{Text="Saved sizes and papers can also be used in sheet templates.",TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(112,123,139)),FontSize=11,Margin=new Thickness(0,8,0,12)};p.Children.Add(note);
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
