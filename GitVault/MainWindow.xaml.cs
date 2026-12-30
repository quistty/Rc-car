using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
namespace GitVault;
public partial class MainWindow : Window
{
    static readonly string ConfigPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GitVault","settings.json");
    VaultSettings settings=VaultSettings.Default;
    GitService? git;
    List<FileRow> all=new();
    string folder="";
    bool busy;
    int historyGeneration;
    public MainWindow() {
        InitializeComponent();
        try {if(File.Exists(ConfigPath))settings=JsonSerializer.Deserialize<VaultSettings>(File.ReadAllText(ConfigPath))??settings;}catch{}
        Loaded+=async (_,_)=> {if(string.IsNullOrWhiteSpace(settings.Repository)) Settings_Click(this,new RoutedEventArgs()); else {await Execute(Refresh,"Ready");}};
    }
    async Task Execute(Func<Task> operation,string success) {
        if(busy)return;
        busy=true;Toolbar.IsEnabled=false;FilesGrid.IsEnabled=false;HistoryGrid.IsEnabled=false;FolderTree.IsEnabled=false;
        StatusLabel.Text="Working…";
        try {await operation();StatusLabel.Text=success+" · "+DateTime.Now.ToString("HH:mm:ss");}
        catch(Exception e){StatusLabel.Text="Operation failed — refresh to verify current state";MessageBox.Show(this,e.Message,"GitVault",MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally {busy=false;Toolbar.IsEnabled=true;FilesGrid.IsEnabled=true;HistoryGrid.IsEnabled=true;FolderTree.IsEnabled=true;}
    }
    GitService Service => git??throw new InvalidOperationException("Save repository settings and refresh the branch.");
    string[] Selected()=>FilesGrid.SelectedItems.Cast<FileRow>().Select(f=>f.Path).ToArray();
    string[] RequireSelection(){var a=Selected();if(a.Length==0)throw new InvalidOperationException("Select at least one file.");return a;}
    bool Confirm(string msg)=>MessageBox.Show(this,msg,"GitVault",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes;
    async Task Refresh() {
        var session=new GitService(settings);
        historyGeneration++;
        FolderTree.Items.Clear();
        FilesGrid.ItemsSource=null;
        HistoryGrid.ItemsSource=null;
        all.Clear();
        ProjectLabel.Text="Loading branch...";
        git=null;
        try {
            await session.Fetch(message=>MessageBox.Show(this,message,"Publish branch",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes);
        } finally {
            ProjectLabel.Text=session.Branch.Length==0?"No active branch":session.Branch;
        }
        git=session;
        all=await Service.List();
        ProjectLabel.Text=Path.GetFileName(settings.Repository.TrimEnd('\\','/'))+"  /  "+Service.Branch;
        var root=new TreeViewItem{Header=Path.GetFileName(settings.Repository.TrimEnd('\\','/')),Tag="",IsExpanded=true};
        var nodes=new Dictionary<string,TreeViewItem>{{"",root}};
        foreach(var f in all){
            var pieces=f.Path.Split('/');string prefix="";
            for(int i=0;i<pieces.Length-1;i++){
                string next=prefix==""?pieces[i]:prefix+"/"+pieces[i];
                if(!nodes.ContainsKey(next)){var item=new TreeViewItem{Header=pieces[i],Tag=next};nodes[next]=item;nodes[prefix].Items.Add(item);}prefix=next;
            }
        }
        FolderTree.Items.Clear();FolderTree.Items.Add(root);
        if(!nodes.ContainsKey(folder))folder="";
        var selected=nodes[folder];selected.IsSelected=true;
        ShowFolder();
    }
    void ShowFolder(){
        Breadcrumb.Text=folder==""?"Files":folder.Replace("/","  /  ");
        FilesGrid.ItemsSource=all.Where(f=>((f.Path.Contains('/')?f.Path[..f.Path.LastIndexOf('/')]:"")==folder)).ToList();
        HistoryGrid.ItemsSource=null;HistoryLabel.Text="Select a file";historyGeneration++;
    }
    void Folder_Changed(object sender,RoutedPropertyChangedEventArgs<object> e){if(e.NewValue is TreeViewItem i&&i.Tag is string p){folder=p;ShowFolder();}}
    async void Settings_Click(object sender,RoutedEventArgs e){
        if(busy)return;
        var dlg=new SettingsDialog(settings){Owner=this};
        if(dlg.ShowDialog()!=true)return;
        historyGeneration++;
        FolderTree.Items.Clear();
        FilesGrid.ItemsSource=null;
        HistoryGrid.ItemsSource=null;
        settings=dlg.Result;git=new(settings);folder="";
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);File.WriteAllText(ConfigPath,JsonSerializer.Serialize(settings,new JsonSerializerOptions{WriteIndented=true}));
        await Execute(async()=>{if(dlg.Configure)await Service.ConfigureExtensions();await Refresh();},"Repository loaded");
    }
    async void Refresh_Click(object sender,RoutedEventArgs e)=>await Execute(Refresh,"Refreshed");
    async void Latest_Click(object sender,RoutedEventArgs e)=>await Execute(async()=>{await Service.Latest();await Refresh();},"Latest retrieved");
    async void Checkout_Click(object sender,RoutedEventArgs e)=>await Execute(async()=>{await Service.Checkout(RequireSelection());await Refresh();},"Checked out");
    async void Checkin_Click(object sender,RoutedEventArgs e){
        if(busy)return;var paths=Selected();if(paths.Length==0)return;
        var prompt=new CommentDialog(){Owner=this};
        if(prompt.ShowDialog()!=true)return;
        await Execute(async()=>{await Service.Checkin(paths,prompt.Comment);await Refresh();},"Checked in");
    }
    async void Cancel_Click(object sender,RoutedEventArgs e){
        if(busy)return;var paths=Selected();if(paths.Length==0||!Confirm("Discard uncommitted changes to the selected checked-out files and release your locks? A recovery copy will be saved in .git/GitVaultBackups."))return;
        await Execute(async()=>{await Service.Cancel(paths);await Refresh();},"Checkout cancelled");
    }
    void Open_Click(object sender,RoutedEventArgs e){
        if(busy||FilesGrid.SelectedItem is not FileRow f||!f.Exists)return;
        try{Process.Start(new ProcessStartInfo(Service.Abs(f.Path)){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    async void Files_SelectionChanged(object sender,SelectionChangedEventArgs e){
        int generation=++historyGeneration;HistoryGrid.ItemsSource=null;
        if(busy||FilesGrid.SelectedItem is not FileRow f){HistoryLabel.Text="Select a file";return;}
        HistoryLabel.Text=f.Path;
        try{var history=await Service.History(f.Path);if(generation==historyGeneration)HistoryGrid.ItemsSource=history;}
        catch(Exception ex){if(generation==historyGeneration)HistoryLabel.Text="History unavailable: "+ex.Message;}
    }
    async void Export_Click(object sender,RoutedEventArgs e){
        if(busy||HistoryGrid.SelectedItem is not Revision r)return;
        var dialog=new SaveFileDialog{FileName=Path.GetFileNameWithoutExtension(r.Path)+$"-v{r.Number}"+Path.GetExtension(r.Path),InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)};
        if(dialog.ShowDialog(this)!=true)return;
        var root=Path.GetFullPath(settings.Repository).TrimEnd('\\','/')+Path.DirectorySeparatorChar;
        if(Path.GetFullPath(dialog.FileName).StartsWith(root,StringComparison.OrdinalIgnoreCase)){MessageBox.Show(this,"Export outside the repository to avoid replacing project files.");return;}
        await Execute(async()=>{await Service.Export(r,dialog.FileName);},"Version exported");
    }
    async void Restore_Click(object sender,RoutedEventArgs e){
        if(busy||HistoryGrid.SelectedItem is not Revision r)return;
        if(!Confirm($"Restore version {r.Number} of {r.Path} as a new checked-in revision? Existing uncommitted changes must be clear."))return;
        await Execute(async()=>{
            await Service.Restore(r);
            await Refresh();
        },"Version restored");
    }
}
public class ScrollableDialog : Window
{
    protected StackPanel Fields { get; } = new() { Margin = new Thickness(20,12,20,0) };
    protected WrapPanel Actions { get; } = new() { HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(12,8,12,12) };

    protected ScrollableDialog(double width, double height) {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        MinWidth = 320;
        MinHeight = 220;
        Width = Math.Min(width, SystemParameters.WorkArea.Width);
        Height = Math.Min(height, SystemParameters.WorkArea.Height);
        var layout = new DockPanel();
        DockPanel.SetDock(Actions, Dock.Bottom);
        layout.Children.Add(Actions);
        layout.Children.Add(new ScrollViewer {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = Fields
        });
        Content = layout;
    }
    protected void AddCancel() {
        Actions.Children.Add(new Button { Content="Cancel", IsCancel=true });
    }
}
public sealed class SettingsDialog : ScrollableDialog
{
    readonly TextBox repo=new(),git=new(),remote=new(),ext=new();
    public VaultSettings Result {get;private set;}
    public bool Configure {get;private set;}
    public SettingsDialog(VaultSettings s) : base(640,640) {
        Result=s;Title="GitVault — Settings";
        var panel=Fields;
        panel.Children.Add(new TextBlock{Text="Repository settings",FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,18)});
        void Field(string label,TextBox box,string value){panel.Children.Add(new TextBlock{Text=label,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,4)});box.Text=value;box.Padding=new Thickness(8);panel.Children.Add(box);}
        Field("Repository root",repo,s.Repository);
        var browse=new Button{Content="Browse…",HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,5,0,4)};
        browse.Click+=(_,_)=>{var d=new OpenFolderDialog{Title="Select Git repository root"};if(d.ShowDialog(this)==true)repo.Text=d.FolderName;};panel.Children.Add(browse);
        Field("Git executable (PATH name or absolute path)",git,s.Git);Field("Remote",remote,s.Remote);Field("Lockable extensions (semicolon-separated)",ext,s.Extensions);
        panel.Children.Add(new TextBlock{Text="GitVault follows the checked-out branch. Configure & Save updates .gitattributes and commits/pushes it to the remote. Use only on a clean, synchronized repository.",TextWrapping=TextWrapping.Wrap,Foreground=System.Windows.Media.Brushes.DimGray,Margin=new Thickness(0,12,0,12)});
        var buttons=Actions;
        void Save(bool configure){if(!Directory.Exists(repo.Text.Trim())||string.IsNullOrWhiteSpace(git.Text)||string.IsNullOrWhiteSpace(remote.Text)){MessageBox.Show(this,"Enter a valid repository and Git settings.");return;}Result=new(repo.Text.Trim(),git.Text.Trim(),remote.Text.Trim(),ext.Text.Trim());Configure=configure;DialogResult=true;}
        var apply=new Button{Content="Configure & Save"};apply.Click+=(_,_)=>Save(true);buttons.Children.Add(apply);
        var save=new Button{Content="Save settings"};save.Click+=(_,_)=>Save(false);buttons.Children.Add(save);
        AddCancel();
    }
}
public sealed class CommentDialog : ScrollableDialog {
    readonly TextBox text=new();
    public string Comment=>text.Text;
    public CommentDialog() : base(480,260) {
        Title="Check in files";
        var panel=Fields;panel.Children.Add(new TextBlock{Text="Check-in comment (optional)",FontWeight=FontWeights.SemiBold});text.MinHeight=90;text.AcceptsReturn=true;text.TextWrapping=TextWrapping.Wrap;text.Margin=new Thickness(0,10,0,15);panel.Children.Add(text);
        var btn=new Button{Content="Commit, push & unlock",HorizontalAlignment=HorizontalAlignment.Right,Background=System.Windows.Media.Brushes.White};btn.Click+=(_,_)=>DialogResult=true;Actions.Children.Add(btn);
        AddCancel();
    }
}
