using PKHeX.Core;

namespace PocketEditor;

public readonly record struct Position(int Box, int Index)
{
    public bool Party => Box < 0;
    public override string ToString() => Party ? $"队伍 · {Index + 1}" : $"盒子 {Box + 1} · {Index + 1}";
}

public sealed partial class SaveSession
{
    public SaveFile Save { get; private set; }
    public FilteredGameDataSource Choices { get; }
    public string FileName { get; }
    public bool Dirty { get; private set; }
    public static readonly GameStrings Names = GameInfo.GetStrings("zh-Hans");
    public static readonly GameDataSource Chinese = new(Names);
    private SlotEditor<object> slots;
    private readonly List<(Action Undo, Action Redo)> history = [];
    private int historyIndex;
    public string VersionName => Chinese.VersionDataSource.FirstOrDefault(v => v.Value == (int)Save.Version)?.Text ?? Save.Version.ToString();

    public SaveSession(byte[] input, string name) : this(OpenSave(input, name), name) { }

    private static SaveFile OpenSave(byte[] input, string name)
    {
        var save = SaveUtil.GetSaveFile(input, name) ?? throw new InvalidDataException("无法识别这个存档。请选择游戏内保存产生的文件。");
        save.Metadata.SetExtraInfo(name);
        if (save.Generation <= 3)
            SaveLanguage.TryRevise(save);
        return save;
    }

    public SaveSession(SaveFile save, string name)
    {
        Save = save;
        slots = new(Save);
        FileName = name;
        Choices = new(Save, Chinese);
    }

    private ISlotInfo Slot(Position p)
    {
        if (p.Party && Save.HasParty && p.Index >= 0 && p.Index < 6 && p.Index <= Save.PartyCount)
            return new SlotInfoParty(p.Index);
        if (!p.Party && Save.HasBox && (uint)p.Box < Save.BoxCount && (uint)p.Index < Save.BoxSlotCount)
            return new SlotInfoBox(p.Box, p.Index, Save);
        throw new InvalidDataException("这个位置不可用。");
    }

    public PKM Read(Position p) => p.Party && p.Index == Save.PartyCount ? Save.BlankPKM : Slot(p).Read(Save);
    public string SpeciesName(PKM pk) => pk.Species < Names.Species.Count ? Names.Species[pk.Species] : $"#{pk.Species}";

    public void Put(Position dest, PKM pk, bool importing = false)
    {
        var slot = Slot(dest);
        if (!slot.CanWriteTo(Save) || slot.CanWriteTo(Save, pk) != WriteBlockedMessage.None)
            throw new InvalidDataException("这个位置受保护，或队伍不能只剩下蛋。");
        if (importing && (pk.GetType() != Save.PKMType || !pk.Valid || pk.Species == 0 || !Save.Personal.IsPresentInGame(pk.Species, pk.Form)))
            throw new InvalidDataException("这只宝可梦的数据、形态或文件格式与当前游戏不兼容。");
        var settings = importing ? EntityImportSettings.SlotTransition : EntityImportSettings.Verbatim;
        if (slots.Set(slot, pk, settings) != SlotTouchResult.Success)
            throw new InvalidDataException("无法写入这个位置。");
        Record(slots.Undo, slots.Redo);
    }

    public void Swap(Position source, Position target)
    {
        if (source == target) return;
        var a = Read(source);
        var b = Read(target);
        if (a.Species == 0) throw new InvalidDataException("请选择有宝可梦的位置。");
        if (source.Party && !target.Party && (b.Species == 0 || b.IsEgg) && Save.IsPartyAllEggs(source.Index))
            throw new InvalidDataException("队伍中需要保留一只可以出战的宝可梦。");
        if (slots.Swap(Slot(source), Slot(target)) != SlotTouchResult.Success)
            throw new InvalidDataException("无法移动到这个位置。");
        Record(slots.Undo, slots.Redo);
    }

    public void Import(Position dest, byte[] data, string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.');
        var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(ext, Save.Context));
        if (pk is null || !ext.Equals(pk.Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择与当前游戏匹配的单只宝可梦文件。");
        if (pk is GBPKM early && Save.BlankPKM is GBPKM blank && early.Japanese != blank.Japanese)
            throw new InvalidDataException("这个文件与存档的日文字库不匹配。");
        Put(dest, pk, true);
    }

    public static byte[] ExportEntity(PKM pk)
    {
        var data = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(data);
        return data;
    }

    public byte[] ExportSave() => Save.Write().ToArray();
    public void MarkExported() => Dirty = false;
    public bool CanUndo => historyIndex > 0;
    public bool CanRedo => historyIndex < history.Count;
    public void Undo() { if (CanUndo) { history[--historyIndex].Undo(); Dirty = true; } }
    public void Redo() { if (CanRedo) { history[historyIndex++].Redo(); Dirty = true; } }
    private void Record(Action undo, Action redo)
    {
        history.RemoveRange(historyIndex, history.Count - historyIndex);
        history.Add((undo,redo));
        if (history.Count > 12) history.RemoveAt(0);
        historyIndex = history.Count; Dirty = true;
    }
    public void UseEditedCopy(SaveFile copy)
    {
        if (copy.GetType()!=Save.GetType()) throw new InvalidDataException("存档类型不匹配。");
        var old=Save; var previous=slots;
        var next=new SlotEditor<object>(copy);
        void Switch(SaveFile value, SlotEditor<object> editor) { Save=value; slots=editor; }
        Switch(copy,next);
        Record(()=>Switch(old,previous),()=>Switch(copy,next));
    }
    public void Delete(Position p)
    {
        if (p.Party && Save.IsPartyAllEggs(p.Index)) throw new InvalidDataException("队伍中需要保留可以出战的成员。");
        if (slots.Delete(Slot(p)) != SlotTouchResult.Success) throw new InvalidDataException("不能清空这个位置。");
        Record(slots.Undo, slots.Redo);
    }
    public void RestoreDirty(bool dirty) => Dirty = dirty;
}
