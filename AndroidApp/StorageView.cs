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
        BeginPage();
        if (session is not { } s)
        {
            Banner("宝可梦存档", "查看队伍、整理盒子与编辑成员", null, null, true);
            Space(page, 16);
            var panel = Stack(); panel.Background = Shape(Color.White, 17, Line); Pad(panel, 18, 18);
            page.AddView(panel);
            panel.AddView(Text("选择设备上的游戏存档", 18, Ink, true));
            Space(panel, 6);
            panel.AddView(Text("支持游戏内保存的 .sav 文件，以及名为 main 的存档。", 14, Muted));
            Space(panel, 16); panel.AddView(ButtonFor("打开存档", () => Pick(OpenSave), true));
            Space(page, 12); page.AddView(ButtonFor("创建宝可梦", Standalone));
            Space(page, 8); page.AddView(ButtonFor("打开单只文件", () => Pick(OpenSingle)));
            return;
        }
        PKM? lead = s.Save.HasParty && s.Save.PartyCount > 0 ? s.Read(new Position(-1, 0)) : null;
        Banner("宝可梦 · " + s.VersionName, $"训练家　{s.Save.OT}", s.FileName, lead);
        Space(page, 10);
        if (s.Dirty) { page.AddView(Text("●  尚未导出", 13, Accent, true)); Space(page, 6); }
        var files = Row(page);
        files.AddView(ButtonFor("打开其他存档", () => Leave(() => Pick(OpenSave))), Weight());
        Space(files, 8); files.AddView(ButtonFor("导出存档副本", () => Pick(WriteSave), true), Weight());
        Space(page, 7); page.AddView(ButtonFor("存档工具", SaveTools));
        if (moving is Position src)
        {
            Space(page, 10);
            var note = Stack(); note.Background = Shape(Tint, 14); Pad(note, 12, 10); page.AddView(note);
            note.AddView(Text($"从{src}移动或交换，请选择目标位置。", 14, Ink)); Space(note, 4);
            note.AddView(ButtonFor("取消移动", () => { moving = null; Home(); }));
        }
        if (box < 0 && !s.Save.HasParty && s.Save.HasBox) box = 0;
        Space(page, 16);
        var tabs = Row(page);
        if (s.Save.HasParty) tabs.AddView(ButtonFor($"队伍  {s.Save.PartyCount}", () => { box = -1; Home(); }, box < 0), Weight());
        if (s.Save.HasBox && s.Save.BoxCount > 0)
        {
            if (s.Save.HasParty) Space(tabs, 7);
            tabs.AddView(ButtonFor(box < 0 ? $"盒子  {s.Save.BoxCount}  ▾" : $"盒子  {box + 1} / {s.Save.BoxCount}  ▾", Boxes, box >= 0), Weight());
        }
        if (box < 0 && !s.Save.HasParty || box >= 0 && !s.Save.HasBox) return;
        Space(page, 10);
        int count = box < 0 ? Math.Min(6, s.Save.PartyCount + 1) : s.Save.BoxSlotCount;
        int columns = Math.Clamp((Resources!.Configuration!.ScreenWidthDp - 26) / 81, 3, 8);
        LinearLayout? row = null;
        for (int i = 0; i < count; i++)
        {
            var pos = new Position(box, i);
            if (box >= 0)
            {
                if (i % columns == 0) { if (i > 0) Space(page, 7); row = Row(page); }
                else Space(row!, 6);
            }
            else if (i > 0) Space(page, 7);
            SlotCard(row ?? page, pos, s.Read(pos));
        }
        if (row != null && count % columns != 0)
            for (int i = count % columns; i < columns; i++) { Space(row, 6); row.AddView(new Space(this), Weight()); }
    }
}
