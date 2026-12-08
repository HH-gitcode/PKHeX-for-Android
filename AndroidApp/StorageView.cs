using Android.Graphics;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PocketEditor;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    void Home()
    {
        editing = false;
        closeDraft();
        if (session is not { } s)
        {
            session = new SaveSession(BlankSaveFile.Get(Latest.Version, null), "");
            box = 0;
            ResumeEditor(session);
            return;
        }
        if (box < 0 && !s.Save.HasParty && s.Save.HasBox) box = 0;

        Color saveAccent = BeginTrainerPassportPage(
            s,
            [
                ("文件", () => WorkspaceFiles(s)),
                ("编辑", () => ResumeEditor(s)),
                ("工具", SaveTools),
            ],
            () => Leave(() => Pick(OpenSave)),
            SwitchBlankGame,
            () => Trainer(s));

        // Integrated underline tabs (队伍 / 盒子) on the rising sheet — consistent with editor yet distinct!
        var tabBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        tabBar.Background = SheetShape(CardBg, 26);
        Pad(tabBar, 14, 6);
        page.AddView(tabBar);

        void AddStorageTab(string caption, bool active, Action onTap)
        {
            var col = new LinearLayout(this) { Orientation = Orientation.Vertical };
            col.SetGravity(GravityFlags.CenterHorizontal);
            var lbl = Tnum(Text(caption, 14, active ? saveAccent : Muted, active));
            lbl.Gravity = GravityFlags.Center;
            Pad(lbl, 6, 11);
            var ind = new View(this) { Background = Shape(saveAccent, 100) };
            ind.Visibility = active ? ViewStates.Visible : ViewStates.Invisible;
            col.AddView(lbl, new LinearLayout.LayoutParams(-1, -2));
            col.AddView(ind, new LinearLayout.LayoutParams(Dp(34), Dp(3)));
            Touch(col, () => { Haptic(col); onTap(); }, Shape(Color.Transparent, 10));
            tabBar.AddView(col, Weight());
        }

        if (s.Save.HasParty)
            AddStorageTab($"队伍　{s.Save.PartyCount}", box < 0, () => { box = -1; Home(); });
        if (s.Save.HasBox && s.Save.BoxCount > 0)
            AddStorageTab(box >= 0 ? $"盒子　{box + 1} / {s.Save.BoxCount}" : $"盒子　{s.Save.BoxCount}", box >= 0, () =>
            {
                if (box < 0) { box = 0; Home(); }
                else Boxes();
            });

        var tabDiv = new View(this);
        tabDiv.SetBackgroundColor(Line);
        page.AddView(tabDiv, -1, 1);

        var body = Stack();
        Pad(body, 14, 12);
        page.AddView(body);

        if (s.Dirty)
        {
            var dirtyPill = Text(
                s.FileName.Length == 0 ? "●  临时盒子 · 请导出需要保留的个体或盒子" : "●  修改已应用，记得点击底部导出存档副本",
                12, WarnFg, true);
            dirtyPill.Background = Shape(WarnBg, 12);
            Pad(dirtyPill, 12, 8);
            body.AddView(dirtyPill);
            Space(body, 10);
        }

        if (moving is Position src)
        {
            var note = Stack(); note.Background = Shape(Tint, 14, Accent); Pad(note, 12, 10); body.AddView(note);
            note.AddView(Text($"正在移动 {src}，请点选目标位置。", 14, Ink, true)); Space(note, 6);
            note.AddView(ButtonFor("取消移动", () => { moving = null; Home(); }));
            Space(body, 10);
        }

        if (box < 0 && !s.Save.HasParty || box >= 0 && !s.Save.HasBox) return;

        // Compact Box Quick-Switch Ribbon when viewing boxes
        if (box >= 0 && s.Save.BoxCount > 0)
        {
            var ribbon = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            ribbon.SetGravity(GravityFlags.CenterVertical);
            ribbon.Background = CardSurface(14);
            Elevate(ribbon, 1);
            Pad(ribbon, 6, 4);
            Button? prev = null;
            prev = TopChip("‹", () => { Haptic(prev!); box = (box - 1 + s.Save.BoxCount) % s.Save.BoxCount; Home(); });
            ribbon.AddView(prev);

            string boxName = s.Save is IBoxDetailName bn ? bn.GetBoxName(box) : "";
            string label = !string.IsNullOrWhiteSpace(boxName)
                ? $"{boxName}　·　第 {box + 1} / {s.Save.BoxCount} 盒  ▾"
                : $"第 {box + 1} / {s.Save.BoxCount} 盒  ▾";
            var center = Tnum(Text(label, 14, Ink, true));
            center.Gravity = GravityFlags.Center;
            Pad(center, 6, 8);
            Touch(center, Boxes, Shape(Color.Transparent, 10));
            ribbon.AddView(center, Weight());

            Button? next = null;
            next = TopChip("›", () => { Haptic(next!); box = (box + 1) % s.Save.BoxCount; Home(); });
            ribbon.AddView(next);
            body.AddView(ribbon);
            Space(body, 10);
        }

        int count = box < 0 ? Math.Min(6, s.Save.PartyCount + 1) : s.Save.BoxSlotCount;
        body.AddView(Text(moving.HasValue ? "点选目标位置完成移动或交换" : box < 0 ? "点选队员进行编辑或管理" : "点选成员编辑，点空位创建或导入", 12, Muted));
        Space(body, 8);

        var gridHost = Stack();
        body.AddView(gridHost);
        int columns = Math.Clamp((Resources!.Configuration!.ScreenWidthDp - 26) / 81, 3, 8);
        LinearLayout? row = null;
        for (int i = 0; i < count; i++)
        {
            var pos = new Position(box, i);
            if (box >= 0)
            {
                if (i % columns == 0) { if (i > 0) Space(gridHost, 7); row = Row(gridHost); }
                else Space(row!, 6);
            }
            else if (i > 0) Space(gridHost, 8);
            SlotCard(row ?? gridHost, pos, s.Read(pos));
        }
        if (row != null && count % columns != 0)
            for (int i = count % columns; i < columns; i++) { Space(row, 6); row.AddView(new Space(this), Weight()); }
        AnimateIn(gridHost);
        Space(body, 12);

        if (s.FileName.Length > 0)
        {
            var topLine = new View(this);
            topLine.SetBackgroundColor(Line);
            footer.AddView(topLine, -1, 1);
            var footerBody = Stack();
            footerBody.SetBackgroundColor(CardBg);
            Pad(footerBody, 14, 10);
            footer.AddView(footerBody);
            var exportBtn = ButtonFor("导出存档副本", () => Pick(WriteSave), true);
            exportBtn.Background = new Android.Graphics.Drawables.RippleDrawable(
                Android.Content.Res.ColorStateList.ValueOf(Color.Argb(44, 255, 255, 255)),
                Shape(saveAccent, 13), null);
            exportBtn.SetTextColor(Color.White);
            footerBody.AddView(exportBtn);
        }
    }
}
