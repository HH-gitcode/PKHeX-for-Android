using PKHeX.Core;
using PKHeX.Core.Bulk;

namespace PocketEditor;

public sealed record EntityReport(string Status, string Summary, string Details, bool Passed, int ValidMoves = -1);
public sealed record SlotReport(string Label, Position? Position, EntityReport Report);

public static class EntityWorkshop
{
    // Core maintains process-wide localization and encounter caches.
    private static readonly object AnalysisLock = new();
    public static EntityReport Analyze(PKM entity, SaveFile save)
    {
        lock (AnalysisLock)
        {
            try { return Describe(new LegalityAnalysis(entity, save.Personal)); }
            catch (Exception ex) { return new("无法分析", ex.Message, ex.Message, false); }
        }
    }

    private static EntityReport Describe(LegalityAnalysis analysis)
    {
        string summary = analysis.Report("zh-Hans");
        int mask = 0;
        if (analysis.Parsed)
            for (int i = 0; i < 4; i++)
                if (analysis.Info.Moves[i].Valid) mask |= 1 << i;
        return new(!analysis.Parsed ? "无法分析" : analysis.Valid ? "通过" : "未通过", summary,
            analysis.Report("zh-Hans", true), analysis.Parsed && analysis.Valid, analysis.Parsed ? mask : -1);
    }

    public static (List<SlotReport> Members, string CrossChecks) AnalyzeSave(SaveFile save)
    {
        lock (AnalysisLock)
        {
            var scan = new BulkAnalysis(save, new());
            var members = new List<SlotReport>();
            for (int i = 0; i < scan.AllData.Count; i++)
            {
                var slot = scan.AllData[i];
                Position? pos = slot.Source switch { SlotInfoBox b => new(b.Box, b.Slot), SlotInfoParty p => new(-1, p.Slot), _ => null };
                var report = Describe(scan.AllAnalysis[i]);
                members.Add(new($"{pos?.ToString() ?? slot.Identify()} · {slot.Entity.Nickname} · {report.Status}", pos, report));
            }
            return (members, scan.Report(LegalityLocalizationSet.GetLocalization("zh-Hans")));
        }
    }

    public static PKM NewEntity(SaveFile save, ushort species, byte form)
    {
        if (species == 0 || !save.Personal.IsPresentInGame(species, form)) throw new InvalidDataException("游戏中没有这个物种或形态。");
        var pk = save.BlankPKM;
        EntityTemplates.TemplateFields(pk, save);
        pk.Species = species; pk.Form = form;
        pk.Gender = pk.GetSaneGender();
        pk.CurrentLevel = 1;
        pk.ClearNickname();
        if (pk.Format >= 3) pk.RefreshAbility(0);
        pk.RefreshChecksum();
        return pk;
    }

    public static PKM ReadEntity(byte[] bytes, string filename)
    {
        var ext = Path.GetExtension(filename).TrimStart('.');
        var pk = EntityFormat.GetFromBytes(bytes, EntityFileExtension.GetContextFromExtension(ext));
        if (pk is null || !pk.Valid || pk.Species == 0 || !ext.Equals(pk.Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("单只宝可梦文件损坏，或扩展名与数据格式不匹配。");
        return pk;
    }

    public static PKM Convert(PKM pk, SaveFile target)
    {
        if (pk.GetType() == target.PKMType && pk is not GBPKM) return pk.Clone();
        if (!EntityConverter.TryMakePKMCompatible(pk.Clone(), target.BlankPKM, out var result, out var converted))
            throw new InvalidDataException($"无法转换到目标游戏（{result}）。");
        return converted;
    }

    public static IEnumerable<IEncounterable> Encounters(PKM pk, SaveFile trainer, GameVersion version)
        => EncounterMovesetGenerator.GenerateEncounters(pk.Clone(), trainer, ReadOnlyMemory<ushort>.Empty, version)
            .Where(e => e.Species == pk.Species && e.Form == pk.Form);

    public static PKM Generate(IEncounterable encounter, SaveFile save, GameVersion source)
    {
        ITrainerInfo trainer = source == save.Version ? save : new MutableTrainerInfo(save, source)
        {
            Context = source.Context, Generation = source.Generation,
        };
        var entity = Convert(encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted), save);
        entity.RefreshChecksum();
        return entity;
    }

    public static (PKM Entity, string Changes) Legalize(PKM source, SaveFile save)
    {
        var copy = source.Clone();
        copy.ClearNickname();
        copy.RefreshChecksum();
        if (Analyze(copy, save).Passed)
            return (copy, "仅恢复默认物种名。");
        foreach (var version in new[] { source.Version, save.Version }.Distinct())
        {
            if (!version.IsValidSavedVersion()) continue;
            foreach (var encounter in Encounters(source, save, version).Take(64))
            {
                var criteria = EncounterCriteria.Unrestricted with { Shiny = source.IsShiny ? Shiny.Always : Shiny.Never };
                var raw = encounter.ConvertToPKM(save, criteria);
                if (!EntityConverter.TryMakePKMCompatible(raw, save.BlankPKM, out _, out var candidate)) continue;
                if (candidate.Species != source.Species || candidate.Form != source.Form || candidate.IsShiny != source.IsShiny) continue;
                var originalLevel = candidate.CurrentLevel;
                candidate.CurrentLevel = Math.Max(originalLevel, source.CurrentLevel);
                candidate.RefreshChecksum();
                if (!Analyze(candidate, save).Passed)
                {
                    candidate.CurrentLevel = originalLevel;
                    candidate.RefreshChecksum();
                    if (!Analyze(candidate, save).Passed) continue;
                }
                return (candidate, $"按相遇模板重新生成：{encounter.LongName}，{Location(encounter)}。等级 {source.CurrentLevel} → {candidate.CurrentLevel}。训练家、昵称、招式、能力值、奖章和来源资料等可能改变。");
            }
        }
        throw new InvalidDataException("未找到通过检查且物种、形态和闪光状态一致的候选。原个体仍保留。");
    }

    public static string Location(IEncounterable e) =>
        SaveSession.Names.GetLocationName(false, e.Location, e.Generation, e.Generation, e.Version);
}
