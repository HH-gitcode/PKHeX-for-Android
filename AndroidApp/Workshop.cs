using Android.App;
using Android.Content;
using Android.Widget;
using PKHeX.Core;
using PocketEditor;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    PKM? exportDraft, lastValidDraft;
    Func<PKM>? readDraft;
    SaveSession? activeEditSession;
    Position? activeEditPos;
    bool activeEditImporting;
    byte[]? initialDraftBytes;
    int draftRevision;
    void closeDraft()
    {
        draftRevision++;
        readDraft = null;
        exportDraft = null;
        lastValidDraft = null;
        activeEditSession = null;
        activeEditPos = null;
        activeEditImporting = false;
        initialDraftBytes = null;
    }

    PKM? TryCaptureDraft()
    {
        if (readDraft == null) return lastValidDraft ?? workspaceDraft;
        try { return readDraft(); }
        catch (Exception) { return lastValidDraft ?? workspaceDraft; }
    }

    bool IsDraftModified()
    {
        if (initialDraftBytes == null) return false;
        if (readDraft == null) return false;
        try { return !SaveSession.ExportEntity(readDraft()).SequenceEqual(initialDraftBytes); }
        catch (Exception) { return true; }
    }

    void Menu(string title, params (string Caption, Action Run)[] entries) => GroupedMenu(title, ("", entries));
    void GroupedMenu(string title, params (string Title, (string Caption, Action Run)[] Entries)[] groups)
    {
        var list = Stack();
        var scroll = new ScrollView(this) { VerticalScrollBarEnabled = false };
        scroll.AddView(list);
        int maxH = Math.Max(Dp(200), (int)(Resources!.DisplayMetrics!.HeightPixels * 0.58));
        var boxWrap = Stack();
        boxWrap.AddView(scroll, new LinearLayout.LayoutParams(-1, -2));
        Dialog? dialog = null;
        foreach (var group in groups)
        {
            if (group.Title.Length > 0)
            {
                Space(list, 6);
                list.AddView(Text(group.Title, 13, Accent, true));
                Space(list, 4);
            }
            foreach (var entry in group.Entries)
            {
                var btn = ButtonFor(entry.Caption, () => { dialog!.Dismiss(); entry.Run(); });
                btn.Gravity = Android.Views.GravityFlags.Start | Android.Views.GravityFlags.CenterVertical;
                list.AddView(btn);
                Space(list, 6);
            }
        }
        dialog = CreateBottomSheet(title, boxWrap);
        dialog.Show();
        scroll.Post(() =>
        {
            if (scroll.Height > maxH)
                scroll.LayoutParameters = new LinearLayout.LayoutParams(-1, maxH);
        });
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
    void Message(string title, string message)
    {
        var scroll = new ScrollView(this);
        var txt = Text(message, 14, Ink);
        Pad(txt, 2, 4);
        scroll.AddView(txt);
        int maxH = Math.Max(Dp(180), (int)(Resources!.DisplayMetrics!.HeightPixels * 0.50));
        var dialog = CreateBottomSheet(title, scroll);
        dialog.Show();
        scroll.Post(() =>
        {
            if (scroll.Height > maxH)
                scroll.LayoutParameters = new LinearLayout.LayoutParams(-1, maxH);
        });
    }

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
        try
        {
            workspaceDraft = readDraft();
            draftContext = ctx;
        }
        catch (Exception)
        {
            if (lastValidDraft != null)
            {
                workspaceDraft = lastValidDraft.Clone();
                draftContext = ctx;
            }
        }
    }
    void ResumeEditor(SaveSession ctx)
    {
        if (workspaceDraft != null && draftContext != null) { Edit(draftContext, workspaceDraft, null); return; }
        ushort preferred = (ushort)Species.Gholdengo;
        ushort species = ctx.Save.Personal.IsPresentInGame(preferred, 0) ? preferred :
            (ushort)ctx.Choices.Species.First(c => c.Value > 0 && ctx.Save.Personal.IsPresentInGame((ushort)c.Value, 0)).Value;
        Edit(ctx, EntityWorkshop.NewEntity(ctx.Save, species, 0), null);
    }
    void SwitchBlankGame() => Leave(() => SearchChoice("选择游戏", Games(), game =>
    {
        var version = (GameVersion)game.Value;
        SearchChoice("选择语言", SaveSession.Chinese.LanguageDataSource(version.Generation, version.Context).ToList(), lang =>
        {
            session = new(BlankSaveFile.Get(version, "PKHeX", (LanguageID)lang.Value), "");
            workspaceDraft = null; draftContext = null; originalBytes = null; sourceUri = null;
            moving = selected = null; box = 0;
            if (editing) ResumeEditor(session); else Home();
        });
    }));

    void WorkspaceFiles(SaveSession ctx)
    {
        var actions = new List<(string Caption, Action Run)> {
            ("打开存档", () => { RememberDraft(ctx); Leave(() => Pick(OpenSave)); }),
            ("打开单只文件", () => Pick(OpenSingle)),
            ("从相遇模板载入", () => SelectSpecies(ctx, null, true)),
            ("切换空白存档游戏", SwitchBlankGame)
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
        if (template && ctx.FileName.Length == 0 && !ctx.Dirty)
        {
            SearchChoice("选择相遇来源游戏", Games(), g =>
            {
                var source = (GameVersion)g.Value;
                var target = source == ctx.Save.Version ? ctx : new SaveSession(BlankSaveFile.Get(source, ctx.Save), "");
                SearchChoice("选择物种", target.Choices.Species.Where(v => v.Value > 0).ToList(), sp => Guard(() =>
                {
                    var forms = Forms(target, (ushort)sp.Value);
                    void Start(int form) => Encounters(ctx, pos, EntityWorkshop.NewEntity(target.Save, (ushort)sp.Value, (byte)form), source);
                    if (forms.Count == 1) Start(forms[0].Value);
                    else SearchChoice("选择形态", forms, f => Guard(() => Start(f.Value)));
                }));
            });
            return;
        }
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
        bool untouchedBlank = ctx.FileName.Length == 0 && !ctx.Dirty && source != ctx.Save.Version;
        bool keepCurrent = !untouchedBlank && (pos != null || ctx.FileName.Length > 0);
        var target = !keepCurrent && source != ctx.Save.Version
            ? new SaveSession(BlankSaveFile.Get(source, ctx.Save), "") : ctx;
        Work(() =>
        {
            var querySave = source == target.Save.Version ? target.Save : BlankSaveFile.Get(source, target.Save);
            if (!querySave.Personal.IsPresentInGame(pk.Species, pk.Form))
                return new List<IEncounterable>();
            var query = querySave == target.Save ? pk : EntityWorkshop.NewEntity(querySave, pk.Species, pk.Form);
            return EntityWorkshop.Encounters(query, querySave, source).ToList();
        }, matches =>
        {
            if (matches.Count == 0) { Message("相遇模板", "这个游戏中没有找到匹配的相遇。"); return; }
            var names = matches.Select((e, i) => new ComboItem($"{e.LongName} · {EntityWorkshop.Location(e)} · Lv.{e.LevelMin}–{e.LevelMax}", i)).ToList();
            SearchChoice("按相遇方式或地点搜索", names, c => Work(() => EntityWorkshop.Generate(matches[c.Value], target.Save, source), p =>
            {
                Position? destPos = pos;
                if (untouchedBlank)
                {
                    session = target;
                    workspaceDraft = null; draftContext = null;
                    moving = selected = null;
                    box = target.Save.HasBox ? 0 : -1;
                    if (destPos is Position dp)
                    {
                        destPos = dp.Party
                            ? (target.Save.HasParty ? new Position(-1, Math.Min(dp.Index, target.Save.PartyCount)) : null)
                            : (target.Save.HasBox ? new Position(Math.Min(dp.Box, target.Save.BoxCount - 1), Math.Min(dp.Index, target.Save.BoxSlotCount - 1)) : null);
                    }
                }
                Edit(target, p, destPos, true);
            }));
        });
    }
    LegalizeOptions lastLegalizeOptions = new();

    void AnalyzeMember(PKM pk, SaveSession ctx, Action<PKM> adopt)
    {
        int revision = draftRevision;
        Work(() => EntityWorkshop.Analyze(pk, ctx.Save), report =>
        {
            if (revision != draftRevision) return;
            if (report.Passed) { ShowReport(report); return; }
            var scroll = new ScrollView(this);
            var txt = Text(report.Details, 14, Ink);
            Pad(txt, 2, 4);
            scroll.AddView(txt);
            int maxH = Math.Max(Dp(180), (int)(Resources!.DisplayMetrics!.HeightPixels * 0.48));
            var dialog = CreateBottomSheet("合法性 · " + report.Status, scroll, true, () =>
            {
                Work(() => EntityWorkshop.TryRepairInPlace(pk, ctx.Save), outcome =>
                {
                    if (revision != draftRevision) return;
                    if (outcome.Entity != null)
                        Confirm("候选已通过合法性检查。\n\n" + outcome.Summary, "采用到草稿", () => adopt(outcome.Entity));
                    else
                        ShowLegalizeOptions(pk, ctx, revision, adopt, lastLegalizeOptions);
                });
            }, "一键合法");
            dialog.Show();
            scroll.Post(() =>
            {
                if (scroll.Height > maxH)
                    scroll.LayoutParameters = new LinearLayout.LayoutParams(-1, maxH);
            });
        });
    }

    void ShowLegalizeOptions(PKM pk, SaveSession ctx, int revision, Action<PKM> adopt, LegalizeOptions initial)
    {
        bool lockShiny = initial.LockShiny;
        bool lockOrigin = initial.LockOrigin;
        bool keepLevel = initial.KeepLevel;
        bool keepStats = initial.KeepBattleStats;
        bool keepMoves = initial.KeepMovesAndNickname;

        var body = Stack();
        body.AddView(Text("当前个体无法仅靠原地微调修复，需基于相遇模板重建。请确认必须保留的项目：", 13, Muted));
        Space(body, 10);

        var card = Stack();
        card.Background = Shape(SurfaceAlt, 14, Line);
        Pad(card, 12, 6);
        body.AddView(card);

        void OptionSwitch(string label, bool value, Action<bool> set, bool first = false)
        {
            if (!first)
            {
                var line = new Android.Views.View(this);
                line.SetBackgroundColor(Line);
                card.AddView(line, -1, 1);
            }
            var sw = new Switch(this) { Text = label, Checked = value };
            sw.SetTextColor(Ink); sw.TextSize = 14;
            Pad(sw, 2, 10);
            sw.CheckedChange += (_, e) => set(e.IsChecked);
            card.AddView(sw, new LinearLayout.LayoutParams(-1, -2));
        }

        OptionSwitch("锁定闪光状态（不放宽异色）", lockShiny, v => lockShiny = v, true);
        OptionSwitch("锁定原来源游戏", lockOrigin, v => lockOrigin = v);
        OptionSwitch("锁定等级不降级", keepLevel, v => keepLevel = v);
        OptionSwitch("尽量保留对战配置（个体 / 努力 / 性格）", keepStats, v => keepStats = v);
        OptionSwitch("尽量保留当前招式与昵称", keepMoves, v => keepMoves = v);

        CreateBottomSheet("保留项确认", body, true, () =>
        {
            var opts = new LegalizeOptions(lockShiny, lockOrigin, keepLevel, keepStats, keepMoves);
            lastLegalizeOptions = opts;
            RunTemplateLegalize(pk, ctx, revision, adopt, opts);
        }, "开始生成合法候选").Show();
    }

    void RunTemplateLegalize(PKM pk, SaveSession ctx, int revision, Action<PKM> adopt, LegalizeOptions options)
    {
        Work(() => EntityWorkshop.LegalizeFromTemplate(pk, ctx.Save, options), outcome =>
        {
            if (revision != draftRevision) return;
            if (outcome.Entity != null)
            {
                Confirm("候选已通过合法性检查。\n\n" + outcome.Summary, "采用到草稿", () => adopt(outcome.Entity));
                return;
            }
            if (outcome.RelaxedOptions != null)
            {
                var body = Stack();
                body.AddView(Text(outcome.ConflictReason ?? "当前保留项存在冲突。", 14, Ink));
                Space(body, 10);
                Dialog? dlg = null;
                body.AddView(ButtonFor("重新调整保留项", () => { dlg?.Dismiss(); ShowLegalizeOptions(pk, ctx, revision, adopt, options); }));
                dlg = CreateBottomSheet("保留项存在合法性冲突", body, true,
                    () => RunTemplateLegalize(pk, ctx, revision, adopt, outcome.RelaxedOptions),
                    outcome.RelaxLabel ?? "放宽冲突项并重试");
                dlg.Show();
                return;
            }
            Error(outcome.ConflictReason ?? "未找到通过检查的合法候选。原个体仍保留。");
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
