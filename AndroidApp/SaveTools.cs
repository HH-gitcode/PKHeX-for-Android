using Android.App;
using Android.Content;
using Android.Provider;
using Android.Widget;
using PKHeX.Core;
using PocketEditor;
using Uri = Android.Net.Uri;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    const int ExportBinary=47, ImportBinary=48, OpenDirectory=49;
    string binaryName="";
    byte[]? binaryBytes;
    int binaryBox;
    void SaveTools()
    {
        var s=session!;
        var data = new List<(string Caption, Action Run)> { ("训练家资料", () => Trainer(s)), ("图鉴", () => Dex(s)) };
        if (s.Save.State.Exportable && s.Save.Inventory.Pouches.Count > 0) data.Add(("背包", () => Bag(s)));
        if (s.Save.State.Exportable && Flags(s.Save) != null) data.Add(("事件标记", () => EventFlag(s)));
        if (s.Save.HasBox) data.Add(("盒子与批量编辑", () => BoxTools(s)));
        var files = new List<(string Caption, Action Run)> { ("导出原始文件备份", () => Backup(s)), ("关闭存档并回首页", CloseSave) };
        if (s.CanUndo) files.Insert(0, ("撤销上次修改", () => { s.Undo(); Home(); }));
        if (s.CanRedo) files.Insert(0, ("重做", () => { s.Redo(); Home(); }));
        GroupedMenu("存档工具",
            ("检查存档", [("全存档合法性检查", () => WholeSave(s)), ("验证校验和", () => Message("存档校验和", s.Save.ChecksumInfo))]),
            ("编辑当前存档", data.ToArray()),
            ("查找与导入宝可梦", [("宝可梦数据库", Database), ("相遇数据库", () => SelectSpecies(s, null, true)),
                ("神秘礼物数据库", () => Gifts(s)), ("打开单只文件", () => Pick(OpenSingle))]),
            ("文件与修改记录", files.ToArray()));
    }
    void Ask(string title, string initial, Action<string> done, bool multiline = false)
    {
        var panel = Stack();
        var edit = new EditText(this) { Text = initial };
        edit.SetSingleLine(!multiline);
        edit.SetTextColor(Ink); edit.SetHintTextColor(Muted); edit.TextSize = 15;
        edit.Background = Shape(SurfaceAlt, 12, Line);
        edit.SetMinimumHeight(Dp(multiline ? 110 : 46));
        Pad(edit, 12, 8);
        panel.AddView(edit);
        CreateBottomSheet(title, panel, true, () => done(edit.Text ?? ""), "确定").Show();
    }
    void CopyText(string text)
    {
        var clipboard=(Android.Content.ClipboardManager)GetSystemService(ClipboardService)!;
        clipboard.PrimaryClip=ClipData.NewPlainText("PKHeX",text);
        Notice("已复制");
    }
    void PasteSet(PKM pk, Action<PKM> finish)
    {
        Ask("Showdown 配置","",text=>{
            var set=new ShowdownSet(text);
            if(set.InvalidLines.Count!=0 || set.Species==0)throw new InvalidDataException("配置中存在无法解析的物种或字段。");
            pk.ApplySetDetails(set);pk.RefreshChecksum();finish(pk);
        },true);
    }
    void Backup(SaveSession s)
    {
        if(originalBytes==null) throw new InvalidDataException("请重新打开原存档以读取备份。");
        Bytes(s.FileName+".bak",originalBytes);
    }
    byte[]? originalBytes;
    void Bytes(string name,byte[] bytes){binaryName=name;binaryBytes=bytes;Pick(ExportBinary);}
    void EditSave(SaveSession s,Action<SaveFile> apply)
    {
        var copy=s.Save.Clone();apply(copy);s.UseEditedCopy(copy);Home();
    }
    void Trainer(SaveSession s)
    {
        var v = s.Save;
        var items = new List<(string Caption, Action Run)>
        {
            ("姓名 · " + v.OT, () => Ask("训练家姓名", v.OT, t => EditSave(s, c =>
            {
                if (t.Length > c.MaxStringLengthTrainer) throw new InvalidDataException("姓名太长。");
                c.OT = t; if (c.OT != t) throw new InvalidDataException("游戏字库无法保存姓名。");
            }))),
            ("TID16 · " + v.TID16, () => Ask("TID16", v.TID16.ToString(), t => EditSave(s, c => c.TID16 = ushort.Parse(t)))),
        };
        if (v.Generation >= 3)
            items.Add(("SID16 · " + v.SID16, () => Ask("SID16", v.SID16.ToString(), t => EditSave(s, c => c.SID16 = ushort.Parse(t)))));
        if (v.State.Exportable)
        {
            items.Add(("金钱 · " + v.Money, () => Ask($"金钱（0–{v.MaxMoney}）", v.Money.ToString(), t => EditSave(s, c =>
            {
                var m = uint.Parse(t); if (m > c.MaxMoney) throw new InvalidDataException("超过金额上限。"); c.Money = m;
            }))));
        }
        Menu("训练家资料", items.ToArray());
    }
    void Dex(SaveSession s) => SearchChoice("图鉴 · 选择物种",s.Choices.Species.Where(c=>c.Value>0).ToList(),entry=>
    {
        ushort species=(ushort)entry.Value;
        bool seen=s.Save.GetSeen(species),caught=s.Save.GetCaught(species);
        void Set(bool known,bool owned)=>EditSave(s,c=>{
            c.SetCaught(species,owned);c.SetSeen(species,known);
            if(c.GetCaught(species)!=owned || c.GetSeen(species)!=known)throw new InvalidDataException("该存档不支持此图鉴标记。");});
        Menu(entry.Text+" · "+(caught?"已捕获":seen?"已见过":"未发现"),("未发现",()=>Set(false,false)),("已见过",()=>Set(true,false)),("已捕获",()=>Set(true,true)));
    });
    void Bag(SaveSession s)
    {
        var bag=s.Save.Inventory;
        var names=SaveSession.Names.GetItemStrings(s.Save.Context,s.Save.Version);
        Menu("背包",bag.Pouches.Select(p=>(p.Type.ToString(),(Action)(()=>
            SearchChoice(p.Type.ToString(),p.GetAllItems().ToArray().Distinct().Where(i=>i>0&&i<names.Length)
                .Select(i=> new ComboItem($"{names[i]} · {p.Items.Where(it=>it.Index==i).Sum(it=>it.Count)}",i)).ToList(), item=>
                Ask(names[item.Value],p.Items.Where(it=>it.Index==item.Value).Sum(it=>it.Count).ToString(),t=>EditSave(s,copy=>{
                    int n=int.Parse(t);var b=copy.Inventory;var pouch=b.GetPouch(p.Type);
                    if(n<0||n>b.GetMaxCount(p.Type,item.Value)||n>0&&!b.IsLegal(p.Type,item.Value,n))throw new InvalidDataException("数量或道具不适用于这个口袋。");
                    var index=Array.FindIndex(pouch.Items,it=>it.Index==item.Value);
                    if(index<0 && n==0)return;
                    if(index<0){if(pouch.GiveItem(b,(ushort)item.Value,n)<0)throw new InvalidDataException("背包已满。");}
                    else if(n==0)pouch.Items[index]=pouch.GetEmpty();
                    else pouch.Items[index].Count=n;
                    b.CopyTo(copy);
                })))))).ToArray());
    }
    static IEventFlagArray? Flags(SaveFile sav) => sav as IEventFlagArray ?? (sav as IEventFlagProvider37)?.EventWork;
    void EventFlag(SaveSession s) => Ask($"标记编号（0–{Flags(s.Save)!.EventFlagCount-1}）","0",text=>{
        var f=Flags(s.Save)!; int id=int.Parse(text);
        if ((uint)id>=f.EventFlagCount)throw new InvalidDataException("标记编号超出范围。");
        bool value=f.GetEventFlag(id);
        Confirm($"标记 {id} 当前为 {(value?1:0)}，改为 {(value?0:1)}？","应用",()=>EditSave(s,c=>Flags(c)!.SetEventFlag(id,!value)));
    });
    void BoxTools(SaveSession s)
    {
        int current=Math.Max(box,0);
        string Show(IEnumerable<PKM> entities)=>string.Join("\n\n",entities.Where(p=>p.Species!=0).Select(p=>new ShowdownSet(p).Text));
        var tools = new List<(string Caption, Action Run)>();
        if (s.Save is IBoxDetailName names)
            tools.Add(("重命名当前盒", () => Ask("盒子名称", names.GetBoxName(current), name => EditSave(s, copy =>
            {
                var boxes = (IBoxDetailName)copy;
                boxes.SetBoxName(current, name);
                if (boxes.GetBoxName(current) != name) throw new InvalidDataException("名称太长或包含游戏无法保存的字符。");
            }))));
        tools.AddRange([
            ("导出当前盒",()=>Bytes($"box-{current+1}.bin",s.Save.GetBoxBinary(current))),
            ("导出全部盒子",()=>Bytes("boxes.bin",s.Save.GetPCBinary())),
            ("导入当前盒",()=>{binaryBox=current;Pick(ImportBinary);}),
            ("导入全部盒子",()=>{binaryBox=-1;Pick(ImportBinary);}),
            ("整理当前盒",()=>Confirm("按桌面版默认顺序整理当前盒？","整理",()=>EditSave(s,c=>c.SortBoxes(current,current)))),
            ("复制队伍 Showdown",()=>CopyText(Show(s.Save.PartyData))),
            ("复制当前盒 Showdown",()=>CopyText(Show(s.Save.GetBoxData(current)))),
            ("盒子数据报告",()=>Bytes("boxes.tsv",System.Text.Encoding.UTF8.GetBytes(BoxReport(s)))),
            ("批量编辑",()=>Batch(s))]);
        Menu($"盒子工具 · 当前盒 {current+1}", tools.ToArray());
    }
    static string BoxReport(SaveSession s)
    {
        var text=new System.Text.StringBuilder("Box\tSlot\tSpecies\tNickname\tLevel\n");
        for(int b=0;b<s.Save.BoxCount;b++)for(int i=0;i<s.Save.BoxSlotCount;i++){
            var p=s.Read(new(b,i));if(p.Species!=0)text.AppendLine($"{b+1}\t{i+1}\t{s.SpeciesName(p)}\t{p.Nickname}\t{p.CurrentLevel}");
        }
        return text.ToString();
    }
    void ImportBoxBytes(byte[] bytes)
    {
        var s=session!;var c=s.Save.Clone();
        bool success=binaryBox<0?c.SetPCBinary(bytes):c.SetBoxBinary(bytes,binaryBox);
        if(!success)throw new InvalidDataException("盒子文件长度或存档格式不匹配。");
        Confirm($"替换{(binaryBox<0?"全部盒子":$"第 {binaryBox+1} 盒")}的内容？","应用",()=>{s.UseEditedCopy(c);Home();});
    }
    void Batch(SaveSession s)
    {
        void RunBatch(bool includeParty) => Ask(includeParty ? "批量编辑（盒子与队伍）· PKHeX 指令" : "盒子批量编辑 · PKHeX 指令", "", text => Work(() =>
        {
            var set = new StringInstructionSet(text);
            if (set.Instructions.Count == 0) throw new InvalidDataException("请输入至少一条修改指令（例如 .Level=50）。");
            EntityBatchEditor.ScreenStrings(set.Filters); EntityBatchEditor.ScreenStrings(set.Instructions);
            var copy = s.Save.Clone(); int count = 0;
            for (int b = 0; b < copy.BoxCount; b++) for (int i = 0; i < copy.BoxSlotCount; i++)
            {
                if (copy.IsBoxSlotLocked(b, i)) continue;
                var pk = copy.GetBoxSlotAtIndex(b, i);
                if (pk.Species == 0 || !EntityBatchEditor.Instance.TryModifyIsSuccess(pk, set.Filters, set.Instructions)) continue;
                pk.RefreshChecksum(); copy.SetBoxSlotAtIndex(pk, b, i, EntityImportSettings.Verbatim); count++;
            }
            if (includeParty && copy.HasParty)
            {
                for (int i = 0; i < copy.PartyCount; i++)
                {
                    var pk = copy.GetPartySlotAtIndex(i);
                    if (pk.Species == 0 || !EntityBatchEditor.Instance.TryModifyIsSuccess(pk, set.Filters, set.Instructions)) continue;
                    pk.RefreshChecksum(); copy.SetPartySlotAtIndex(pk, i, EntityImportSettings.Verbatim); count++;
                }
            }
            return (copy, count);
        }, result =>
        {
            if (result.count == 0) { Notice("没有命中成员，请检查筛选条件或指令格式"); return; }
            Confirm($"预览命中 {result.count} 只，将应用这些修改。", "应用", () => { s.UseEditedCopy(result.copy); Home(); });
        }), true);
        if (s.Save.HasParty)
            Menu("批量编辑范围", ("仅盒子成员", () => RunBatch(false)), ("盒子与队伍成员", () => RunBatch(true)));
        else
            RunBatch(false);
    }
    void Gifts(SaveSession s)
    {
        Work(() => EncounterEvent.GetAllEvents().Where(g => g.IsEntity && g.Generation <= s.Save.Generation).ToList(), gifts =>
            SearchChoice("神秘礼物数据库", gifts.Select((g, i) => new ComboItem($"{g.CardID} · {g.CardTitle} · {g.Version}", i)).ToList(),
                entry => Work(() =>
                {
                    var gift = gifts[entry.Value];
                    var source = gift.Version.IsValidSavedVersion() ? gift.Version : s.Save.Version;
                    return EntityWorkshop.Generate(gift, s.Save, source);
                }, pk => Edit(s, pk, null, true))));
    }
    void Database()
    {
        var intent=new Intent(Intent.ActionOpenDocumentTree);
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivityForResult(intent,OpenDirectory);
    }
    async Task ReadDatabase(Uri tree)
    {
        var docs=await Task.Run(()=>
        {
            var list=new List<(Uri File,string Name)>();var seen=new HashSet<string>();var pending=new Stack<string>();
            pending.Push(DocumentsContract.GetTreeDocumentId(tree)!);
            while(pending.TryPop(out var dir))
            {
                if(!seen.Add(dir))continue;
                var children=DocumentsContract.BuildChildDocumentsUriUsingTree(tree,dir)!;
                using var cursor=ContentResolver!.Query(children,["document_id","_display_name","mime_type"],null,null,null);
                while(cursor?.MoveToNext()==true){
                    var id=cursor.GetString(0)!;var name=cursor.GetString(1)??id;
                    if(cursor.GetString(2)=="vnd.android.document/directory")pending.Push(id);
                    else if(System.Text.RegularExpressions.Regex.IsMatch(name,@"\.(?:pk[1-9]|pb[78]|pa[89]|ck3|xk3|sk2|bk4|rk4)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        list.Add((DocumentsContract.BuildDocumentUriUsingTree(tree,id)!,name));
                }
            }
            return list;
        });
        SearchChoice($"数据库 · {docs.Count} 个文件",docs.Select((p,i)=>new ComboItem(p.Name,i)).ToList(),c=>Guard(()=>{
            var file=docs[c.Value];using var input=ContentResolver!.OpenInputStream(file.File)!;
            var data=new byte[65537];int size=input.ReadAtLeast(data,data.Length,false);
            if(size==data.Length)throw new InvalidDataException("文件过大。");
            var p=EntityWorkshop.ReadEntity(data[..size],file.Name);
            Edit(EntityContextFor(p),p,null);
        }));
    }
}
