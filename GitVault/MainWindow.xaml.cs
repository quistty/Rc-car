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
    readonly Dictionary<string,TreeViewItem> nodes=new();
    readonly Stack<string> back=new(), forward=new();
    bool navigating;
    bool busy;
    int historyGeneration;
    public MainWindow() {
        InitializeComponent();
        try {if(File.Exists(ConfigPath))settings=JsonSerializer.Deserialize<VaultSettings>(File.ReadAllText(ConfigPath))??settings;}catch{}
        Loaded+=async (_,_)=> {if(string.IsNullOrWhiteSpace(settings.Repository)) Settings_Click(this,new RoutedEventArgs()); else {await Execute(Refresh,"Ready");}};
    }
    async Task Execute(Func<Task> operation,string success) {
        if(busy)return;
        SetBusy(true);
        StatusLabel.Text="Working…";
        try {await operation();StatusLabel.Text=success+" · "+DateTime.Now.ToString("HH:mm:ss");}
        catch(Exception e){StatusLabel.Text="Operation failed — refresh to verify current state";MessageBox.Show(this,e.Message,"GitVault",MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally {SetBusy(false);}
    }
    void SetBusy(bool value){
        busy=value;
        SettingsButton.IsEnabled=Navigation.IsEnabled=Toolbar.IsEnabled=FilesGrid.IsEnabled=
            HistoryGrid.IsEnabled=FolderTree.IsEnabled=!busy;
        Progress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        UpdateActions();
    }
    void UpdateActions(){
        var rows=SelectedRows();
        CheckoutButton.IsEnabled=!busy && rows.Length>0;
        CancelButton.IsEnabled=!busy && rows.Length>0 && rows.All(r=>!r.IsFolder && r.Mine);
        CheckinButton.IsEnabled=!busy && git!=null && rows.All(r=>!r.IsFolder);
        CheckinButton.Content=rows.Length==0?"Check In All":"Check In";
        RevisionActions.IsEnabled=!busy && HistoryGrid.SelectedItem is Revision;
        int count=FilesGrid.Items.Count;
        int selected=FilesGrid.SelectedItems.Count;
        ItemCount.Text=(count==1?"1 item":$"{count} items")+(selected>0?$"   ·   {selected} selected":"");
    }
    GitService Service => git??throw new InvalidOperationException("Save repository settings and refresh the branch.");
    FileRow[] SelectedRows()=>FilesGrid.SelectedItems.Cast<FileRow>().ToArray();
    bool Confirm(string msg)=>MessageBox.Show(this,msg,"GitVault",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes;
    async Task Refresh() {
        var session=new GitService(settings);
        historyGeneration++;
        ClearBrowser();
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
        BuildTree();
    }
    void BuildTree(){
        var root=new TreeViewItem{Header=Path.GetFileName(settings.Repository.TrimEnd('\\','/')),Tag="",IsExpanded=true};
        nodes.Add("",root);
        foreach(var path in Service.Folders.OrderBy(p=>p,StringComparer.OrdinalIgnoreCase)){
            var pieces=path.Split('/');string prefix="";
            for(int i=0;i<pieces.Length;i++){
                string next=prefix==""?pieces[i]:prefix+"/"+pieces[i];
                if(!nodes.ContainsKey(next)){var item=new TreeViewItem{Header=pieces[i],Tag=next};nodes[next]=item;nodes[prefix].Items.Add(item);}prefix=next;
            }
        }
        FolderTree.Items.Clear();FolderTree.Items.Add(root);
        if(!nodes.ContainsKey(folder))folder="";
        Navigate(folder,false);
    }

    void ClearBrowser(){
        nodes.Clear();
        FolderTree.Items.Clear();
        FilesGrid.ItemsSource=null;
        HistoryGrid.ItemsSource=null;
        HistoryLabel.Text="Select a file";
        all.Clear();
        Breadcrumb.Children.Clear();
        ItemCount.Text="";
        EmptyLabel.Visibility=Visibility.Collapsed;
        BackButton.IsEnabled=ForwardButton.IsEnabled=UpButton.IsEnabled=false;
    }

    static string ParentPath(string path){
        int slash=path.LastIndexOf('/');
        return slash<0?"":path[..slash];
    }

    void Navigate(string path,bool remember=true){
        if(navigating || !nodes.TryGetValue(path,out var node))return;
        if(remember && folder!=path){
            back.Push(folder);
            forward.Clear();
        }
        if(folder!=path)Filter.Clear();
        folder=path;
        navigating=true;
        try {
            for(var parent=node.Parent as TreeViewItem;parent!=null;parent=parent.Parent as TreeViewItem)
                parent.IsExpanded=true;
            node.IsSelected=true;
            node.BringIntoView();
        } finally { navigating=false; }

        Breadcrumb.Children.Clear();
        AddCrumb("");
        string prefix="";
        if(folder.Length>0)foreach(var part in folder.Split('/')){
            prefix=prefix.Length==0?part:prefix+"/"+part;
            AddCrumb(prefix);
        }
        PathScroll.ScrollToRightEnd();
        BackButton.IsEnabled=HasDestination(back);
        ForwardButton.IsEnabled=HasDestination(forward);
        UpButton.IsEnabled=folder.Length>0;
        ShowFiles();
    }
    void ShowFiles(){
        var query=Filter.Text.Trim();
        var folders=nodes.Keys.Where(p=>p.Length>0 && ParentPath(p)==folder)
            .Select(p=>new FileRow(p,Path.GetFileName(p),"","#526273","","","","Folder","","",false,false,false,false,false,false,true));
        var files=folders.Concat(all.Where(f=>ParentPath(f.Path)==folder))
            .Where(f=>f.Name.Contains(query,StringComparison.OrdinalIgnoreCase)).ToList();
        FilesGrid.UnselectAll();
        FilesGrid.ItemsSource=files;
        EmptyLabel.Visibility=files.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyLabel.Text=query.Length>0?"No matching items in this folder":"No lockable files in this folder.";
        HistoryGrid.ItemsSource=null;
        HistoryLabel.Text="Select a file to see its versions";
        historyGeneration++;
        UpdateActions();
    }
    void Filter_Changed(object sender,TextChangedEventArgs e){
        Hint.Visibility=Filter.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(nodes.Count>0)ShowFiles();
    }
    void ClearFilter_Click(object sender,RoutedEventArgs e){
        Filter.Clear();
        Filter.Focus();
    }
    void Revision_Changed(object sender,SelectionChangedEventArgs e)=>UpdateActions();
    void Row_DoubleClick(object sender,MouseButtonEventArgs e){
        if(e.ChangedButton==MouseButton.Left && sender is DataGridRow row && row.Item==FilesGrid.SelectedItem)
            Open_Click(sender,e);
    }
    void Files_KeyDown(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter && FilesGrid.SelectedItems.Count==1){
            e.Handled=true;
            Open_Click(sender,e);
        }
    }

    void AddCrumb(string path){
        if(path!="")Breadcrumb.Children.Add(new TextBlock{Text="›",VerticalAlignment=VerticalAlignment.Center});
        var button=new Button{Content=new TextBlock{Text=(string)nodes[path].Header},
            Style=(Style)FindResource("PathButton"),ToolTip=path==""?settings.Repository:path};
        button.Click+=(_,_)=>Navigate(path);
        Breadcrumb.Children.Add(button);
    }

    bool HasDestination(Stack<string> stack){
        while(stack.TryPeek(out var path) && (path==folder || !nodes.ContainsKey(path)))stack.Pop();
        return stack.Count>0;
    }

    void Travel(Stack<string> from,Stack<string> to){
        if(!HasDestination(from))return;
        to.Push(folder);
        Navigate(from.Pop(),false);
    }
    void Back_Click(object sender,RoutedEventArgs e)=>Travel(back,forward);
    void Forward_Click(object sender,RoutedEventArgs e)=>Travel(forward,back);
    void Up_Click(object sender,RoutedEventArgs e){if(folder!="")Navigate(ParentPath(folder));}
    void Navigation_KeyDown(object sender,KeyEventArgs e){
        if(busy)return;
        if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){
            Filter.Focus();Filter.SelectAll();e.Handled=true;return;
        }
        if(e.Key==Key.Escape && FilesGrid.IsKeyboardFocusWithin){
            FilesGrid.UnselectAll();e.Handled=true;return;
        }
        if(e.Key==Key.Escape && Filter.IsKeyboardFocusWithin){
            Filter.Clear();FilesGrid.Focus();e.Handled=true;return;
        }
        if(e.Key==Key.F5 && !e.IsRepeat && settings.Repository.Length>0){
            e.Handled=true;Refresh_Click(sender,e);return;
        }
        if(Keyboard.Modifiers!=ModifierKeys.Alt)return;
        switch(e.SystemKey){
            case Key.Left: Back_Click(sender,e);break;
            case Key.Right: Forward_Click(sender,e);break;
            case Key.Up: Up_Click(sender,e);break;
            default:return;
        }
        e.Handled=true;
    }
    void Folder_Changed(object sender,RoutedPropertyChangedEventArgs<object> e){
        if(e.NewValue is TreeViewItem {Tag:string path} && path!=folder)Navigate(path);
    }
    async void Settings_Click(object sender,RoutedEventArgs e){
        if(busy)return;
        var dlg=new SettingsDialog(settings){Owner=this};
        if(dlg.ShowDialog()!=true)return;
        historyGeneration++;
        ClearBrowser();
        Filter.Clear();
        back.Clear();
        forward.Clear();
        settings=dlg.Result;git=new(settings);folder="";
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);File.WriteAllText(ConfigPath,JsonSerializer.Serialize(settings,new JsonSerializerOptions{WriteIndented=true}));
        await Execute(async()=>{if(dlg.Configure)await Service.ConfigureExtensions();await Refresh();},"Repository loaded");
    }
    async void Refresh_Click(object sender,RoutedEventArgs e)=>await Execute(Refresh,"Refreshed");
    async void Latest_Click(object sender,RoutedEventArgs e)=>await Execute(async()=>{await Service.Latest();await Refresh();},"Latest retrieved");
    async Task ReloadCheckout(CheckoutResult result){
        var rows=await Service.List(result.Locks);
        historyGeneration++;
        ClearBrowser();
        all=rows;
        BuildTree();
    }
    string[] Expand(IEnumerable<FileRow> selection){
        var rows=selection.ToArray();
        var prefixes=rows.Where(r=>r.IsFolder).Select(r=>r.Path+"/").ToArray();
        return rows.Where(r=>!r.IsFolder).Select(r=>r.Path)
            .Union(all.Where(f=>prefixes.Any(prefix=>f.Path.StartsWith(prefix,StringComparison.Ordinal))).Select(f=>f.Path))
            .ToArray();
    }
    async void Checkout_Click(object sender,RoutedEventArgs e){
        if(busy)return;
        var rows=SelectedRows();
        var paths=Expand(rows);
        if(paths.Length==0){MessageBox.Show(this,"Select a file or folder containing lockable files.");return;}
        if(rows.Any(r=>r.IsFolder) && !Confirm($"Check out {paths.Length} files including all nested folders?"))return;
        CheckoutResult? report=null;
        await Execute(async()=>{
            report=await Service.Checkout(paths,(done,total)=>StatusLabel.Text=$"Working… Checking out {done} of {total}");
            await ReloadCheckout(report);
        },"Checkout complete");
        if(report!=null){
            string summary=$"{report.Acquired.Count} checked out   ·   {report.Skipped.Count} already yours   ·   {report.Failed.Count} failed";
            if(report.Failed.Count>0 || paths.Length>1 || rows.Any(r=>r.IsFolder)){
                new CheckoutDialog(summary,report){Owner=this}.ShowDialog();
            }
        }
    }
    async void Checkin_Click(object sender,RoutedEventArgs e){
        if(busy)return;
        var rows=SelectedRows();
        bool bulk=rows.Length==0;
        if(rows.Any(r=>r.IsFolder)){MessageBox.Show(this,"Select individual files or clear the selection to check in all eligible files.");return;}
        string[] paths=rows.Select(r=>r.Path).ToArray();
        if(bulk){
            var loaded=false;
            await Execute(async()=>{paths=await Service.EligibleCheckin();loaded=true;},"Checked eligibility");
            if(!loaded)return;
            if(paths.Length==0){StatusLabel.Text="No eligible files to check in.";return;}
        }
        var prompt=new CommentDialog(paths,bulk){Owner=this};
        if(prompt.ShowDialog()!=true)return;
        await Execute(async()=>{await Service.Checkin(paths,prompt.Comment);await Refresh();},"Checked in");
    }
    async void Cancel_Click(object sender,RoutedEventArgs e){
        if(busy || SelectedRows().Any(r=>r.IsFolder))return;var paths=SelectedRows().Select(r=>r.Path).ToArray();if(paths.Length==0||!Confirm("Discard uncommitted changes to the selected checked-out files and release your locks? A recovery copy will be saved in .git/GitVaultBackups."))return;
        await Execute(async()=>{await Service.Cancel(paths);await Refresh();},"Checkout cancelled");
    }
    void Open_Click(object sender,RoutedEventArgs e){
        if(busy||FilesGrid.SelectedItem is not FileRow f)return;
        if(f.IsFolder){Navigate(f.Path);return;}
        if(!f.Exists)return;
        try{Process.Start(new ProcessStartInfo(Service.Abs(f.Path)){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    async void Files_SelectionChanged(object sender,SelectionChangedEventArgs e){
        int generation=++historyGeneration;HistoryGrid.ItemsSource=null;
        UpdateActions();
        if(FilesGrid.SelectedItems.Count>1){HistoryLabel.Text="Select one file to see its versions";return;}
        if(busy||FilesGrid.SelectedItem is not FileRow f){HistoryLabel.Text="Select a file";return;}
        if(f.IsFolder){HistoryLabel.Text="Folder selected. Check Out includes all subfolders.";return;}
        HistoryLabel.Text=f.Path;
        try{var history=await Service.History(f.Path);if(generation==historyGeneration){
            HistoryGrid.ItemsSource=history;
            if(history.Count==0)HistoryLabel.Text="No remote versions for "+f.Name;
        }}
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
        var save=new Button{Content="Save settings",Style=(Style)FindResource("Accent")};save.Click+=(_,_)=>Save(false);buttons.Children.Add(save);
        AddCancel();
    }
}
public sealed class CommentDialog : ScrollableDialog {
    readonly TextBox text=new();
    public string Comment=>text.Text;
    public CommentDialog(string[] paths,bool bulk) : base(610,510) {
        Title=bulk?"Check in all eligible files?":"Check in selected files";
        Fields.Children.Add(new TextBlock{Text=bulk?$"Review all {paths.Length} files across the repository, including new files and your unchanged locks.":$"Review {paths.Length} selected files.",TextWrapping=TextWrapping.Wrap});
        Fields.Children.Add(new ListBox{ItemsSource=paths,Height=185,Margin=new Thickness(0,10,0,14)});
        var panel=Fields;panel.Children.Add(new TextBlock{Text="Check-in comment (optional)",FontWeight=FontWeights.SemiBold});text.Padding=new Thickness(8);text.MinHeight=90;text.AcceptsReturn=true;text.TextWrapping=TextWrapping.Wrap;text.Margin=new Thickness(0,10,0,15);panel.Children.Add(text);
        var btn=new Button{Content="Commit, push & unlock",HorizontalAlignment=HorizontalAlignment.Right,Style=(Style)FindResource("Accent")};btn.Click+=(_,_)=>DialogResult=true;Actions.Children.Add(btn);
        AddCancel();
    }
}
public sealed class CheckoutDialog : ScrollableDialog {
    public CheckoutDialog(string summary,CheckoutResult report):base(650,435){
        Title="Checkout results";
        Fields.Children.Add(new TextBlock{Text=summary,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold});
        var lines=report.Failed.Select(p=>"Failed   "+p).Concat(report.Skipped.Select(p=>"Already yours   "+p))
            .Concat(report.Acquired.Select(p=>"Checked out   "+p));
        Fields.Children.Add(new ListBox{ItemsSource=lines,Height=275,Margin=new Thickness(0,12,0,0)});
        Actions.Children.Add(new Button{Content="Close",IsCancel=true});
    }
}
