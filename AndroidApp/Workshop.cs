using Android.App;
using Android.Content;
using Android.Widget;
using PKHeX.Core;
using PocketEditor;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    PKM? exportDraft;
    Func<PKM>? readDraft;
    int draftRevision;
    void closeDraft() { draftRevision++; readDraft = null; exportDraft = null; }

    TextView Heading(string title)
    {
        var view = Text(title, 20, Ink, true);
        view.SetBackgroundColor(Android.Graphics.Color.White);
        Pad(view, 18, 14);
        return view;
    }
    void Menu(string title, params (string Caption, Action Run)[] entries) => GroupedMenu(title, ("", entries));
    void GroupedMenu(string title, params (string Title, (string Caption, Action Run)[] Entries)[] groups)
    {
        var list = Stack();
        Pad(list, 14, 8);
        list.SetBackgroundColor(Paper);
        var scroll = new ScrollView(this);
        scroll.AddView(list);
        var dialog = new AlertDialog.Builder(this).SetCustomTitle(Heading(title))!.SetView(scroll)!
            .SetNegativeButton("取消", (_, _) => {})!.Create()!;
        foreach (var group in groups)
        {
            if (group.Title.Length > 0) list.AddView(Text(group.Title, 16, Accent, true));
            foreach (var entry in group.Entries)
            {
                list.AddView(ButtonFor(entry.Caption, () => { dialog.Dismiss(); entry.Run(); }));
                Space(list, 5);
            }
        }
        dialog.Show();
    }
    void ChangeSpecies(SaveSession s, PKM source, Action<PKM> done)
    {
        SearchChoice("更改物种", s.Choices.Species.Where(c => c.Value > 0).ToList(), choice =>
        {
            var species = (ushort)choice.Value;
            var forms = Forms(s, species);
            void Apply(ComboItem form)
            {
                var copy = source.Clone();
                copy.Species = species;
                copy.Form = (byte)form.Value;
                copy.CurrentLevel = source.CurrentLevel;
                if (!source.IsNicknamed) copy.ClearNickname();
                copy.SetSaneGender(source.Gender);
                if (copy.Format >= 3 && (species != source.Species || copy.Form != source.Form)) copy.RefreshAbility(0);
                copy.RefreshChecksum();
                done(copy);
            }
            if (forms.Count == 1) Apply(forms[0]);
            else SearchChoice("选择形态", forms, Apply);
        });
    }
    void Message(string title, string message) =>
        new AlertDialog.Builder(this).SetTitle(title)!.SetMessage(message)!.SetPositiveButton("关闭", (_, _) => { })!.Show();

    async void Work<T>(Func<T> work, Action<T> done)
    {
        if (busy) return;
        busy = true;
        var root = Window!.DecorView;
        root.KeepScreenOn = true;
        try
        {
            var result = await Task.Run(work);
            if (!IsDestroyed && !IsFinishing) { busy = false; done(result); }
        }
        catch (Exception e) { if (!IsDestroyed) Error(e.Message); }
        finally { root.KeepScreenOn = false; busy = false; }
    }

    static List<ComboItem> Games() => SaveSession.Chinese.VersionDataSource
        .Where(v => ((GameVersion)v.Value).IsValidSavedVersion() && ((GameVersion)v.Value).SaveFileType != SaveFileType.None).ToList();
    PKM? workspaceDraft;
    SaveSession? draftContext;
    void RememberDraft(SaveSession ctx)
    {
        if (!editing || readDraft == null) return;
        workspaceDraft = readDraft();
        draftContext = ctx;
    }
    void ResumeEditor(SaveSession ctx)
    {
        if (workspaceDraft != null && draftContext != null) { Edit(draftContext, workspaceDraft, null); return; }
        ushort preferred = (ushort)Species.Gholdengo;
        ushort species = ctx.Save.Personal.IsPresentInGame(preferred, 0) ? preferred :
            (ushort)ctx.Choices.Species.First(c => c.Value > 0 && ctx.Save.Personal.IsPresentInGame((ushort)c.Value, 0)).Value;
        Edit(ctx, EntityWorkshop.NewEntity(ctx.Save, species, 0), null);
    }
    void WorkspaceFiles(SaveSession ctx)
    {
        var actions = new List<(string Caption, Action Run)> {
            ("打开存档", () => { RememberDraft(ctx); Leave(() => Pick(OpenSave)); }),
            ("打开单只文件", () => Pick(OpenSingle)),
            ("从相遇模板载入", () => SelectSpecies(ctx, null, true)),
            ("切换空白存档游戏", () => Leave(() => SearchChoice("选择游戏", Games(), game =>
            {
                var version = (GameVersion)game.Value;
                SearchChoice("选择语言", SaveSession.Chinese.LanguageDataSource(version.Generation, version.Context).ToList(), lang =>
                {
                    session = new(BlankSaveFile.Get(version, "PKHeX", (LanguageID)lang.Value), "");
                    workspaceDraft = null; draftContext = null; originalBytes = null; sourceUri = null;
                    moving = selected = null; box = 0;
                    ResumeEditor(session);
                });
            })))
        };
        Menu("文件", actions.ToArray());
    }

    static SaveSession EntityContextFor(PKM pk)
    {
        var lang = (LanguageID)pk.Language;
        if (!Enum.IsDefined(lang) || pk.Language == 0) lang = LanguageID.English;
        var sav = pk.Version.SaveFileType != SaveFileType.None ? BlankSaveFile.Get(pk.Version, pk.OriginalTrainerName, lang) : null;
        if (sav?.PKMType != pk.GetType()) sav = BlankSaveFile.Get(pk.Context, pk.OriginalTrainerName, lang);
        return new(sav, "");
    }
    void SelectSpecies(SaveSession ctx, Position? pos, bool template)
    {
        SearchChoice("选择物种", ctx.Choices.Species.Where(v => v.Value > 0).ToList(), sp => Guard(() =>
        {
            var forms = Forms(ctx, (ushort)sp.Value);
            void Start(int form)
            {
                var pk = EntityWorkshop.NewEntity(ctx.Save, (ushort)sp.Value, (byte)form);
                if (!template) Edit(ctx, pk, pos, true);
                else SearchChoice("相遇来源游戏", Games(), g => Encounters(ctx, pos, pk, (GameVersion)g.Value));
            }
            if (forms.Count == 1) Start(forms[0].Value);
            else SearchChoice("选择形态", forms, f => Guard(() => Start(f.Value)));
        }));
    }
    static List<ComboItem> Forms(SaveSession ctx, ushort species)
    {
        var strings = SaveSession.Names;
        var names = FormConverter.GetFormList(species, strings.Types, strings.forms, GameInfo.GenderSymbolUnicode, ctx.Save.Context);
        int count = Math.Max(names.Length, (int)ctx.Save.Personal.GetFormEntry(species, 0).FormCount);
        return Enumerable.Range(0, Math.Max(1, count)).Where(i => i < 256 && ctx.Save.Personal.IsPresentInGame(species, (byte)i))
            .Select(i => new ComboItem(i < names.Length && !string.IsNullOrEmpty(names[i]) ? names[i] : $"形态 {i}", i)).ToList();
    }
    void Encounters(SaveSession ctx, Position? pos, PKM pk, GameVersion source)
    {
        var target = pos == null && source != ctx.Save.Version
            ? new SaveSession(BlankSaveFile.Get(source, ctx.Save), "") : ctx;
        Work(() =>
        {
            var query = target == ctx ? pk : EntityWorkshop.NewEntity(target.Save, pk.Species, pk.Form);
            return EntityWorkshop.Encounters(query, target.Save, source).ToList();
        }, matches =>
        {
            if (matches.Count == 0) { Message("相遇模板", "这个游戏中没有找到匹配的相遇。"); return; }
            var names = matches.Select((e, i) => new ComboItem($"{e.LongName} · {EntityWorkshop.Location(e)} · Lv.{e.LevelMin}–{e.LevelMax}", i)).ToList();
            SearchChoice("按相遇方式或地点搜索", names, c => Work(() => EntityWorkshop.Generate(matches[c.Value], target.Save, source), p => Edit(target, p, pos, true)));
        });
    }
    void AnalyzeMember(PKM pk, SaveSession ctx, Action<PKM> adopt)
    {
        int revision = draftRevision;
        Work(() => EntityWorkshop.Analyze(pk, ctx.Save), report =>
        {
            if (revision != draftRevision) return;
            if (report.Passed) { ShowReport(report); return; }
            new AlertDialog.Builder(this).SetCustomTitle(Heading("合法性 · " + report.Status))!
                .SetMessage(report.Details)!.SetNegativeButton("关闭", (_, _) => {})!
                .SetPositiveButton("一键合法", (_, _) => Work(() => EntityWorkshop.Legalize(pk, ctx.Save), result =>
                {
                    if (revision == draftRevision)
                        Confirm("候选已通过合法性检查。\n" + result.Changes, "采用到草稿", () => adopt(result.Entity));
                }))!.Show();
        });
    }
    void ShowReport(EntityReport r) => Message("合法性 · " + r.Status, r.Details);
    void ApplyChecked(SaveSession ctx, Position dest, PKM pk, bool importing)
    {
        Work(() =>
        {
            var preview = new SaveSession(ctx.Save.Clone(), ctx.FileName);
            preview.Put(dest, pk.Clone(), importing);
            return EntityWorkshop.Analyze(preview.Read(dest), preview.Save);
        }, report =>
        {
            void Commit() { ctx.Put(dest, pk.Clone(), importing); Home(); }
            if (report.Passed) Commit();
            else Confirm("合法性 · " + report.Status + "\n\n" + report.Summary, "仍然写入", Commit);
        });
    }
    void PickTarget(SaveSession ctx, Action<Position> result)
    {
        var boxes = new List<ComboItem>();
        if (ctx.Save.HasParty) boxes.Add(new("队伍", -1));
        if (ctx.Save.HasBox) boxes.AddRange(BoxUtil.GetBoxNames(ctx.Save).Select((n,i) => new ComboItem($"盒子 {i+1} · {n}",i)));
        SearchChoice("目标区域", boxes, b =>
        {
            int count = b.Value < 0 ? Math.Min(ctx.Save.PartyCount+1, 6) : ctx.Save.BoxSlotCount;
            var slots = Enumerable.Range(0,count).Select(i =>
            {
                var p = ctx.Read(new(b.Value,i));
                return new ComboItem($"{i+1} · {(p.Species == 0 ? "空位" : MemberName(p))}",i);
            }).ToList();
            SearchChoice("目标位置", slots, entry => Guard(() =>
            {
                var dest = new Position(b.Value, entry.Value);
                var previous = ctx.Read(dest);
                if (previous.Species == 0) result(dest);
                else Confirm($"替换{dest}的{MemberName(previous)}？","替换",()=>result(dest));
            }));
        });
    }
    void OpenImported(PKM source, Position dest)
    {
        var ctx = session!;
        var converted = EntityWorkshop.Convert(source, ctx.Save);
        if (converted.GetType() != source.GetType())
            Confirm($"将 .{source.Extension} 转为 .{converted.Extension}，并查看转换后的草稿？", "继续", () => Edit(ctx, converted, dest, true));
        else Edit(ctx, converted, dest, true);
    }
    void WholeSave(SaveSession ctx)
    {
        Work(() => EntityWorkshop.AnalyzeSave(ctx.Save), scan =>
        {
            var items = scan.Members.Select((r,i) => new ComboItem(r.Label,i)).ToList();
            items.Insert(0,new("跨成员检查报告",-1));
            SearchChoice($"全存档 · {scan.Members.Count} 只", items, item =>
            {
                if (item.Value == -1) { Message("跨成员检查", scan.CrossChecks); return; }
                var r = scan.Members[item.Value];
                if (r.Position is not Position p) { ShowReport(r.Report); return; }
                Menu(r.Label, ("完整报告",()=>AnalyzeMember(ctx.Read(p),ctx,value=>Edit(ctx,value,p))), ("定位并编辑",()=>{ box = p.Box; selected=p; Edit(p); }));
            });
        });
    }
}
