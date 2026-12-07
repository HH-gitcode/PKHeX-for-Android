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
            session = new SaveSession(BlankSaveFile.Get(Latest.Version, null), "");
            box = 0;
            ResumeEditor(session);
            return;
        }
        PKM? lead = s.Save.HasParty && s.Save.PartyCount > 0 ? s.Read(new Position(-1, 0)) : null;
        Banner((s.FileName.Length == 0 ? "空白存档 · " : "宝可梦 · ") + s.VersionName, $"训练家　{s.Save.OT}", s.FileName, lead);
        Space(page, 10);
        if (s.Dirty) { page.AddView(Text(s.FileName.Length == 0 ? "临时盒子 · 请导出需要保留的个体或盒子" : "●  修改已应用，请导出存档副本", 13, Accent, true)); Space(page, 6); }
        var files = Row(page);
        files.AddView(ButtonFor("文件", () => WorkspaceFiles(s)), Weight());
        Space(files, 8); files.AddView(ButtonFor("个体编辑", () => ResumeEditor(s)), Weight());
        if (s.FileName.Length > 0) page.AddView(ButtonFor("导出存档副本", () => Pick(WriteSave), true));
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
        page.AddView(Text(moving.HasValue ? "点选目标位置" : box < 0 ? "点选队员进行编辑或管理" : "点选成员进行编辑，点空位创建或导入", 13, Muted)); Space(page, 6);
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
