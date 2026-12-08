using Android.App;
using Android.Content;
using Android.Content.PM;
using Color = Android.Graphics.Color;
using Android.OS;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PocketEditor;
using Uri = Android.Net.Uri;

namespace PocketAndroid;

[Activity(Label = "PKHeX for Android", MainLauncher = true, Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public sealed partial class MainActivity : Activity
{
    const int OpenSave = 41, OpenEntity = 42, WriteSave = 43, WriteEntity = 44, OpenSingle = 45, WriteDraft = 46;
    SaveSession? session;
    LinearLayout page = null!;
    Position? moving, selected;
    string? sourceUri;
    int box = -1;
    bool busy, editing;
    string snapshot = "";


    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        snapshot = state?.GetString("snapshot") ?? Path.Combine(CacheDir!.AbsolutePath, $"session-{Guid.NewGuid():N}");
        pendingExportName = state?.GetString("exportName") ?? "";
        if (state?.ContainsKey("blankVersion") == true)
        {
            var ver = (GameVersion)state.GetInt("blankVersion");
            var lang = (LanguageID)state.GetInt("blankLang", (int)LanguageID.ChineseS);
            session = new(BlankSaveFile.Get(ver, "PKHeX", lang), "");
            box = state.GetInt("box", 0);
        }
        else if (state?.GetString("file") is string name && File.Exists(snapshot))
        {
            try
            {
                session = new(File.ReadAllBytes(snapshot), name);
                session.RestoreDirty(state.GetBoolean("dirty"));
                box = state.GetInt("box", -1);
                sourceUri = state.GetString("source");
                if (File.Exists(snapshot + ".orig")) originalBytes = File.ReadAllBytes(snapshot + ".orig");
                if (state.ContainsKey("slot")) selected = new(state.GetInt("slotBox"), state.GetInt("slot"));
            }
            catch (Exception e) { Notice(e.Message); }
        }
        if (state?.GetBoolean("editing") == true && File.Exists(snapshot + ".draft") && state.GetString("draftExt") is string ext)
        {
            try
            {
                var draftPk = EntityWorkshop.ReadEntity(File.ReadAllBytes(snapshot + ".draft"), "draft." + ext);
                var draftCtx = state.GetBoolean("draftUsesSession") && session != null ? session : EntityContextFor(draftPk);
                Position? draftPos = state.ContainsKey("draftPosBox") ? new(state.GetInt("draftPosBox"), state.GetInt("draftPosIndex")) : null;
                Edit(draftCtx, draftPk, draftPos, state.GetBoolean("draftImporting"));
                return;
            }
            catch (Exception e) { Notice(e.Message); }
        }
        Home();
    }

    protected override void OnSaveInstanceState(Bundle state)
    {
        base.OnSaveInstanceState(state);
        state.PutString("snapshot", snapshot);
        state.PutString("exportName", pendingExportName);
        if (session is not null)
        {
            if (!session.Save.State.Exportable && session.FileName.Length == 0)
            {
                state.PutInt("blankVersion", (int)session.Save.Version);
                state.PutInt("blankLang", session.Save.Language);
                state.PutInt("box", box);
            }
            else
            {
                try
                {
                    File.WriteAllBytes(snapshot + ".tmp", session.ExportSave());
                    File.Move(snapshot + ".tmp", snapshot, true);
                    state.PutString("file", session.FileName);
                    state.PutString("source", sourceUri);
                    state.PutBoolean("dirty", session.Dirty);
                    state.PutInt("box", box);
                    if (selected is Position p) { state.PutInt("slotBox", p.Box); state.PutInt("slot", p.Index); }
                }
                catch (IOException) { Notice("无法暂存会话，请及时导出副本。"); }
            }
        }
        if (editing && TryCaptureDraft() is PKM draftPk)
        {
            try
            {
                File.WriteAllBytes(snapshot + ".draft.tmp", SaveSession.ExportEntity(draftPk));
                File.Move(snapshot + ".draft.tmp", snapshot + ".draft", true);
                state.PutBoolean("editing", true);
                state.PutString("draftExt", draftPk.Extension);
                state.PutBoolean("draftUsesSession", ReferenceEquals(activeEditSession, session));
                state.PutBoolean("draftImporting", activeEditImporting);
                if (activeEditPos is Position ep) { state.PutInt("draftPosBox", ep.Box); state.PutInt("draftPosIndex", ep.Index); }
            }
            catch (IOException) { }
        }
    }

    protected override void OnDestroy()
    {
        if (IsFinishing)
        {
            File.Delete(snapshot);
            File.Delete(snapshot + ".export");
            File.Delete(snapshot + ".draft");
            File.Delete(snapshot + ".orig");
        }
        portraits?.Dispose();
        base.OnDestroy();
    }

    int Dp(int v) => (int)(v * Resources!.DisplayMetrics!.Density + .5f);
    sealed class Insets : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var padding = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                v.SetPadding(padding.Left, padding.Top, padding.Right, padding.Bottom);
            }
            else v.SetPadding(insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
            return insets;
        }
    }

    void Notice(string message) => Toast.MakeText(this, message, ToastLength.Long)!.Show();
    void Guard(Action action)
    {
        if (busy) return;
        try { action(); }
        catch (Exception e) { Error(e.Message); }
    }
    void Error(string message) => Message("操作未完成", message);
    void Confirm(string message, string ok, Action action)
    {
        var scroll = new ScrollView(this);
        var txt = Text(message, 15, Ink);
        Pad(txt, 2, 4);
        scroll.AddView(txt);
        CreateBottomSheet("请确认", scroll, true, action, ok).Show();
    }
    void Leave(Action next)
    {
        if (session?.Dirty == true) Confirm("有尚未导出的修改，放弃这些修改吗？", "放弃修改", next);
        else next();
    }

    string MemberName(PKM pk)
    {
        string species = pk.Species < SaveSession.Names.Species.Count ? SaveSession.Names.Species[pk.Species] : $"#{pk.Species}";
        return pk.IsNicknamed && pk.Nickname != species ? $"{pk.Nickname}（{species}）" : species;
    }
    void Boxes()
    {
        var names = BoxUtil.GetBoxNames(session!.Save);
        var items = names.Select((n, i) => new ComboItem($"{i + 1:D2}　{n}", i)).ToList();
        SearchChoice("选择盒子", items, c => { box = c.Value; Home(); });
    }
    void Choose(Position p)
    {
        var s = session!;
        var pk = s.Read(p);
        if (moving is Position src)
        {
            void Move() { s.Swap(src, p); moving = null; Home(); }
            if (pk.Species != 0 && src != p) Confirm($"与{p}的{MemberName(pk)}交换？", "交换", Move);
            else Move();
            return;
        }
        selected = p;
        if (pk.Species == 0)
        {
            Menu("空位", ("从空白创建", () => SelectSpecies(s, p, false)), ("从相遇模板创建", () => SelectSpecies(s, p, true)),
                 ("导入单只文件", () => Pick(OpenEntity)));
            return;
        }
        Menu(MemberName(pk),
            ("编辑", () => Edit(p)),
            ("移动或交换", () => { moving = p; Home(); }),
            ("导出这只宝可梦", () => Pick(WriteEntity)),
            ("从文件替换", () => Confirm($"用文件替换{p}的{MemberName(pk)}？", "选择文件", () => Pick(OpenEntity))),
            ("合法性报告", () => AnalyzeMember(pk, s, value => Edit(s, value, p))),
            ("复制到其他位置", () => PickTarget(s, target => ApplyChecked(s, target, pk.Clone(), true))),
            ("删除", () => Confirm($"删除{p}的{MemberName(pk)}？", "删除", () => { s.Delete(p); Home(); })));
    }

    void Pick(int request)
    {
        bool write = request is WriteSave or WriteEntity or WriteDraft or ExportBinary;
        var intent = new Intent(write ? Intent.ActionCreateDocument : Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(write ? "application/octet-stream" : "*/*");
        if (write)
        {
            string name = request == ExportBinary ? binaryName : request == WriteDraft ? exportDraft!.FileName : request == WriteEntity ? session!.Read(selected!.Value).FileName :
                Path.GetFileNameWithoutExtension(session!.FileName) + "-edited" + Path.GetExtension(session.FileName);
            intent.PutExtra(Intent.ExtraTitle, name);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            pendingExportName = name;
            var payload = request == ExportBinary ? binaryBytes ?? throw new IOException("请重新选择导出内容。") :
                request == WriteSave ? session!.ExportSave() : SaveSession.ExportEntity(request == WriteDraft ? exportDraft! : session!.Read(selected!.Value));
            File.WriteAllBytes(snapshot + ".export", payload);
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                Menu("导出文件", ("保存到下载/PKHeX", () => SaveDownload(request)),
                    ("选择其他位置", () => StartActivityForResult(intent, request)));
                return;
            }
        }
        StartActivityForResult(intent, request);
    }
    string DisplayName(Uri uri)
    {
        const string name = "_display_name";
        using var cursor = ContentResolver!.Query(uri, new[] { name }, null, null, null);
        return cursor?.MoveToFirst() == true ? cursor.GetString(0) ?? "main" : uri.LastPathSegment ?? "main";
    }

    protected override async void OnActivityResult(int request, Result result, Intent? data)
    {
        base.OnActivityResult(request, result, data);
        if (result != Result.Ok || data?.Data is not Uri uri)
        {
            if (request is WriteSave or WriteEntity or WriteDraft or ExportBinary) File.Delete(snapshot + ".export");
            return;
        }
        busy = true;
        try
        {
            if (request == OpenDirectory) { await ReadDatabase(uri); return; }
            if (request is OpenSave or OpenEntity or OpenSingle or ImportBinary)
            {
                string name = DisplayName(uri);
                using var stream = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("无法读取文件。");
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int n, limit = request is OpenSave or ImportBinary ? 128 * 1024 * 1024 : 65536;
                while ((n = await stream.ReadAsync(chunk)) != 0)
                {
                    if (buffer.Length + n > limit) throw new InvalidDataException("文件过大，请选择游戏存档或单只宝可梦文件。");
                    buffer.Write(chunk, 0, n);
                }
                var bytes = buffer.ToArray();
                if (request == OpenSave)
                {
                    var opened = await Task.Run(() => new SaveSession(bytes.ToArray(), name));
                    session = opened; sourceUri = uri.ToString(); originalBytes = bytes;
                    workspaceDraft = null; draftContext = null;
                    moving = selected = null; box = -1;
                    try { File.WriteAllBytes(snapshot + ".orig", bytes); } catch (IOException) { }
                }
                else if (request == ImportBinary) { ImportBoxBytes(bytes); return; }
                else
                {
                    var entity = EntityWorkshop.ReadEntity(bytes, name);
                    if (request == OpenSingle)
                    {
                        var ctx = EntityContextFor(entity);
                        if (session == null || (session.FileName.Length == 0 && !session.Dirty))
                        {
                            session = ctx;
                            workspaceDraft = null; draftContext = null;
                            moving = selected = null;
                            box = ctx.Save.HasBox ? 0 : -1;
                        }
                        Edit(ctx, entity, null);
                    }
                    else OpenImported(entity, selected!.Value);
                    return;
                }
                Home();
            }
            else if (request is WriteSave or WriteEntity or WriteDraft or ExportBinary)
            {
                if (uri.ToString() == sourceUri) throw new IOException("请选择另一个文件名，保留原存档。");
                try
                {
                    await WritePending(uri);
                    ExportFinished(request,"已导出");
                }
                catch (Java.Lang.SecurityException) when (OperatingSystem.IsAndroidVersionAtLeast(29))
                {
                    Confirm($"所选位置未写入成功。将 {pendingExportName} 保存到“下载/PKHeX”？", "保存到下载", () => SaveDownload(request));
                }
            }
        }
        catch (Exception e) { Error(e.Message); }
        finally { busy = false; }
    }
    void LeaveDraft() => Confirm("返回后将放弃当前编辑页的草稿。", "放弃草稿", Home);
    void CloseSave() => Leave(() =>
    {
        workspaceDraft = null; draftContext = null;
        session = null;
        sourceUri = null;
        originalBytes = null;
        File.Delete(snapshot + ".orig");
        File.Delete(snapshot + ".draft");
        selected = moving = null;
        box = -1;
        Home();
    });
    public override void OnBackPressed()
    {
        if (busy) return;
        if (editing)
        {
            if (activeEditPos == null && session?.FileName == "" && !session.Dirty)
                Confirm(IsDraftModified() ? "当前草稿有尚未导出的修改，退出工作区吗？" : "退出当前工作区？", "退出", Finish);
            else
                LeaveDraft();
            return;
        }
        if (moving.HasValue) { moving = null; Home(); return; }
        if (session?.FileName == "") ResumeEditor(session); else if (session != null) CloseSave(); else Finish();
    }
}
