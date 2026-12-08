using PKHeX.Core;
using PKHeX.Core.Bulk;

namespace PocketEditor;

public sealed record EntityReport(string Status, string Summary, string Details, bool Passed, int ValidMoves = -1);
public sealed record SlotReport(string Label, Position? Position, EntityReport Report);
public sealed record LegalizeOptions(
    bool LockShiny = true,
    bool LockOrigin = true,
    bool KeepLevel = true,
    bool KeepBattleStats = true,
    bool KeepMovesAndNickname = true);
public sealed record LegalizeOutcome(
    PKM? Entity,
    string Summary,
    bool NeedsOptions = false,
    string? ConflictReason = null,
    LegalizeOptions? RelaxedOptions = null,
    string? RelaxLabel = null);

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

    public static LegalMoveInfo GetLegalMoves(PKM entity, SaveFile save)
    {
        lock (AnalysisLock)
        {
            var legal = new LegalMoveInfo();
            legal.ReloadMoves(new LegalityAnalysis(entity, save.Personal));
            return legal;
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
        if (!source.IsValidSavedVersion()) source = save.Version;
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
        var inPlace = TryRepairInPlace(source, save);
        if (inPlace.Entity != null) return (inPlace.Entity, inPlace.Summary);
        var strict = LegalizeFromTemplate(source, save, new LegalizeOptions());
        if (strict.Entity != null) return (strict.Entity, strict.Summary);
        if (strict.RelaxedOptions != null && !strict.RelaxedOptions.LockOrigin && strict.RelaxedOptions.LockShiny)
        {
            var relaxed = LegalizeFromTemplate(source, save, strict.RelaxedOptions);
            if (relaxed.Entity != null) return (relaxed.Entity, relaxed.Summary);
        }
        throw new InvalidDataException(strict.ConflictReason ?? "未找到通过检查且物种、形态和闪光状态一致的候选。原个体仍保留。");
    }

    private static LegalityAnalysis CheckEntity(PKM pk, SaveFile save)
    {
        pk.RefreshChecksum();
        return new LegalityAnalysis(pk, save.Personal);
    }

    private static bool HasInvalid(LegalityAnalysis la, params CheckIdentifier[] ids)
        => la.Results.Any(r => !r.Valid && ids.Contains(r.Identifier));

    private static int InvalidCount(LegalityAnalysis la)
        => la.Results.Count(r => !r.Valid) + la.Info.Moves.Count(m => !m.Valid) + la.Info.Relearn.Count(r => !r.Valid);

    private static string VersionLabel(GameVersion v)
        => SaveSession.Chinese.VersionDataSource.FirstOrDefault(x => x.Value == (int)v)?.Text ?? v.ToString();

    private static void SyncDerivedMoveFlags(PKM pk, SaveFile save, ref LegalityAnalysis la, List<string>? fixes)
    {
        if (pk is IPlusRecord plus && pk.PersonalInfo is IPermitPlus permit)
        {
            var before = SaveSession.ExportEntity(pk);
            plus.SetPlusFlags(permit, PlusRecordApplicatorOption.LegalCurrent, la);
            var next = CheckEntity(pk, save);
            if (!next.Valid)
            {
                var trial = pk.Clone();
                ((IPlusRecord)trial).SetPlusFlags(permit, PlusRecordApplicatorOption.LegalCurrentTM, la);
                var trialLa = CheckEntity(trial, save);
                if (InvalidCount(trialLa) < InvalidCount(next))
                {
                    plus.SetPlusFlags(permit, PlusRecordApplicatorOption.LegalCurrentTM, la);
                    next = CheckEntity(pk, save);
                }
            }
            if (!SaveSession.ExportEntity(pk).SequenceEqual(before))
            {
                fixes?.Add("补齐/修正加强招式标志");
                la = next;
            }
        }
        if (pk is ITechRecord tr)
        {
            var before = SaveSession.ExportEntity(pk);
            tr.SetRecordFlags(pk, TechnicalRecordApplicatorOption.LegalCurrent, la);
            if (!SaveSession.ExportEntity(pk).SequenceEqual(before))
            {
                fixes?.Add("修正招式记录标志");
                la = CheckEntity(pk, save);
            }
        }
        if (pk is IMoveShop8Mastery shop)
        {
            var before = SaveSession.ExportEntity(pk);
            shop.SetMoveShopFlags(pk);
            if (!SaveSession.ExportEntity(pk).SequenceEqual(before))
            {
                fixes?.Add("修正传授/精通招式标志");
                la = CheckEntity(pk, save);
            }
        }
    }

    public static LegalizeOutcome TryRepairInPlace(PKM source, SaveFile save)
    {
        lock (AnalysisLock)
        {
            static byte[] Snapshot(PKM pk) => SaveSession.ExportEntity(pk);
            static string FormatInPlace(List<string> fixes)
                => "已原地修复以下不合法项（保留原有等级、能力与其余资料）：\n· " + string.Join("\n· ", fixes.Distinct());

            var copy = source.Clone();
            var la = CheckEntity(copy, save);
            if (la.Parsed && la.Valid)
                return new(copy, "当前个体已通过合法性检查，无需修改。");

            var fixes = new List<string>();

            // 1a. Non-destructive derived flags & relearn moves
            SyncDerivedMoveFlags(copy, save, ref la, fixes);
            if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));

            if (la.Info.Relearn.Any(r => !r.Valid) || HasInvalid(la, CheckIdentifier.RelearnMove))
            {
                var before = Snapshot(copy);
                copy.SetRelearnMoves(la);
                if (!Snapshot(copy).SequenceEqual(before))
                {
                    fixes.Add("修正回忆招式");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.CurrentMove))
            {
                var before = Snapshot(copy);
                copy.FixMoves();
                copy.HealPP();
                if (!Snapshot(copy).SequenceEqual(before))
                {
                    fixes.Add("整理招式与 PP");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            // 1b. Targeted single-field repairs (only touch fields that actually fail)
            if (HasInvalid(la, CheckIdentifier.Ribbon, CheckIdentifier.RibbonMark))
            {
                var before = Snapshot(copy);
                RibbonApplicator.FixInvalidRibbons(new RibbonVerifierArguments(copy, la.EncounterMatch, la.Info.EvoChainsAllGens));
                if (!Snapshot(copy).SequenceEqual(before))
                {
                    fixes.Add("修正不合法奖章");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.Ball) && la.EncounterOriginal is not EncounterInvalid)
            {
                var before = copy.Ball;
                BallApplicator.ApplyBallLegalByColor(copy, la, PersonalColorUtil.GetColor(copy));
                if (copy.Ball != before)
                {
                    fixes.Add("调整为合法精灵球");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.Gender))
            {
                var before = copy.Gender;
                copy.SetSaneGender(copy.Gender);
                if (copy.Gender != before)
                {
                    fixes.Add("修正性别");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.Ability) && copy.Format >= 3 && copy.PersonalInfo.AbilityCount > 0)
            {
                for (int idx = 0; idx < copy.PersonalInfo.AbilityCount; idx++)
                {
                    var trial = copy.Clone();
                    trial.SetAbilityIndex(idx);
                    var trialLa = CheckEntity(trial, save);
                    if (!HasInvalid(trialLa, CheckIdentifier.Ability))
                    {
                        copy.SetAbilityIndex(idx);
                        fixes.Add("修正特性槽位");
                        la = CheckEntity(copy, save);
                        if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                        break;
                    }
                }
            }

            if (HasInvalid(la, CheckIdentifier.HeldItem) && copy.HeldItem != 0)
            {
                copy.HeldItem = 0;
                fixes.Add("移除不合法携带道具");
                la = CheckEntity(copy, save);
                if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
            }

            if (HasInvalid(la, CheckIdentifier.Nickname))
            {
                var before = copy.Nickname;
                copy.ClearNickname();
                if (copy.Nickname != before)
                {
                    fixes.Add("恢复默认物种名");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.Trainer))
            {
                int maxOt = Legal.GetMaxLengthOT(copy.Generation, (LanguageID)copy.Language);
                string ot = copy.OriginalTrainerName;
                string repaired = string.IsNullOrWhiteSpace(ot) ? (string.IsNullOrWhiteSpace(save.OT) ? "PKHeX" : save.OT) : ot;
                if (repaired.Length > maxOt) repaired = repaired[..maxOt];
                if (repaired != ot)
                {
                    copy.OriginalTrainerName = repaired;
                    fixes.Add("修正原训练家姓名长度");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.Training) && copy is IHyperTrain ht && ht.HyperTrainFlags != 0)
            {
                ht.HyperTrainFlags = 0;
                fixes.Add("清除不合法王冠特训标记");
                la = CheckEntity(copy, save);
                if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
            }

            if (HasInvalid(la, CheckIdentifier.EVs) && copy.Format >= 3 && copy is not (IAwakened or IGanbaru) && copy.EVTotal > 510)
            {
                int excess = copy.EVTotal - 510;
                for (int i = 5; i >= 0 && excess > 0; i--)
                {
                    int cur = copy.GetEV(i);
                    int cut = Math.Min(cur, excess);
                    if (cut > 0) { copy.SetEV(i, cur - cut); excess -= cut; }
                }
                fixes.Add("削减超限努力值至 510");
                la = CheckEntity(copy, save);
                if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
            }

            if (HasInvalid(la, CheckIdentifier.Level, CheckIdentifier.Evolution))
            {
                byte minLv = Math.Max(copy.MetLevel, la.EncounterMatch.LevelMin);
                if (minLv > 0 && copy.CurrentLevel < minLv)
                {
                    copy.CurrentLevel = minLv;
                    fixes.Add($"提升等级至最低合法等级 Lv.{minLv}");
                    la = CheckEntity(copy, save);
                    SyncDerivedMoveFlags(copy, save, ref la, fixes);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (copy is IObedienceLevel ob && ob.ObedienceLevel > copy.CurrentLevel)
            {
                ob.ObedienceLevel = copy.CurrentLevel;
                fixes.Add("同步听话等级");
                la = CheckEntity(copy, save);
                if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
            }

            if (HasInvalid(la, CheckIdentifier.Form) && copy is IFormArgument)
            {
                var before = Snapshot(copy);
                copy.SetSuggestedFormArgument(copy.Species, copy.Form, copy.Context, la.Info.EvoChainsAllGens, la.EncounterMatch.Species);
                if (!Snapshot(copy).SequenceEqual(before))
                {
                    fixes.Add("修正形态参数");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            if (HasInvalid(la, CheckIdentifier.Memory) && copy is ITrainerMemories)
            {
                var before = Snapshot(copy);
                copy.ClearMemories();
                if (!Snapshot(copy).SequenceEqual(before))
                {
                    fixes.Add("清理异常回忆");
                    la = CheckEntity(copy, save);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            // 1c. Replace ONLY illegal move slots while keeping all valid moves & other stats
            if (la.Info.Moves.Any(m => !m.Valid))
            {
                Span<ushort> suggested = stackalloc ushort[4];
                copy.GetMoveSet(suggested, false);
                var keep = new HashSet<ushort>();
                for (int i = 0; i < 4; i++)
                {
                    ushort m = copy.GetMove(i);
                    if (m != 0 && la.Info.Moves[i].Valid) keep.Add(m);
                }
                bool changed = false;
                for (int i = 0; i < 4; i++)
                {
                    if (la.Info.Moves[i].Valid) continue;
                    ushort replacement = 0;
                    foreach (var cand in suggested)
                    {
                        if (cand != 0 && keep.Add(cand)) { replacement = cand; break; }
                    }
                    copy.SetMove(i, replacement);
                    changed = true;
                }
                if (changed)
                {
                    copy.FixMoves();
                    copy.HealPP();
                    fixes.Add("仅替换不合法招式");
                    la = CheckEntity(copy, save);
                    SyncDerivedMoveFlags(copy, save, ref la, fixes);
                    if (la.Parsed && la.Valid) return new(copy, FormatInPlace(fixes));
                }
            }

            return new(null, "原个体无法仅靠原地微调修复，需要基于相遇模板重建。", NeedsOptions: true);
        }
    }

    public static LegalizeOutcome LegalizeFromTemplate(PKM source, SaveFile save, LegalizeOptions options)
    {
        lock (AnalysisLock)
        {
            var direct = TryTemplateSearch(source, save, options);
            if (direct.Entity != null) return direct;

            // Smart conflict diagnosis: probe relaxing one constraint at a time
            if (options.LockShiny && source.IsShiny)
            {
                var relaxShiny = options with { LockShiny = false };
                if (TryTemplateSearch(source, save, relaxShiny).Entity != null)
                    return new(null, "", ConflictReason: "该物种在当前来源中锁闪（无法合法设为异色），取消「锁定闪光状态」即可生成合法候选。", RelaxedOptions: relaxShiny, RelaxLabel: "取消锁定闪光并重试");
            }
            if (options.LockOrigin)
            {
                var relaxOrigin = options with { LockOrigin = false };
                if (TryTemplateSearch(source, save, relaxOrigin).Entity != null)
                {
                    string srcVer = source.Version.IsValidSavedVersion() ? VersionLabel(source.Version) : VersionLabel(save.Version);
                    return new(null, "", ConflictReason: $"在原来源游戏（{srcVer}）中未找到可合法存在于当前存档（{VersionLabel(save.Version)}）的相遇模板，取消「锁定来源游戏」后可在兼容游戏中生成合法候选。", RelaxedOptions: relaxOrigin, RelaxLabel: "放宽来源游戏并重试");
                }
            }
            if (options.LockShiny && options.LockOrigin && source.IsShiny)
            {
                var relaxBoth = options with { LockShiny = false, LockOrigin = false };
                if (TryTemplateSearch(source, save, relaxBoth).Entity != null)
                    return new(null, "", ConflictReason: "同时锁定「闪光状态」与「来源游戏」导致无合法方案，同时放宽这两项即可生成合法候选。", RelaxedOptions: relaxBoth, RelaxLabel: "放宽闪光与来源并重试");
            }
            return new(null, "", ConflictReason: "未找到通过检查的合法候选（该物种在当前存档世代可能无法合法获得）。原个体仍保留。");
        }
    }

    private static LegalizeOutcome TryTemplateSearch(PKM source, SaveFile save, LegalizeOptions options)
    {
        PKM TryPreserve(PKM current, Action<PKM> apply, string label, List<string> kept)
        {
            var trial = current.Clone();
            try
            {
                apply(trial);
                var tLa = CheckEntity(trial, save);
                if (!tLa.Valid) SyncDerivedMoveFlags(trial, save, ref tLa, null);
                if (tLa.Parsed && tLa.Valid)
                {
                    kept.Add(label);
                    return trial;
                }
            }
            catch (Exception) { }
            return current;
        }

        PKM? TryEvolveToTarget(PKM rawCandidate)
        {
            if (rawCandidate.Species == source.Species && rawCandidate.Form == source.Form)
            {
                var la0 = CheckEntity(rawCandidate, save);
                if (!la0.Valid) SyncDerivedMoveFlags(rawCandidate, save, ref la0, null);
                return la0.Parsed && la0.Valid ? rawCandidate : null;
            }
            byte startLv = rawCandidate.CurrentLevel;
            byte[] probeLevels = new byte[] { startLv, (byte)Math.Min(100, startLv + 1), Math.Max(startLv, source.CurrentLevel), 20, 36, 55, 70, 100 }
                .Where(lv => lv >= startLv && lv <= 100).Distinct().OrderBy(lv => lv).ToArray();
            foreach (byte lv in probeLevels)
            {
                var evo = rawCandidate.Clone();
                evo.Species = source.Species;
                evo.Form = source.Form;
                evo.CurrentLevel = lv;
                evo.ClearNickname();
                var la = CheckEntity(evo, save);
                if (evo.Format >= 3 && evo.PersonalInfo.AbilityCount > 0 && HasInvalid(la, CheckIdentifier.Ability))
                {
                    evo.RefreshAbility(MemberEdits.ResolveAbilityIndex(evo));
                    la = CheckEntity(evo, save);
                }
                if (evo is IFormArgument && HasInvalid(la, CheckIdentifier.Form))
                {
                    evo.SetSuggestedFormArgument(evo.Species, evo.Form, evo.Context, la.Info.EvoChainsAllGens, rawCandidate.Species);
                    la = CheckEntity(evo, save);
                }
                if (!la.Valid) SyncDerivedMoveFlags(evo, save, ref la, null);
                if (!la.Valid && la.Info.Moves.Any(m => !m.Valid))
                {
                    evo.SetMoveset(false);
                    evo.HealPP();
                    la = CheckEntity(evo, save);
                    if (!la.Valid) SyncDerivedMoveFlags(evo, save, ref la, null);
                }
                if (la.Parsed && la.Valid) return evo;
            }
            return null;
        }

        var candidateVersions = new List<GameVersion>();
        if (options.LockOrigin)
        {
            if (source.Version.IsValidSavedVersion()) candidateVersions.Add(source.Version);
            else if (save.Version.IsValidSavedVersion()) candidateVersions.Add(save.Version);
        }
        else
        {
            if (source.Version.IsValidSavedVersion()) candidateVersions.Add(source.Version);
            if (save.Version.IsValidSavedVersion() && !candidateVersions.Contains(save.Version)) candidateVersions.Add(save.Version);
            foreach (var v in GameUtil.GetVersionsWithinRange(save.BlankPKM, save.Context))
            {
                if (v.IsValidSavedVersion() && v.SaveFileType != SaveFileType.None && !candidateVersions.Contains(v))
                    candidateVersions.Add(v);
            }
        }

        var shinyAttempts = options.LockShiny
            ? new[] { source.IsShiny ? Shiny.Always : Shiny.Never }
            : (source.IsShiny ? new[] { Shiny.Always, Shiny.Never } : new[] { Shiny.Never });

        foreach (var shinyMode in shinyAttempts)
        {
            foreach (var version in candidateVersions)
            {
                ITrainerInfo trainer = version == save.Version ? save : new MutableTrainerInfo(save, version)
                {
                    Context = version.Context, Generation = version.Generation,
                };
                // Search including pre-evolutions (e.g. Gimmighoul -> Gholdengo), using Lv.100 so Lv.1 blank entities don't get filtered out by EncounterMovesetGenerator
                var querySeed = source.Clone();
                querySeed.CurrentLevel = 100;
                var direct = EncounterMovesetGenerator.GenerateEncounters(querySeed, save, ReadOnlyMemory<ushort>.Empty, version).Take(64).ToList();
                IEnumerable<IEncounterable> pool = direct;
                if (direct.Count == 0 && version != save.Version && version.SaveFileType != SaveFileType.None)
                {
                    var querySave = BlankSaveFile.Get(version, save);
                    if (querySave.Personal.IsPresentInGame(source.Species, source.Form))
                    {
                        var queryPk = NewEntity(querySave, source.Species, source.Form);
                        queryPk.CurrentLevel = 100;
                        pool = EncounterMovesetGenerator.GenerateEncounters(queryPk, querySave, ReadOnlyMemory<ushort>.Empty, version).Take(64);
                    }
                }
                var ordered = pool
                    .OrderByDescending(e => e.Version == version)
                    .ThenByDescending(e => e.Species == source.Species && e.Form == source.Form);

                foreach (var encounter in ordered)
                {
                    var criteria = EncounterCriteria.Unrestricted with { Shiny = shinyMode };
                    PKM raw;
                    try { raw = encounter.ConvertToPKM(trainer, criteria); }
                    catch (Exception) { continue; }
                    PKM converted;
                    if (raw.GetType() == save.PKMType && raw is not GBPKM)
                        converted = raw;
                    else if (!EntityConverter.TryMakePKMCompatible(raw, save.BlankPKM, out _, out converted!))
                        continue;
                    var candidate = TryEvolveToTarget(converted);
                    if (candidate == null) continue;
                    if (options.LockShiny && candidate.IsShiny != source.IsShiny) continue;

                    var kept = new List<string>();
                    var changedNotes = new List<string>();
                    if (encounter.Species != source.Species)
                        changedNotes.Add($"由退化形态（{SaveSession.Names.Species[encounter.Species]}）进化而来");
                    if (source.IsShiny != candidate.IsShiny)
                        changedNotes.Add("闪光状态已放宽为非闪光");

                    if (options.KeepLevel && source.CurrentLevel > candidate.CurrentLevel)
                        candidate = TryPreserve(candidate, p => p.CurrentLevel = source.CurrentLevel, $"等级 Lv.{source.CurrentLevel}", kept);
                    else if (source.CurrentLevel < candidate.CurrentLevel)
                        changedNotes.Add($"等级补齐至最低合法等级 Lv.{candidate.CurrentLevel}");

                    if (options.KeepMovesAndNickname && source.IsNicknamed && !string.IsNullOrEmpty(source.Nickname))
                        candidate = TryPreserve(candidate, p => p.SetNickname(source.Nickname), "昵称", kept);

                    if (options.KeepBattleStats)
                    {
                        if (source.Format >= 3)
                        {
                            candidate = TryPreserve(candidate, p =>
                            {
                                for (int i = 0; i < 6; i++) p.SetIV(i, source.GetIV(i));
                            }, "个体值", kept);
                        }
                        if (source.EVTotal > 0 && candidate.Format >= 3 && candidate is not (IAwakened or IGanbaru))
                        {
                            candidate = TryPreserve(candidate, p =>
                            {
                                for (int i = 0; i < 6; i++) p.SetEV(i, source.GetEV(i));
                            }, "努力值", kept);
                        }
                        if (candidate.Format >= 8)
                            candidate = TryPreserve(candidate, p => p.StatAlignment = source.StatAlignment, "能力性格", kept);
                        else if (candidate.Format >= 3)
                            candidate = TryPreserve(candidate, p => p.SetNature(source.Nature), "性格", kept);
                    }

                    if (options.KeepMovesAndNickname)
                    {
                        if (source.HeldItem > 0)
                            candidate = TryPreserve(candidate, p => p.HeldItem = source.HeldItem, "携带道具", kept);
                        if (source.Move1 != 0)
                        {
                            candidate = TryPreserve(candidate, p =>
                            {
                                for (int i = 0; i < 4; i++) p.SetMove(i, source.GetMove(i));
                                p.FixMoves();
                                p.HealPP();
                            }, "当前招式", kept);
                        }
                    }

                    string originNote = source.Version.IsValidSavedVersion() && version != source.Version
                        ? $"已放宽来源游戏（{VersionLabel(source.Version)} → {VersionLabel(version)}）并按相遇模板重建"
                        : $"已按 {VersionLabel(version)} 相遇模板重建";
                    string extra = changedNotes.Count > 0 ? $"\n说明：{string.Join("；", changedNotes)}。" : "";
                    string preserved = kept.Count > 0 ? $"\n已为你保留：{string.Join("、", kept)}。" : "";
                    return new(candidate, $"{originNote}：{encounter.LongName}（{Location(encounter)}）。{extra}{preserved}");
                }
            }
        }
        return new(null, "");
    }

    public static string Location(IEncounterable e) =>
        SaveSession.Names.GetLocationName(false, e.Location, e.Generation, e.Generation, e.Version);
}
