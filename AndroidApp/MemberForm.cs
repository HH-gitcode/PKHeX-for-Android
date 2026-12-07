using Android.App;
using Android.Text;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PocketEditor;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    void Edit(Position pos) => Edit(session!, session!.Read(pos), pos);
    void Edit(SaveSession s, PKM pk, Position? pos, bool importing = false)
    {
        closeDraft();
        var draft = new MemberEdits(pk);
        editing = true;
        BeginPage();
        if (pos == null)
        {
            var nav = Row(page);
            nav.AddView(ButtonFor("文件", () => WorkspaceFiles(s)), Weight());
            Space(nav, 8);
            nav.AddView(ButtonFor("盒子与存档", () => { RememberDraft(s); Home(); }), Weight());
            Space(page, 8);
        }
        Banner(MemberName(pk), $"{pos?.ToString() ?? (session?.FileName == "" ? $"空白存档 · {s.VersionName}" : s.VersionName)}　·　Lv.{pk.CurrentLevel}", Types(pk), pk);
        var status = ButtonFor("正在检查合法性…", () => { if (readDraft != null) AnalyzeMember(readDraft(), s, Rebuild); });
        Space(page, 6); page.AddView(status);
        Space(page, 14);
        var tabs = Row(page);
        Space(page, 10);
        var panels = new[] { Stack(), Stack(), Stack(), Stack() };
        foreach (var panel in panels)
        {
            panel.Background = Shape(Color.White, 17, Line); Pad(panel, 14, 10); page.AddView(panel);
        }
        string[] captions = ["资料", "招式", "能力", "来源"];
        var buttons = new Button[captions.Length];
        void SelectPanel(int index)
        {
            for (int i = 0; i < panels.Length; i++)
            {
                bool active = index == i;
                panels[i].Visibility = active ? ViewStates.Visible : ViewStates.Gone;
                buttons[i].Selected = active;
                buttons[i].SetTextColor(active ? Ink : Muted);
                buttons[i].SetTypeface(null, active ? TypefaceStyle.Bold : TypefaceStyle.Normal);
                buttons[i].Background = new Android.Graphics.Drawables.RippleDrawable(
                    Android.Content.Res.ColorStateList.ValueOf(Color.Argb(24, 65, 73, 80)),
                    Shape(active ? Tint : Color.White, 12, active ? Accent : Line), null);
            }
        }
        for (int i = 0; i < captions.Length; i++)
        {
            int index = i;
            if (i > 0) Space(tabs, 5);
            buttons[i] = ButtonFor(captions[i], () => SelectPanel(index));
            tabs.AddView(buttons[i], Weight());
        }
        SelectPanel(0);
        var group = panels[0];
        var read = new List<Action>();
        var advanced = new List<Action<PKM>>();
        int builtRevision = -1;
        PKM? built = null;
        PKM Capture()
        {
            if (builtRevision == draftRevision && built != null) return built.Clone();
            foreach (var update in read) update();
            var result = draft.Apply();
            foreach (var set in advanced) set(result);
            result.RefreshChecksum();
            built = result; builtRevision = draftRevision;
            return result.Clone();
        }
        var moveLabels = new List<TextView>();
        async void RefreshReport()
        {
            int version = ++draftRevision;
            status.Text = "正在检查合法性…";
            for (int i = 0; i < moveLabels.Count; i++) moveLabels[i].Text = $"招式 {i + 1}";
            await Task.Delay(350);
            if (version != draftRevision || IsDestroyed || !editing) return;
            try
            {
                var copy = Capture();
                var report = await Task.Run(() => EntityWorkshop.Analyze(copy, s.Save));
                if (version != draftRevision || IsDestroyed) return;
                status.Text = "合法性 · " + report.Status + "　›";
                for (int i = 0; i < moveLabels.Count; i++)
                {
                    if (copy.GetMove(i) == 0 || report.ValidMoves < 0) continue;
                    bool valid = (report.ValidMoves & (1 << i)) != 0;
                    moveLabels[i].Text = $"招式 {i + 1} · {(valid ? "合法" : "未通过")}";
                }
            }
            catch (Exception) { if (version == draftRevision && !IsDestroyed) status.Text = "合法性 · 请检查输入　›"; }
        }
        EditText Input(string label, string value, bool numeric)
        {
            var field = new EditText(this) { InputType = numeric ? InputTypes.ClassNumber : InputTypes.ClassText, Text = value };
            field.SetSingleLine(true); field.ContentDescription = label;
            field.SetTextColor(Ink); field.TextSize = 16;
            field.Background = Shape(Paper, 10, Line); field.SetMinimumHeight(Dp(48)); Pad(field, 10, 5);
            field.TextChanged += (_, _) => RefreshReport();
            return field;
        }
        void Number(LinearLayout parent, string label, int value, Action<int> set)
        {
            var field = Input(label, value.ToString(), true); field.Gravity = GravityFlags.Center;
            parent.AddView(field, Weight());
            read.Add(() => set(int.TryParse(field.Text, out int n) ? n : throw new InvalidDataException($"请输入{label}。")));
        }
        void Choice(string label, IEnumerable<ComboItem> entries, int current, Action<int> set, bool move = false)
        {
            var options = entries.ToList();
            string Name(int value) => options.FirstOrDefault(o => o.Value == value)?.Text ?? $"#{value}";
            var row = Row(group);
            var value = Text(Name(current), 15, Ink, true);
            if (move) MoveIcon(value, current, pk.Context);
            void Select(ComboItem choice)
            {
                set(choice.Value);
                value.Text = choice.Text;
                if (move) MoveIcon(value, choice.Value, pk.Context);
                RefreshReport();
            }
            Touch(row, () =>
            {
                if (!move) { SearchChoice(label, options, Select); return; }
                var snapshot = Capture();
                var revision = draftRevision;
                Work(() =>
                {
                    var legal = new LegalMoveInfo();
                    legal.ReloadMoves(new LegalityAnalysis(snapshot, s.Save.Personal));
                    return legal;
                }, legal =>
                {
                    if (revision == draftRevision)
                        SearchChoice(label, options.OrderByDescending(o => legal.CanLearn((ushort)o.Value)).ToList(), Select, legal, snapshot.Context);
                });
            }, Shape(Color.White, 10));
            row.SetMinimumHeight(Dp(49)); Pad(row, 3, 6);
            var caption = Text(label, 14, Muted);
            if (move) moveLabels.Add(caption);
            row.AddView(caption, Weight()); row.AddView(value); Space(row, 7);
            row.AddView(Text("›", 20, Muted));
        }
        group.AddView(Text("昵称", 14, Muted)); Space(group, 4);
        var nick = Input("昵称", draft.Nickname, false); group.AddView(nick); Space(group, 8);
        read.Add(() => draft.Nickname = nick.Text ?? "");
        var level = Row(group); level.AddView(Text("等级", 14, Muted), Weight());
        Number(level, "等级", draft.Level, n => draft.Level = n);
        if (pk.Format >= 3) Choice(pk.Format >= 8 ? "能力性格" : "性格", s.Choices.Natures.Where(c => c.Value is >= 0 and < 25), draft.Nature, n => draft.Nature = n);
        if (pk.Format >= 3 && pk is not (PB7 or PA8) && pk.PersonalInfo.AbilityCount > 0)
        {
            var abilities = Enumerable.Range(0, pk.PersonalInfo.AbilityCount).Select(pk.PersonalInfo.GetAbilityAtIndex).Distinct()
                .Where(i => i > 0).Select(i => new ComboItem(SaveSession.Names.Ability[i], i));
            Choice("特性", abilities, draft.Ability, n => draft.Ability = n);
        }
        if (pk.Format > 1 && pk is not (PB7 or PA8) && s.Choices.Items.Count > 1)
            Choice("携带道具", s.Choices.Items, draft.Item, n => draft.Item = n);
        void Rebuild(PKM entity) => Edit(s, entity, pos, importing);
        panels[0].AddView(ButtonFor($"更改物种 · {s.SpeciesName(pk)}", () => ChangeSpecies(s, Capture(), Rebuild)), 0);
        bool shiny = pk.IsShiny; byte gender = pk.Gender;
        var sparkle = new Switch(this) { Text = "闪光（异色）", Checked = shiny };
        sparkle.SetTextColor(Ink);
        panels[0].AddView(sparkle, 1);
        sparkle.CheckedChange += (_, e) => { shiny = e.IsChecked; RefreshReport(); };
        Choice("性别", [new("雄",0),new("雌",1),new("无性别",2)], gender, v=>gender=(byte)v);
        advanced.Add(v=>{ if (gender!=pk.Gender) v.SetSaneGender(gender); });
        group = panels[1];
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            Choice($"招式 {i+1}", s.Choices.Moves, draft.Moves[i], n => draft.Moves[index] = n, true);
        }
        if(pk.Format >= 6)
        {
            for(int i=0;i<4;i++)
            {
                int index=i, chosen=pk.GetRelearnMove(i);
                Choice($"回忆招式 {i+1}",s.Choices.Relearn,chosen,n=>chosen=n);
                advanced.Add(v=>v.SetRelearnMove(index,(ushort)chosen));
            }
        }
        string[] stats = ["HP", "攻击", "防御", "速度", pk.Format <= 2 ? "特殊" : "特攻", "特防"];
        string effort = pk switch { IAwakened => "觉醒值", IGanbaru => "奋斗值", _ when pk.Format <= 2 => "能力经验", _ => "努力值" };
        group = panels[2];
        var headings = Row(group);
        foreach (var caption in new[] { "能力", "个体值", effort })
        {
            var text = Text(caption, 13, Muted); text.Gravity = GravityFlags.Center; headings.AddView(text, Weight());
        }
        for (int i = 0; i < (pk.Format <= 2 ? 5 : 6); i++)
        {
            int index = i;
            Space(group, 6); var row = Row(group); row.AddView(Text(stats[i], 15, Ink, true), Weight());
            if (pk.Format <= 2 && i == 0)
            {
                var hp = Text($"{draft.IV[i]}（自动）", 12, Muted); hp.Gravity = GravityFlags.Center; row.AddView(hp, Weight());
            }
            else Number(row, $"{stats[i]}个体值", draft.IV[i], n => draft.IV[index] = n);
            Space(row, 5); Number(row, $"{stats[i]}{effort}", draft.Effort[i], n => draft.Effort[index] = n);
        }
        group=panels[3];
        void Property(string caption, string initial, Action<PKM,string> set, bool digits=false)
        {
            group.AddView(Text(caption,14,Muted)); var input=Input(caption,initial,digits); group.AddView(input);
            advanced.Add(v=>{string current=input.Text??""; if(current!=initial)set(v,current);});
        }
        Property("原训练家",pk.OriginalTrainerName,(v,t)=>{
            if(t.Length>v.MaxStringLengthTrainer)throw new InvalidDataException("训练家姓名太长。");
            v.OriginalTrainerName=t; if(v.OriginalTrainerName!=t)throw new InvalidDataException("游戏字库无法保存这个姓名。");
        });
        Property("TID16",pk.TID16.ToString(),(v,t)=>v.TID16=ushort.Parse(t),true);
        if(pk.Format>=3)
        {
            Property("SID16",pk.SID16.ToString(),(v,t)=>v.SID16=ushort.Parse(t),true);
            Property("PID（十六进制）",pk.PID.ToString("X8"),(v,t)=>v.PID=Convert.ToUInt32(t,16));
            if(pk.Format>=6) Property("加密常数（十六进制）",pk.EncryptionConstant.ToString("X8"),(v,t)=>v.EncryptionConstant=Convert.ToUInt32(t,16));
            var source=pk.Version; Choice("来源游戏",s.Choices.Games,(int)source,n=>source=(GameVersion)n);
            var ball=pk.Ball; Choice("精灵球",s.Choices.Balls,ball,n=>ball=(byte)n);
            advanced.Add(v=>{if(source!=pk.Version)v.Version=source;if(ball!=pk.Ball)v.Ball=ball;});
        }
        if(pk.Format>=2)
        {
            Property("相遇地点编号",pk.MetLocation.ToString(),(v,t)=>v.MetLocation=ushort.Parse(t),true);
            Property("相遇等级",pk.MetLevel.ToString(),(v,t)=>v.MetLevel=byte.Parse(t),true);
        }
        if(pk.Format>=4)
        {
            Property("蛋的地点编号",pk.EggLocation.ToString(),(v,t)=>v.EggLocation=ushort.Parse(t),true);
            static DateOnly? Date(string t)=>string.IsNullOrWhiteSpace(t)?null:DateOnly.ParseExact(t,"yyyy-MM-dd");
            Property("相遇日期 YYYY-MM-DD",pk.MetDate?.ToString("yyyy-MM-dd")??"",(v,t)=>v.MetDate=Date(t));
            Property("蛋的日期 YYYY-MM-DD",pk.EggMetDate?.ToString("yyyy-MM-dd")??"",(v,t)=>v.EggMetDate=Date(t));
        }
        group.AddView(ButtonFor("奖章与世代专有字段",()=>SpecialFields(Capture(), Rebuild)));
        group.AddView(ButtonFor("导入 Showdown 配置",()=>PasteSet(Capture(),Rebuild)));
        group.AddView(ButtonFor("复制 Showdown 配置",()=>CopyText(new ShowdownSet(Capture()).Text)));
        advanced.Add(v => { if (shiny != pk.IsShiny && v.IsShiny != shiny) v.SetIsShiny(shiny); });
        readDraft=Capture;
        void Export()
        {
            var entity=Capture();
            Work(()=>EntityWorkshop.Analyze(entity,s.Save),r=>{
                void Write(){exportDraft=entity;Pick(WriteDraft);}
                if(r.Passed) Write(); else Confirm(r.Summary,"仍然导出",Write);
            });
        }
        if (pos.HasValue) group.AddView(ButtonFor("另存为单只文件",Export));
        if (pos == null && session is { } target)
            footer.AddView(ButtonFor("选择队伍或盒子位置写入",()=>{var value=EntityWorkshop.Convert(Capture(),target.Save);PickTarget(target,p=>ApplyChecked(target,p,value,true));}));
        RefreshReport();
        footer.SetBackgroundColor(Color.White); Pad(footer, 16, 8);
        var actions = Row(footer);
        if (pos.HasValue) { actions.AddView(ButtonFor("返回", LeaveDraft), Weight()); Space(actions, 8); }
        actions.AddView(ButtonFor(pos.HasValue ? "应用到当前位置" : "导出单只文件", () =>
        {
            if(pos is Position destination) ApplyChecked(s,destination,Capture(),importing);
            else Export();
        }, true), new LinearLayout.LayoutParams(0, -2, 2));
    }

    void SearchChoice(string title, List<ComboItem> choices, Action<ComboItem> select, LegalMoveInfo? legal = null, EntityContext context = default)
    {
        var layout = Stack(); Pad(layout, 16, 6);
        var filter = new EditText(this) { Hint = "搜索名称或编号" };
        filter.SetSingleLine(true);
        var list = new ListView(this);
        layout.AddView(filter);
        if (legal != null) layout.AddView(Text("浅绿色表示当前宝可梦可学", 13, Muted));
        layout.AddView(list);
        var visible = choices;
        void Filter(string query)
        {
            visible = choices.Where(c => c.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || c.Value.ToString() == query).ToList();
            list.Adapter = legal != null ? new MoveRows(this, visible, legal, context) : new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleListItem1, visible.Select(c => c.Text).ToArray());
        }
        Filter("");
        filter.TextChanged += (_, _) => Filter(filter.Text?.Trim() ?? "");
        var dialog = new AlertDialog.Builder(this).SetCustomTitle(Heading(title))!.SetView(layout)!.SetNegativeButton("取消", (_, _) => { })!.Create()!;
        list.ItemClick += (_, e) => { select(visible[e.Position]); dialog.Dismiss(); };
        dialog.Show();
    }
}
