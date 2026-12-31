using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace GitVault;
public sealed record VaultSettings(string Repository, string Git, string Remote, string Extensions)
{
    public static VaultSettings Default => new("", "git", "origin", ".SLDPRT;.SLDASM;.SLDDRW");
    public string[] LockExtensions => Extensions.Split(';', StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
        .Select(e => e.StartsWith('.') ? e : "." + e).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}
public sealed record LockInfo(string Path, string Owner, string At, bool Mine);
public sealed record Revision(int Number, string Author, string Date, string Hash, string Path);
public sealed record FileRow(string Path, string Name, string Status, string Color, string Owner, string LockedAt, string Versions, string Type, string Size, string Modified, bool Exists, bool Tracked, bool Mine, bool Other, bool Lockable, bool RemoteCurrent, bool IsFolder=false);
public sealed record CheckoutResult(List<string> Acquired,List<string> Skipped,List<string> Failed,Dictionary<string,LockInfo> Locks);
public sealed class GitService(VaultSettings s)
{
    public VaultSettings Settings => s;
    public string Branch { get; private set; } = "";
    string LocalRef => $"refs/heads/{Branch}";
    public string Upstream => $"refs/remotes/{s.Remote}/{Branch}";
    public string Abs(string p) {
        string root = Path.GetFullPath(s.Repository).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(Path.Combine(root,p.Replace('/',Path.DirectorySeparatorChar)));
        if (!target.StartsWith(root,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Invalid path.");
        return target;
    }
    public async Task<byte[]> Raw(string[] args, byte[]? input = null, bool allowFail = false) {
        var p = new Process { StartInfo = new ProcessStartInfo(s.Git) { WorkingDirectory=s.Repository, UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true, RedirectStandardInput=true } };
        foreach (var a in args) p.StartInfo.ArgumentList.Add(a);
        p.StartInfo.Environment["GIT_TERMINAL_PROMPT"]="0";
        p.StartInfo.Environment["GIT_LITERAL_PATHSPECS"]="1";
        p.StartInfo.Environment["LC_ALL"]="C";
        p.StartInfo.Environment["GIT_LFS_SKIP_SMUDGE"]="0";
        if (!p.Start()) throw new InvalidOperationException("Unable to start Git.");
        using(p) {
            using var output = new MemoryStream();
            var read = p.StandardOutput.BaseStream.CopyToAsync(output);
            var error = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try {
                if (input is not null) await p.StandardInput.BaseStream.WriteAsync(input.AsMemory(),cts.Token);
                p.StandardInput.Close();
                await p.WaitForExitAsync(cts.Token);
                await read;
                var err = await error;
                if(p.ExitCode!=0 && !allowFail) throw new InvalidOperationException($"git {string.Join(' ',args.Take(2))}: {err.Trim()}");
                return output.ToArray();
            } catch(OperationCanceledException) { try { p.Kill(true); } catch {} throw new InvalidOperationException("Git operation timed out. Refresh before retrying."); }
        }
    }
    public async Task<string> Run(params string[] args) => Encoding.UTF8.GetString(await Raw(args));
    static string[] Split0(string t) => t.Split('\0',StringSplitOptions.RemoveEmptyEntries);
    public async Task Validate() {
        if(s.Remote.StartsWith("-")||s.Remote.Contains(' ')) throw new InvalidOperationException("Invalid remote or branch.");
        var root = (await Run("rev-parse","--show-toplevel")).Trim();
        if(!string.Equals(Path.GetFullPath(root).TrimEnd('\\','/'),Path.GetFullPath(s.Repository).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Select the root directory of the Git repository.");
        await CheckBranch();
        await Run("remote","get-url",s.Remote);
        await Run("lfs","version");
    }
    async Task CheckBranch() {
        var current=(await Run("branch","--show-current")).Trim();
        if(current.Length==0) throw new InvalidOperationException("Detached HEAD. Switch to a branch in Git and refresh.");
        if(Branch.Length!=0 && current!=Branch)
            throw new InvalidOperationException($"Branch changed from {Branch} to {current}. Refresh before continuing.");
        Branch=current;
    }
    public async Task Fetch(Func<string,bool>? confirmPublish=null) {
        await Validate();
        try {
            await Run("fetch","--no-tags",s.Remote,$"{LocalRef}:{Upstream}");
        } catch(InvalidOperationException ex) when(ex.Message.Contains("couldn't find remote ref",StringComparison.Ordinal)) {
            if(confirmPublish==null || !confirmPublish($"Publish {Branch} to {s.Remote}? This uploads all commits on this branch, including any local commits."))
                throw new InvalidOperationException($"Publish {Branch} to {s.Remote} first, then refresh.");
            await PushBranch();
            await Run("fetch","--no-tags",s.Remote,$"{LocalRef}:{Upstream}");
        }
        await Run("rev-parse","--verify",Upstream);
        await CheckBranch();
    }
    async Task PushBranch() {
        await CheckBranch();
        await Run("push",s.Remote,$"{LocalRef}:{LocalRef}");
    }
    public async Task Latest() {
        await Fetch();
        var target = (await Run("rev-parse","--verify",Upstream)).Trim();
        if ((await Run("rev-parse","HEAD")).Trim() == target) return;

        // Git checks the index and working tree for collisions before a fast-forward.
        await CheckBranch();
        await Run("merge","--ff-only","--no-autostash","--no-overwrite-ignore",target);
    }
    public async Task<Dictionary<string,LockInfo>> Locks() {
        var json = await Run("lfs","locks","--verify","--json","--remote",s.Remote);
        using var doc=JsonDocument.Parse(json);
        var result=new Dictionary<string,LockInfo>(StringComparer.Ordinal);
        void Add(JsonElement array,bool mine) { foreach(var row in array.EnumerateArray()) {
            var path=row.GetProperty("path").GetString()!;
            var owner=row.TryGetProperty("owner",out var o)&&o.ValueKind==JsonValueKind.Object&&o.TryGetProperty("name",out var name)?name.GetString()??"Unknown":"Unknown";
            var at=row.TryGetProperty("locked_at",out var date)?date.GetString()??"":"";
            result[path]=new(path,owner,DateTimeOffset.TryParse(at,out var dt)?dt.LocalDateTime.ToString("yyyy-MM-dd HH:mm"):at,mine);
        }}
        if(!doc.RootElement.TryGetProperty("ours",out var ours)||!doc.RootElement.TryGetProperty("theirs",out var theirs)) throw new InvalidOperationException("The server did not return verified lock ownership. Editing is disabled.");
        if(ours.ValueKind==JsonValueKind.Array) Add(ours,true);
        if(theirs.ValueKind==JsonValueKind.Array) Add(theirs,false);
        return result;
    }

    public HashSet<string> Folders { get; } = new(StringComparer.Ordinal);

    async Task<HashSet<string>> LockablePaths(IEnumerable<string> paths){
        var candidates=paths.Where(p=>!Path.GetFileName(p).StartsWith("~$",StringComparison.Ordinal)).ToArray();
        var result=new HashSet<string>(StringComparer.Ordinal);
        if(candidates.Length==0)return result;
        var data=Encoding.UTF8.GetBytes(string.Join('\0',candidates)+"\0");
        var fields=Split0(Encoding.UTF8.GetString(await Raw(["check-attr","-z","--stdin","lockable"],data)));
        for(int i=0;i+2<fields.Length;i+=3)
            if(fields[i+2]=="set")result.Add(fields[i]);
        return result;
    }

    async Task<Dictionary<string,string>> Tree(string rev){
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var entry in Split0(await Run("ls-tree","-rz",rev))){
            int tab=entry.IndexOf('\t');
            if(entry.StartsWith("100",StringComparison.Ordinal))
                result[entry[(tab+1)..]]=entry[..tab].Split(' ')[2];
        }
        return result;
    }

    // A path-limited log simplifies merges differently for each path.
    // Preserve those exact counts for merged histories and reuse them after locking.
    readonly Dictionary<string,Dictionary<string,int>> counts=new();
    async Task<Dictionary<string,int>> Counts(string revision,IEnumerable<string> paths){
        if(!counts.TryGetValue(revision,out var values)){
            values=new(StringComparer.Ordinal);
            if((await Run("rev-list","--merges","-1",revision)).Length==0){
                foreach(var name in Split0(await Run("log","--format=","--no-renames","--name-only","-z",revision)))
                    values[name]=values.GetValueOrDefault(name)+1;
            }
            counts.Add(revision,values);
        }
        foreach(var path in paths)
            if(!values.ContainsKey(path))
                values[path]=int.Parse((await Run("rev-list","--count",revision,"--",path)).Trim());
        return values;
    }

    public async Task<List<FileRow>> List(Dictionary<string,LockInfo>? verified=null){
        var locks=verified??await Locks();
        var tracked=Split0(await Run("ls-files","-z")).ToHashSet(StringComparer.Ordinal);
        var others=Split0(await Run("ls-files","--others","--exclude-standard","-z")).ToHashSet(StringComparer.Ordinal);
        var revisions=(await Run("rev-parse","HEAD",Upstream)).Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var localTree=await Tree(revisions[0]);
        var remote=revisions[0]==revisions[1]?localTree:await Tree(revisions[1]);
        var dirty=Split0(await Run("diff","--name-only","-z","HEAD","--")).ToHashSet(StringComparer.Ordinal);
        var paths=tracked.Union(others).Union(remote.Keys).ToArray();
        Folders.Clear();
        foreach(var path in paths){
            int slash=path.LastIndexOf('/');
            if(slash>0)Folders.Add(path[..slash]);
        }
        var visible=await LockablePaths(paths);
        var localCounts=await Counts(revisions[0],visible.Where(localTree.ContainsKey));
        var remoteCounts=await Counts(revisions[1],visible.Where(remote.ContainsKey));
        var list=new List<FileRow>();
        foreach(var p in visible.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
            var full=Abs(p); var f=new FileInfo(full); var isTracked=tracked.Contains(p);
            if(f.Exists && f.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
            var current=localTree.GetValueOrDefault(p)==remote.GetValueOrDefault(p);
            int local=localCounts.GetValueOrDefault(p),rv=remoteCounts.GetValueOrDefault(p);
            locks.TryGetValue(p,out var l);
            bool mine=l?.Mine??false,other=l!=null&&!mine;
            if(isTracked && f.Exists && !dirty.Contains(p) && f.IsReadOnly==mine) f.IsReadOnly=!mine;
            var states=new List<string>{mine?"By you":other?"By teammate":"Available"};
            if(!current) states.Add("Outdated"); if(dirty.Contains(p))states.Add("Modified"); if(others.Contains(p))states.Add("Untracked"); if(!f.Exists)states.Add("Not local");
            list.Add(new(p,Path.GetFileName(p),string.Join(" · ",states),other||!current?"#9A6700":mine||dirty.Contains(p)?"#0969DA":"#1A7F37",l?.Owner??"",l?.At??"",$"{local}/{rv}",Path.GetExtension(p).TrimStart('.'),f.Exists?$"{f.Length/1024.0:0.0} KB":"—",f.Exists?f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"):"—",f.Exists,isTracked,mine,other,true,current));
        }
        return list;
    }
    public async Task<List<Revision>> History(string path) {
        var txt=await Run("log","--format=%H%x00%an%x00%aI%x00",Upstream,"--",path);
        var a=txt.Split('\0',StringSplitOptions.RemoveEmptyEntries);
        var revisions=new List<Revision>(); for(int i=0;i+2<a.Length;i+=3) {
            if(a[i].Trim().Length!=40&&a[i].Trim().Length!=64) break;
            var date=DateTimeOffset.TryParse(a[i+2],out var dt)?dt.LocalDateTime.ToString("yyyy-MM-dd HH:mm"):a[i+2];
            revisions.Add(new(0,a[i+1],date,a[i].Trim(),path));
        }
        return revisions.Select((r,i)=>r with {Number=revisions.Count-i}).ToList();
    }

    public async Task<CheckoutResult> Checkout(string[] paths,Action<int,int>? progress=null){
        await Fetch();
        var refs=(await Run("rev-parse","HEAD",Upstream)).Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        if(refs[0]!=refs[1])
            throw new InvalidOperationException($"Check Out requires the same commit as {s.Remote}/{Branch}. Get Latest if behind, or publish local commits first.");
        var selected=paths.Distinct(StringComparer.Ordinal).ToArray();
        var allowed=await LockablePaths(selected);
        var tree=await Tree(refs[0]);
        var locks=await Locks();
        var pending=new List<string>();
        var skipped=new List<string>();
        var failed=new List<string>();
        foreach(var p in selected){
            if(!allowed.Contains(p))failed.Add($"{p} — not lockable");
            else if(!tree.ContainsKey(p)||!File.Exists(Abs(p))||File.GetAttributes(Abs(p)).HasFlag(FileAttributes.ReparsePoint))
                failed.Add($"{p} — requires a published local file");
            else if(!locks.TryGetValue(p,out var owner))pending.Add(p);
            else if(owner.Mine)skipped.Add(p);
            else failed.Add($"{p} — locked by {owner.Owner}");
        }
        // Git LFS processes share lockcache.db. Concurrent writers can corrupt it.
        var errors=new Dictionary<string,string>();
        int done=0;
        foreach(var path in pending){
            if(done%10==0)await CheckBranch();
            try{await Run("lfs","lock","--remote",s.Remote,"--",path);}
            catch(Exception ex){errors[path]=ex.Message;}
            done++;
            progress?.Invoke(done,pending.Count);
        }
        await CheckBranch();
        if(pending.Count>0)locks=await Locks();
        var acquired=new List<string>();
        foreach(var p in pending){
            if(!locks.TryGetValue(p,out var owner)||!owner.Mine){
                failed.Add($"{p} — "+(owner!=null?$"locked by {owner.Owner}":errors.GetValueOrDefault(p,"ownership not verified")));
                continue;
            }
            try{
                File.SetAttributes(Abs(p),File.GetAttributes(Abs(p))&~FileAttributes.ReadOnly);
                acquired.Add(p);
            }catch(Exception ex){failed.Add($"{p} — locked but cannot enable editing: {ex.Message}");}
        }
        return new(acquired,skipped,failed,locks);
    }

    public async Task<string[]> EligibleCheckin(){
        await Fetch();
        var locks=await Locks();
        var remote=await Tree(Upstream);
        var local=Split0(await Run("ls-files","--cached","--others","--exclude-standard","-z"));
        var allowed=await LockablePaths(local);
        return allowed.Where(p=>File.Exists(Abs(p)) && !File.GetAttributes(Abs(p)).HasFlag(FileAttributes.ReparsePoint)
            && (locks.TryGetValue(p,out var info)?info.Mine:!remote.ContainsKey(p)))
            .OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task Checkin(string[] paths,string comment) {
        if(paths.Length==0)throw new InvalidOperationException("Select files to check in.");
        await Fetch();
        var locks=await Locks();
        var allowed=await LockablePaths(paths);
        var remote=await Tree(Upstream);
        foreach(var p in paths){
            if(!allowed.Contains(p))throw new InvalidOperationException($"{p}: not lockable.");
            if(locks.TryGetValue(p,out var l)){
                if(!l.Mine)throw new InvalidOperationException($"{p}: locked by {l.Owner}.");
            }else if(remote.ContainsKey(p))throw new InvalidOperationException($"{p}: check out first.");
        }
        if((await Run("rev-list","--count",$"HEAD..{Upstream}")).Trim()!="0") throw new InvalidOperationException("Remote changes exist. Get Latest before checking in.");
        var ahead=Split0(await Run("log","--format=","--name-only","--no-renames","-z",$"{Upstream}..HEAD"));
        if(ahead.Except(paths,StringComparer.Ordinal).Any()) throw new InvalidOperationException("Unpublished commits modify other files. Select those files too or resolve them in Git.");
        var staged=Split0(await Run("diff","--cached","--no-renames","--name-only","-z"));
        // The path-limited commit below leaves unrelated staged files in the index.
        foreach (var path in staged.Intersect(paths,StringComparer.Ordinal))
            if ((await Run("diff","--name-only","-z","--",path)).Length != 0)
                throw new InvalidOperationException($"{path}: staged and working copies differ. Resolve these edits before checking in.");
        foreach (var path in paths)
            if (!File.Exists(Abs(path)) || File.GetAttributes(Abs(path)).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException($"Missing file: {path}. Check-in stopped to prevent deletion.");
        await CheckBranch();
        var pathInput=Encoding.UTF8.GetBytes(string.Join('\0',paths)+"\0");
        await Raw(["add","--pathspec-from-file=-","--pathspec-file-nul"],pathInput);
        var changes=Split0(await Run("diff","--cached","--name-only","--no-renames","-z"));
        if(changes.Intersect(paths,StringComparer.Ordinal).Any()){
            var message=string.IsNullOrWhiteSpace(comment)?$"Check in {paths.Length} file(s)":comment;
            await CheckBranch();
            await Raw(["commit","--only","-m",message,"--pathspec-from-file=-","--pathspec-file-nul"],pathInput);
        }
        await PushBranch();
        var failures=new List<string>();
        foreach(var p in paths){
            try{
                if(locks.TryGetValue(p,out var info)&&info.Mine)
                    await Run("lfs","unlock","--remote",s.Remote,"--",p);
                if(File.Exists(Abs(p)))File.SetAttributes(Abs(p),File.GetAttributes(Abs(p))|FileAttributes.ReadOnly);
            }catch(Exception ex){failures.Add($"{p}: {ex.Message}");}
        }
        if(failures.Count>0)throw new InvalidOperationException("Push succeeded. Refresh to verify lock and file status.\n"+string.Join("\n",failures));
    }
    public async Task Cancel(string[] paths) {
        await Fetch();var locks=await Locks();
        var ahead=Split0(await Run("log","--format=","--name-only","--no-renames","-z",$"{Upstream}..HEAD"));
        foreach(var p in paths) if(!locks.TryGetValue(p,out var l)||!l.Mine||ahead.Contains(p))throw new InvalidOperationException($"{p}: not your lock, or contains unpublished commits. No changes discarded.");
        await RequireCleanIndex();
        foreach (var path in paths) {
            var backup = BackupPath(path);
            if (File.Exists(Abs(path))) File.Copy(Abs(path),backup);
            await Run("restore","--source=HEAD","--worktree","--",path);
            await Run("lfs","unlock","--remote",s.Remote,"--",path);
        }
    }
    string BackupPath(string path) {
        var folder = Path.Combine(s.Repository,".git","GitVaultBackups");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder,Guid.NewGuid().ToString("N")+"-"+Path.GetFileName(path));
    }
    async Task RequireCleanIndex() {
        if ((await Run("diff","--cached","--name-only","-z","HEAD","--")).Length > 0)
            throw new InvalidOperationException("Resolve staged changes before cancelling or restoring.");
    }
    public async Task Restore(Revision revision) {
        await Fetch();
        var path = revision.Path;
        var target = Abs(path);
        if (!File.Exists(target) || (await Run("rev-parse","HEAD")).Trim() != (await Run("rev-parse",Upstream)).Trim())
            throw new InvalidOperationException("Restore requires a local file and synchronized history.");
        await RequireCleanIndex();
        if ((await Run("status","--porcelain","--",path)).Length != 0)
            throw new InvalidOperationException("File has local changes. Check in or cancel first.");
        var bytes = await RevisionBytes(revision);
        var checkout=await Checkout([path]);
        if(checkout.Failed.Count>0)throw new InvalidOperationException(checkout.Failed[0]);
        if ((await Run("status","--porcelain","--",path)).Length != 0)
            throw new InvalidOperationException("File has local changes. Check in or cancel first.");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(temp,bytes);
        File.Replace(temp,target,BackupPath(path));
        await Checkin([path],$"Restore {path} to version {revision.Number}");
    }
    public async Task Export(Revision revision,string destination) {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(s.Repository)) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(destination).StartsWith(root,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Export outside the repository.");
        var bytes = await RevisionBytes(revision);
        await using var output = new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        await output.WriteAsync(bytes);
    }
    public async Task<byte[]> RevisionBytes(Revision r) {
        var bytes=await Raw(new[]{"show",$"{r.Hash}:{r.Path}"});
        if(Encoding.UTF8.GetString(bytes.Take(42).ToArray()).StartsWith("version https://git-lfs.github.com/spec/v1",StringComparison.Ordinal))
            {
            var pointer = Encoding.UTF8.GetString(bytes).Split('\n');
            var oid = pointer.Single(line => line.StartsWith("oid sha256:"))[11..].Trim();
            bytes=await Raw(new[]{"lfs","smudge","--",r.Path},bytes);
            if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).Equals(oid,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unable to verify historical LFS content.");
        }
        return bytes;
    }
    public async Task ConfigureExtensions() {
        await Fetch(); if((await Run("status","--porcelain")).Trim().Length>0||(await Run("rev-list","--count",$"{Upstream}..HEAD")).Trim()!="0"||(await Run("rev-list","--count",$"HEAD..{Upstream}")).Trim()!="0")throw new InvalidOperationException("Configuration requires a clean, synchronized repository. Commit or resolve existing changes first."); await Run("lfs","install","--local");
        foreach(var ext in s.LockExtensions) {
            if(ext.Skip(1).Any(c=>!char.IsLetterOrDigit(c)))throw new InvalidOperationException("Use simple file extensions separated by semicolons.");
            var pattern="*."+string.Concat(ext.TrimStart('.').Select(c=>char.IsLetter(c)?$"[{char.ToLowerInvariant(c)}{char.ToUpperInvariant(c)}]":c.ToString()));
            await Run("lfs","track","--lockable",pattern);
        }
        await Run("add","--",".gitattributes");
        if((await Run("diff","--cached","--name-only","--",".gitattributes")).Trim().Length>0) await Run("commit","-m","Configure GitVault lockable file types","--",".gitattributes");
        await PushBranch();
    }
}
