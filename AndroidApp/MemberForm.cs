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
        activeEditSession = s;
        activeEditPos = pos;
        activeEditImporting = importing;
        lastValidDraft = pk.Clone();
        initialDraftBytes = SaveSession.ExportEntity(pk);
        var draft = new MemberEdits(pk);
        editing = true;
        string contextLabel = pos?.ToString() ?? (!ReferenceEquals(s, session) ? $"独立草稿 · {s.VersionName}" : session?.FileName == "" ? $"空白存档 · {s.VersionName}" : s.VersionName);
        Action<PKM>? rebuildRef = null;
        var navActions = pos == null
            ? new (string Caption, Action Run)[] { ("文件", () => WorkspaceFiles(s)), ("盒子与存档", () => { RememberDraft(s); Home(); }) }
            : new (string Caption, Action Run)[] { ("‹ 返回", LeaveDraft) };
        var (bannerTitle, bannerDetails, status, stageAccent) = BeginPokemonStagePage(
            pk,
            $"{contextLabel}　·　Lv.{pk.CurrentLevel}{(pk.IsShiny ? "　★" : "")}",
            navActions,
            () => { if (readDraft != null && rebuildRef != null) AnalyzeMember(readDraft(), s, rebuildRef); },
            () => { if (readDraft != null && rebuildRef != null) ChangeSpecies(s, readDraft(), rebuildRef); });

        // Minimalist underline tab bar integrated directly into top of rising sheet (zero boxed-in cards!)
        Space(page, 6);
        var tabBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        Pad(tabBar, 12, 0);
        page.AddView(tabBar);
        var tabDivider = new View(this);
        tabDivider.SetBackgroundColor(Line);
        page.AddView(tabDivider, -1, 1);

        var panels = new[] { Stack(), Stack(), Stack(), Stack() };
        foreach (var panel in panels)
        {
            Pad(panel, 18, 14);
            page.AddView(panel);
        }
        string[] captions = ["资料", "招式", "能力", "来源"];
        var tabLabels = new TextView[captions.Length];
        var tabIndicators = new View[captions.Length];
        int currentTab = -1;
        Action? onStatsShown = null;
        void SelectPanel(int index)
        {
            bool changed = currentTab != index && currentTab >= 0;
            currentTab = index;
            for (int i = 0; i < panels.Length; i++)
            {
                bool active = index == i;
                panels[i].Visibility = active ? ViewStates.Visible : ViewStates.Gone;
                if (active && changed) AnimateIn(panels[i]);
                tabLabels[i].SetTextColor(active ? stageAccent : Muted);
                tabLabels[i].SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), active ? TypefaceStyle.Bold : TypefaceStyle.Normal);
                tabIndicators[i].Visibility = active ? ViewStates.Visible : ViewStates.Invisible;
            }
            if (index == 2) onStatsShown?.Invoke();
        }
        for (int i = 0; i < captions.Length; i++)
        {
            int index = i;
            var col = new LinearLayout(this) { Orientation = Orientation.Vertical };
            col.SetGravity(GravityFlags.CenterHorizontal);
            var lbl = Text(captions[i], 14, Muted);
            lbl.Gravity = GravityFlags.Center;
            Pad(lbl, 4, 12);
            var bar = new View(this) { Background = Shape(stageAccent, 100) };
            col.AddView(lbl, new LinearLayout.LayoutParams(-1, -2));
            col.AddView(bar, new LinearLayout.LayoutParams(Dp(28), Dp(3)));
            Touch(col, () => { Haptic(col); SelectPanel(index); }, Shape(Color.Transparent, 10));
            tabLabels[i] = lbl;
            tabIndicators[i] = bar;
            tabBar.AddView(col, Weight());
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
            lastValidDraft = result.Clone();
            return result.Clone();
        }

        var moveLabels = new List<TextView>();
        TextView? hpAutoText = null;
        TextView? evSummaryText = null;
        View? evFillBar = null;
        FrameLayout? evTrackBar = null;
        var statNameLabels = new List<TextView>();
        var statValueLabels = new List<TextView>();
        var statFillBars = new List<View>();
        var statTracks = new List<FrameLayout>();
        var ivFields = new List<EditText>();
        var evFields = new List<EditText>();
        string[] baseStatNames = ["HP", "攻击", "防御", "速度", pk.Format <= 2 ? "特殊" : "特攻", "特防"];
        Color[] statBarColors =
        [
            Color.Rgb(239, 68, 68),   // HP
            Color.Rgb(249, 115, 22),  // Atk
            Color.Rgb(234, 179, 8),   // Def
            Color.Rgb(236, 72, 153),  // Spe
            Color.Rgb(59, 130, 246),  // SpA
            Color.Rgb(34, 197, 94),   // SpD
        ];

        void UpdateStatVisuals(PKM entity)
        {
            if (evSummaryText != null && evFillBar != null && evTrackBar != null)
            {
                int total = Enumerable.Range(0, 6).Sum(entity.GetEV);
                evSummaryText.Text = $"努力值　{total} / 510";
                Color barColor = total > 510 ? BadFg : total == 510 ? OkFg : Accent;
                evSummaryText.SetTextColor(total > 510 ? BadFg : total == 510 ? OkFg : Muted);
                evFillBar.Background = Shape(barColor, 100);
                float ratio = Math.Clamp(total / 510f, 0f, 1f);
                evTrackBar.Post(() =>
                {
                    int w = evTrackBar.Width;
                    if (w > 0) AnimateBarWidth(evFillBar, Math.Max(total > 0 ? Dp(6) : 0, (int)(w * ratio)), Dp(7));
                });
            }
            if (statNameLabels.Count > 0 && entity.Format >= 3)
            {
                int nat = (int)entity.StatAlignment;
                int up = nat is >= 0 and < 25 ? (nat / 5) + 1 : -1;
                int down = nat is >= 0 and < 25 ? (nat % 5) + 1 : -1;
                for (int i = 0; i < statNameLabels.Count && i < 6; i++)
                {
                    if (up != down && i == up)
                    {
                        statNameLabels[i].Text = baseStatNames[i] + " ▲";
                        statNameLabels[i].SetTextColor(BoostFg);
                    }
                    else if (up != down && i == down)
                    {
                        statNameLabels[i].Text = baseStatNames[i] + " ▼";
                        statNameLabels[i].SetTextColor(HinderFg);
                    }
                    else
                    {
                        statNameLabels[i].Text = baseStatNames[i];
                        statNameLabels[i].SetTextColor(Ink);
                    }
                }
            }
            if (statValueLabels.Count > 0)
            {
                Span<ushort> computed = stackalloc ushort[6];
                entity.LoadStats(entity.PersonalInfo, computed);
                for (int i = 0; i < statValueLabels.Count && i < 6; i++)
                {
                    ushort val = computed[i];
                    statValueLabels[i].Text = val.ToString();
                    var fill = statFillBars[i];
                    var track = statTracks[i];
                    float ratio = Math.Clamp(val / 350f, 0.04f, 1f);
                    track.Post(() =>
                    {
                        int w = track.Width;
                        if (w > 0) AnimateBarWidth(fill, Math.Max(Dp(6), (int)(w * ratio)), Dp(5));
                    });
                }
            }
        }

        async void RefreshReport()
        {
            int version = ++draftRevision;
            StyleStageStatusPill(status, null, "检查中…");
            for (int i = 0; i < moveLabels.Count; i++) moveLabels[i].Text = $"招式 {i + 1}";
            await Task.Delay(350);
            if (version != draftRevision || IsDestroyed || !editing) return;
            try
            {
                var copy = Capture();
                bannerTitle.Text = MemberName(copy);
                bannerDetails.Text = $"{contextLabel}　·　Lv.{copy.CurrentLevel}{(copy.IsShiny ? "　★" : "")}";
                if (hpAutoText != null) hpAutoText.Text = $"{copy.IV_HP}（自动）";
                UpdateStatVisuals(copy);
                var report = await Task.Run(() => EntityWorkshop.Analyze(copy, s.Save));
                if (version != draftRevision || IsDestroyed) return;
                StyleStageStatusPill(status, report.Passed, "合法性 · " + report.Status + " ›");
                for (int i = 0; i < moveLabels.Count; i++)
                {
                    if (copy.GetMove(i) == 0 || report.ValidMoves < 0) continue;
                    bool valid = (report.ValidMoves & (1 << i)) != 0;
                    moveLabels[i].Text = $"招式 {i + 1} · {(valid ? "合法" : "未通过")}";
                    moveLabels[i].SetTextColor(valid ? OkFg : BadFg);
                }
            }
            catch (Exception)
            {
                if (version == draftRevision && !IsDestroyed)
                    StyleStageStatusPill(status, false, "合法性 · 请检查输入 ›");
            }
        }

        EditText Input(string label, string value, bool numeric)
        {
            var field = new EditText(this) { InputType = numeric ? InputTypes.ClassNumber : InputTypes.ClassText, Text = value };
            field.SetSingleLine(true); field.ContentDescription = label;
            field.SetTextColor(Ink); field.SetHintTextColor(Muted); field.TextSize = 15;
            if (numeric) field.FontFeatureSettings = "tnum";
            field.Background = Shape(SurfaceAlt, 10); field.SetMinimumHeight(Dp(42)); Pad(field, 11, 5);
            field.FocusChange += (_, e) => field.Background = e.HasFocus ? Shape(CardBg, 10, Accent, 2) : Shape(SurfaceAlt, 10);
            field.TextChanged += (_, _) => RefreshReport();
            return field;
        }
        EditText Number(LinearLayout parent, string label, int value, Action<int> set)
        {
            var field = Input(label, value.ToString(), true); field.Gravity = GravityFlags.Center;
            parent.AddView(field, Weight());
            read.Add(() => set(int.TryParse(field.Text, out int n) ? n : throw new InvalidDataException($"请输入{label}。")));
            return field;
        }
        void Divider(LinearLayout parent)
        {
            var line = new View(this);
            line.SetBackgroundColor(Line);
            parent.AddView(line, -1, 1);
        }
        void Choice(string label, IEnumerable<ComboItem> entries, int current, Action<int> set, bool move = false, bool ball = false)
        {
            var options = entries.ToList();
            string Name(int value) => options.FirstOrDefault(o => o.Value == value)?.Text ?? $"#{value}";
            var row = Row(group);
            var value = Text(Name(current), 14, Ink, true);
            if (move) MoveIcon(value, current, pk.Context);
            else if (ball) BallIcon(value, current);
            void Select(ComboItem choice)
            {
                set(choice.Value);
                value.Text = choice.Text;
                if (move) MoveIcon(value, choice.Value, pk.Context);
                else if (ball) BallIcon(value, choice.Value);
                RefreshReport();
            }
            Touch(row, () =>
            {
                if (!move) { SearchChoice(label, options, Select, ball: ball); return; }
                var snapshot = Capture();
                var revision = draftRevision;
                Work(() => EntityWorkshop.GetLegalMoves(snapshot, s.Save), legal =>
                {
                    if (revision == draftRevision)
                        SearchChoice(label, options.OrderByDescending(o => legal.CanLearn((ushort)o.Value)).ToList(), Select, legal, snapshot.Context);
                });
            }, Shape(CardBg, 10));
            row.SetMinimumHeight(Dp(46)); Pad(row, 4, 6);
            var caption = Text(label, 14, Muted);
            if (move) moveLabels.Add(caption);
            row.AddView(caption, Weight()); row.AddView(value); Space(row, 6);
            row.AddView(Chevron());
        }

        // Tab 0: 资料
        group.AddView(Text("昵称", 13, Muted)); Space(group, 4);
        var nick = Input("昵称", draft.Nickname, false); group.AddView(nick); Space(group, 10);
        read.Add(() => draft.Nickname = nick.Text ?? "");
        var level = Row(group); level.AddView(Text("等级", 14, Muted), Weight());
        Number(level, "等级", draft.Level, n => draft.Level = n);
        Space(group, 6); Divider(group);
        if (pk.Format >= 8)
        {
            var natures = s.Choices.Natures.Where(c => c.Value is >= 0 and < 25).ToList();
            Choice("原始性格", natures, draft.OriginalNature, n => draft.OriginalNature = n);
            Divider(group);
            Choice("能力性格（薄荷）", natures, draft.Nature, n => draft.Nature = n);
        }
        else if (pk.Format >= 3)
        {
            Choice("性格", s.Choices.Natures.Where(c => c.Value is >= 0 and < 25), draft.Nature, n => draft.Nature = n);
        }
        if (pk.Format >= 3 && pk is not (PB7 or PA8) && pk.PersonalInfo.AbilityCount > 0)
        {
            Divider(group);
            int abilityCount = pk.PersonalInfo.AbilityCount;
            var abilities = Enumerable.Range(0, abilityCount).Select(idx =>
            {
                int id = pk.PersonalInfo.GetAbilityAtIndex(idx);
                string abilityName = id > 0 && id < SaveSession.Names.Ability.Count ? SaveSession.Names.Ability[id] : $"#{id}";
                string tag = idx == 2 ? "隐藏" : $"槽位 {idx + 1}";
                return new ComboItem($"{abilityName}（{tag}）", idx);
            }).ToList();
            Choice("特性", abilities, draft.AbilityIndex, n => draft.AbilityIndex = n);
        }
        if (pk.Format > 1 && pk is not (PB7 or PA8) && s.Choices.Items.Count > 1)
        {
            Divider(group);
            Choice("携带道具", s.Choices.Items, draft.Item, n => draft.Item = n);
        }
        void Rebuild(PKM entity) => Edit(s, entity, pos, importing);
        rebuildRef = Rebuild;
        var speciesRow = Row(panels[0]);
        Touch(speciesRow, () => ChangeSpecies(s, Capture(), Rebuild), Shape(CardBg, 10));
        speciesRow.SetMinimumHeight(Dp(46)); Pad(speciesRow, 4, 6);
        speciesRow.AddView(Text("物种与形态", 14, Muted), Weight());
        speciesRow.AddView(Text(s.SpeciesName(pk), 14, stageAccent, true));
        Space(speciesRow, 6); speciesRow.AddView(Chevron());
        panels[0].RemoveView(speciesRow);
        panels[0].AddView(speciesRow, 0);
        var spDiv = new View(this); spDiv.SetBackgroundColor(Line);
        panels[0].AddView(spDiv, 1, new LinearLayout.LayoutParams(-1, 1));
        bool shiny = pk.IsShiny; byte gender = pk.Gender;
        var sparkleRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        sparkleRow.SetGravity(GravityFlags.CenterVertical);
        Pad(sparkleRow, 4, 8);
        var sparkle = new Switch(this) { Text = "闪光（异色）", Checked = shiny };
        sparkle.SetTextColor(Ink); sparkle.TextSize = 14;
        sparkleRow.AddView(sparkle, new LinearLayout.LayoutParams(-1, -2));
        panels[0].AddView(sparkleRow, 2);
        sparkle.CheckedChange += (_, e) => { shiny = e.IsChecked; RefreshReport(); };
        Divider(group);
        Choice("性别", [new("雄", 0), new("雌", 1), new("无性别", 2)], gender, v => gender = (byte)v);
        advanced.Add(v => { if (gender != pk.Gender) v.SetSaneGender(gender); });

        // Tab 1: 招式
        group = panels[1];
        for (int i = 0; i < 4; i++)
        {
            if (i > 0) { Space(group, 4); Divider(group); Space(group, 4); }
            int index = i;
            Choice($"招式 {i + 1}", s.Choices.Moves, draft.Moves[i], n => draft.Moves[index] = n, true);
            var ppRow = Row(group);
            Pad(ppRow, 4, 2);
            ppRow.AddView(Text($"招式 {i + 1} PP 提升", 12, Muted), Weight());
            Button? ppBtn = null;
            ppBtn = TopChip($"PP↑ {draft.MovePPUps[index]}", () =>
            {
                Haptic(ppBtn!);
                draft.MovePPUps[index] = (draft.MovePPUps[index] + 1) % 4;
                ppBtn!.Text = $"PP↑ {draft.MovePPUps[index]}";
                RefreshReport();
            });
            ppRow.AddView(ppBtn);
        }
        if (pk.Format >= 6)
        {
            Space(group, 10); Divider(group); Space(group, 8);
            group.AddView(Text("回忆招式", 13, Muted, true)); Space(group, 4);
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) Divider(group);
                int index = i, chosen = pk.GetRelearnMove(i);
                Choice($"回忆招式 {i + 1}", s.Choices.Relearn, chosen, n => chosen = n);
                advanced.Add(v => v.SetRelearnMove(index, (ushort)chosen));
            }
        }

        // Tab 2: 能力
        string effort = pk switch { IAwakened => "觉醒值", IGanbaru => "奋斗值", _ when pk.Format <= 2 => "能力经验", _ => "努力值" };
        group = panels[2];
        var presetHeader = Row(group);
        if (pk.Format >= 3 && pk is not (IAwakened or IGanbaru))
        {
            evSummaryText = Tnum(Text("努力值　0 / 510", 12, Muted, true));
            presetHeader.AddView(evSummaryText, Weight());
        }
        else
        {
            presetHeader.AddView(Text("快捷操作", 12, Muted, true), Weight());
        }
        presetHeader.AddView(TopChip("满个体", () =>
        {
            Haptic(presetHeader);
            string max = pk.MaxIV.ToString();
            foreach (var f in ivFields) f.Text = max;
        }));
        Space(presetHeader, 5);
        presetHeader.AddView(TopChip($"清零{effort}", () =>
        {
            Haptic(presetHeader);
            foreach (var f in evFields) f.Text = "0";
        }));
        if (pk.Format >= 3 && pk is not (IAwakened or IGanbaru))
        {
            Space(group, 6);
            evTrackBar = new FrameLayout(this) { Background = Shape(SurfaceAlt, 100) };
            evFillBar = new View(this) { Background = Shape(Accent, 100) };
            evTrackBar.AddView(evFillBar, new FrameLayout.LayoutParams(0, Dp(7)));
            group.AddView(evTrackBar, new LinearLayout.LayoutParams(-1, Dp(7)));
        }
        Space(group, 12);
        var headings = Row(group);
        var hStat = Text("能力 / 实数", 12, Muted, true); headings.AddView(hStat, Weight(1.2f));
        var hIv = Text("个体值", 12, Muted, true); hIv.Gravity = GravityFlags.Center; headings.AddView(hIv, Weight());
        Space(headings, 6);
        var hEv = Text(effort, 12, Muted, true); hEv.Gravity = GravityFlags.Center; headings.AddView(hEv, Weight());

        for (int i = 0; i < (pk.Format <= 2 ? 5 : 6); i++)
        {
            int index = i;
            Space(group, 8);
            var row = Row(group);
            var statCol = Stack();
            var statTop = Row(statCol);
            var nameLbl = Text(baseStatNames[i], 14, Ink, true);
            statNameLabels.Add(nameLbl);
            statTop.AddView(nameLbl, Weight());
            var valText = Tnum(Text("0", 13, Muted, true));
            statValueLabels.Add(valText);
            statTop.AddView(valText);
            Space(statCol, 4);
            var track = new FrameLayout(this) { Background = Shape(SurfaceAlt, 100) };
            var fill = new View(this) { Background = Shape(statBarColors[i], 100) };
            track.AddView(fill, new FrameLayout.LayoutParams(Dp(6), Dp(5)));
            statTracks.Add(track);
            statFillBars.Add(fill);
            statCol.AddView(track, new LinearLayout.LayoutParams(-1, Dp(5)));
            row.AddView(statCol, Weight(1.2f));
            Space(row, 8);

            if (pk.Format <= 2 && i == 0)
            {
                var hp = Tnum(Text($"{draft.IV[i]}（自动）", 12, Muted)); hp.Gravity = GravityFlags.Center; row.AddView(hp, Weight());
                hpAutoText = hp;
            }
            else ivFields.Add(Number(row, $"{baseStatNames[i]}个体值", draft.IV[i], n => draft.IV[index] = n));
            Space(row, 6);
            evFields.Add(Number(row, $"{baseStatNames[i]}{effort}", draft.Effort[i], n => draft.Effort[index] = n));
        }
        if (pk is IHyperTrain ht)
        {
            Space(group, 14); Divider(group); Space(group, 10);
            group.AddView(Text("王冠特训（点击切换）", 13, Muted, true));
            Space(group, 8);
            bool[] hyper = [ht.HT_HP, ht.HT_ATK, ht.HT_DEF, ht.HT_SPE, ht.HT_SPA, ht.HT_SPD];
            string[] htNames = ["HP", "攻击", "防御", "速度", "特攻", "特防"];
            for (int r = 0; r < 2; r++)
            {
                if (r > 0) Space(group, 6);
                var htRow = Row(group);
                for (int c = 0; c < 3; c++)
                {
                    int idx = r * 3 + c;
                    if (c > 0) Space(htRow, 6);
                    Button? b = null;
                    void StyleHyper()
                    {
                        b!.Text = htNames[idx] + (hyper[idx] ? " ✓" : "");
                        b.SetTextColor(hyper[idx] ? AccentOn : Ink);
                        b.Background = new Android.Graphics.Drawables.RippleDrawable(
                            Android.Content.Res.ColorStateList.ValueOf(RippleColor),
                            Shape(hyper[idx] ? Accent : SurfaceAlt, 11), null);
                    }
                    b = ButtonFor("", () => { Haptic(b!); hyper[idx] = !hyper[idx]; StyleHyper(); RefreshReport(); });
                    b.Elevation = 0;
                    b.SetMinimumHeight(Dp(40));
                    StyleHyper();
                    htRow.AddView(b, Weight());
                }
            }
            advanced.Add(v =>
            {
                if (v is IHyperTrain t)
                {
                    t.HT_HP = hyper[0]; t.HT_ATK = hyper[1]; t.HT_DEF = hyper[2];
                    t.HT_SPE = hyper[3]; t.HT_SPA = hyper[4]; t.HT_SPD = hyper[5];
                }
            });
        }

        // Tab 3: 来源
        group = panels[3];
        void Property(string caption, string initial, Action<PKM, string> set, bool digits = false)
        {
            Space(group, 6);
            group.AddView(Text(caption, 13, Muted)); Space(group, 4);
            var input = Input(caption, initial, digits); group.AddView(input);
            advanced.Add(v => { string current = input.Text ?? ""; if (current != initial) set(v, current); });
        }
        Property("原训练家", pk.OriginalTrainerName, (v, t) =>
        {
            if (t.Length > v.MaxStringLengthTrainer) throw new InvalidDataException("训练家姓名太长。");
            v.OriginalTrainerName = t; if (v.OriginalTrainerName != t) throw new InvalidDataException("游戏字库无法保存这个姓名。");
        });
        Property("TID16", pk.TID16.ToString(), (v, t) => v.TID16 = ushort.Parse(t), true);
        var source = pk.Version;
        var refreshLocations = new List<Action>();
        if (pk.Format >= 3)
        {
            Property("SID16", pk.SID16.ToString(), (v, t) => v.SID16 = ushort.Parse(t), true);
            Property("PID（十六进制）", pk.PID.ToString("X8"), (v, t) => v.PID = Convert.ToUInt32(t, 16));
            if (pk.Format >= 6) Property("加密常数（十六进制）", pk.EncryptionConstant.ToString("X8"), (v, t) => v.EncryptionConstant = Convert.ToUInt32(t, 16));
            Space(group, 8); Divider(group);
            Choice("来源游戏", s.Choices.Games, (int)source, n => { source = (GameVersion)n; foreach (var r in refreshLocations) r(); });
            Divider(group);
            var ball = pk.Ball; Choice("精灵球", s.Choices.Balls, ball, n => ball = (byte)n, ball: true);
            advanced.Add(v => { if (source != pk.Version) v.Version = source; if (ball != pk.Ball) v.Ball = ball; });
        }
        void LocationChoice(string label, ushort initial, bool egg, Action<PKM, ushort> apply)
        {
            ushort current = initial;
            IReadOnlyList<ComboItem> List()
            {
                var ver = source.IsValidSavedVersion() ? source : s.Save.Version;
                return SaveSession.Chinese.Met.GetLocationList(ver, pk.Context, egg);
            }
            string LocName(ushort id) => List().FirstOrDefault(o => o.Value == id)?.Text ?? $"编号 {id}";
            Divider(group);
            var row = Row(group);
            var value = Text(LocName(current), 14, Ink, true);
            void SetLoc(ushort id) { current = id; value.Text = LocName(id); RefreshReport(); }
            refreshLocations.Add(() => value.Text = LocName(current));
            Touch(row, () =>
            {
                var options = List().ToList();
                options.Add(new("手动输入编号…", -1));
                SearchChoice(label, options, c =>
                {
                    if (c.Value == -1) Ask($"{label}编号", current.ToString(), t => SetLoc(ushort.Parse(t)));
                    else SetLoc((ushort)c.Value);
                });
            }, Shape(CardBg, 10));
            row.SetMinimumHeight(Dp(46)); Pad(row, 4, 6);
            row.AddView(Text(label, 14, Muted), Weight()); row.AddView(value); Space(row, 6);
            row.AddView(Chevron());
            advanced.Add(v => { if (current != initial) apply(v, current); });
        }
        if (pk.Format >= 2)
        {
            LocationChoice("相遇地点", pk.MetLocation, false, (v, id) => v.MetLocation = id);
            Property("相遇等级", pk.MetLevel.ToString(), (v, t) => v.MetLevel = byte.Parse(t), true);
        }
        if (pk.Format >= 4)
        {
            Space(group, 6);
            LocationChoice("蛋的地点", pk.EggLocation, true, (v, id) => v.EggLocation = id);
            static DateOnly? Date(string t) => string.IsNullOrWhiteSpace(t) ? null : DateOnly.ParseExact(t, "yyyy-MM-dd");
            Property("相遇日期 YYYY-MM-DD", pk.MetDate?.ToString("yyyy-MM-dd") ?? "", (v, t) => v.MetDate = Date(t));
            Property("蛋的日期 YYYY-MM-DD", pk.EggMetDate?.ToString("yyyy-MM-dd") ?? "", (v, t) => v.EggMetDate = Date(t));
        }
        Space(group, 10);
        group.AddView(ButtonFor("奖章与世代专有字段", () => SpecialFields(Capture(), Rebuild)));
        Space(group, 6);
        var sdRow = Row(group);
        sdRow.AddView(ButtonFor("导入 Showdown", () => PasteSet(Capture(), Rebuild)), Weight());
        Space(sdRow, 6);
        sdRow.AddView(ButtonFor("复制 Showdown", () => CopyText(new ShowdownSet(Capture()).Text)), Weight());
        advanced.Add(v => { if (shiny != pk.IsShiny && v.IsShiny != shiny) v.SetIsShiny(shiny); });
        readDraft = Capture;
        void Export()
        {
            var entity = Capture();
            Work(() => EntityWorkshop.Analyze(entity, s.Save), r =>
            {
                void Write() { exportDraft = entity; Pick(WriteDraft); }
                if (r.Passed) Write(); else Confirm(r.Summary, "仍然导出", Write);
            });
        }
        if (pos.HasValue) { Space(group, 6); group.AddView(ButtonFor("另存为单只文件", Export)); }

        // Initial stat visuals + legality check
        onStatsShown = () => { try { UpdateStatVisuals(Capture()); } catch (Exception) { } };
        UpdateStatVisuals(pk);
        RefreshReport();

        // Elevated sticky bottom action bar
        var topLine = new View(this);
        topLine.SetBackgroundColor(Line);
        footer.AddView(topLine, -1, 1);
        var footerBody = Stack();
        footerBody.SetBackgroundColor(CardBg);
        Pad(footerBody, 14, 10);
        footer.AddView(footerBody);
        var actions = Row(footerBody);
        if (pos == null && session is { } target)
        {
            string writeCaption = ReferenceEquals(s, target) ? "写入队伍或盒子" : $"写入 {target.VersionName}";
            actions.AddView(ButtonFor(writeCaption, () =>
            {
                var value = EntityWorkshop.Convert(Capture(), target.Save);
                PickTarget(target, p => ApplyChecked(target, p, value, true));
            }), Weight());
            Space(actions, 8);
        }
        else if (pos.HasValue)
        {
            actions.AddView(ButtonFor("返回", LeaveDraft), Weight());
            Space(actions, 8);
        }
        var primaryBtn = ButtonFor(pos.HasValue ? "应用到当前位置" : "导出单只文件", () =>
        {
            if (pos is Position destination) ApplyChecked(s, destination, Capture(), importing);
            else Export();
        }, true);
        primaryBtn.Background = new Android.Graphics.Drawables.RippleDrawable(
            Android.Content.Res.ColorStateList.ValueOf(Color.Argb(44, 255, 255, 255)),
            Shape(stageAccent, 13), null);
        primaryBtn.SetTextColor(Color.White);
        actions.AddView(primaryBtn, Weight());
    }

    sealed class ChoiceRows(MainActivity owner, List<ComboItem> items, bool ball = false)
        : ArrayAdapter<string>(owner, Android.Resource.Layout.SimpleListItem1, items.Select(i => i.Text).ToArray())
    {
        public override View GetView(int position, View? recycled, ViewGroup parent)
        {
            var row = (TextView)base.GetView(position, recycled, parent);
            row.SetTextColor(owner.Ink);
            row.SetBackgroundColor(owner.CardBg);
            row.TextSize = 15;
            if (ball) owner.BallIcon(row, items[position].Value);
            return row;
        }
    }

    void SearchChoice(string title, List<ComboItem> choices, Action<ComboItem> select, LegalMoveInfo? legal = null, EntityContext context = default, bool ball = false)
    {
        var layout = Stack();
        var filter = new EditText(this) { Hint = "搜索名称或编号" };
        filter.SetSingleLine(true);
        filter.SetTextColor(Ink); filter.SetHintTextColor(Muted); filter.TextSize = 15;
        filter.Background = Shape(SurfaceAlt, 12);
        filter.SetMinimumHeight(Dp(44)); Pad(filter, 12, 6);
        layout.AddView(filter);
        if (legal != null)
        {
            Space(layout, 6);
            layout.AddView(Text("浅绿色表示当前宝可梦可学", 12, OkFg, true));
        }
        Space(layout, 8);
        var list = new ListView(this) { Divider = new Android.Graphics.Drawables.ColorDrawable(Line), DividerHeight = 1 };
        int maxH = Math.Max(Dp(260), (int)(Resources!.DisplayMetrics!.HeightPixels * 0.52));
        layout.AddView(list, new LinearLayout.LayoutParams(-1, maxH));
        var visible = choices;
        void Filter(string query)
        {
            visible = choices.Where(c => c.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || c.Value.ToString() == query).ToList();
            list.Adapter = legal != null ? new MoveRows(this, visible, legal, context) : new ChoiceRows(this, visible, ball);
        }
        Filter("");
        filter.TextChanged += (_, _) => Filter(filter.Text?.Trim() ?? "");
        var dialog = CreateBottomSheet(title, layout);
        list.ItemClick += (_, e) => { select(visible[e.Position]); dialog.Dismiss(); };
        dialog.Show();
    }
}
