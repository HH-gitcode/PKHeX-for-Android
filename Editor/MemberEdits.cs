using PKHeX.Core;

namespace PocketEditor;

public sealed class MemberEdits(PKM original)
{
    public string Nickname = original.Nickname;
    public int Level = original.CurrentLevel;
    public int OriginalNature = (int)original.Nature;
    public int Nature = (int)original.StatAlignment;
    public int AbilityIndex = ResolveAbilityIndex(original);
    public int Item = original.HeldItem;
    public int[] Moves = Enumerable.Range(0, 4).Select(i => (int)original.GetMove(i)).ToArray();
    public int[] MovePPUps = Enumerable.Range(0, 4).Select(i => GetPPUps(original, i)).ToArray();
    public int[] IV = Enumerable.Range(0, 6).Select(original.GetIV).ToArray();
    public int[] Effort = Enumerable.Range(0, 6).Select(i => original switch
    {
        IAwakened av => (int)av.GetAV(i),
        IGanbaru gv => gv.GetGV(i),
        _ => original.GetEV(i)
    }).ToArray();

    private readonly int initialAbilityIndex = ResolveAbilityIndex(original);

    public static int ResolveAbilityIndex(PKM pk)
    {
        int count = pk.PersonalInfo.AbilityCount;
        if (count <= 0) return 0;
        int idx = pk.AbilityNumber switch
        {
            1 => 0,
            2 => 1,
            4 => 2,
            _ => Math.Max(0, pk.PersonalInfo.GetIndexOfAbility(pk.Ability))
        };
        return Math.Clamp(idx, 0, count - 1);
    }

    private static int GetPPUps(PKM pk, int index) => index switch
    {
        0 => pk.Move1_PPUps,
        1 => pk.Move2_PPUps,
        2 => pk.Move3_PPUps,
        3 => pk.Move4_PPUps,
        _ => 0
    };

    private static void SetPPUps(PKM pk, int index, int value)
    {
        switch (index)
        {
            case 0: pk.Move1_PPUps = value; break;
            case 1: pk.Move2_PPUps = value; break;
            case 2: pk.Move3_PPUps = value; break;
            case 3: pk.Move4_PPUps = value; break;
        }
    }

    public PKM Apply()
    {
        var pk = original.Clone();
        if (Nickname != original.Nickname)
        {
            if (Nickname.Length > pk.MaxStringLengthNickname) throw new InvalidDataException("昵称超过这个游戏的长度限制。");
            pk.SetNickname(Nickname);
            if (Nickname.Length > 0 && pk.Nickname != Nickname) throw new InvalidDataException("游戏字库无法保存这个昵称。");
        }
        if (Level != original.CurrentLevel)
        {
            Range(Level, 1, 100, "等级");
            pk.CurrentLevel = (byte)Level;
        }
        if (pk.Format >= 8)
        {
            if (OriginalNature != (int)original.Nature) pk.Nature = (Nature)OriginalNature;
            if (Nature != (int)original.StatAlignment) pk.StatAlignment = (Nature)Nature;
        }
        else if (Nature != (int)original.StatAlignment)
        {
            pk.SetNature((Nature)Nature);
        }
        if (pk.Format >= 3 && pk is not (PB7 or PA8) && pk.PersonalInfo.AbilityCount > 0 && AbilityIndex != initialAbilityIndex)
        {
            Range(AbilityIndex, 0, pk.PersonalInfo.AbilityCount - 1, "特性槽位");
            pk.SetAbilityIndex(AbilityIndex);
        }
        if (Item != original.HeldItem) pk.HeldItem = Item;
        var oldMovePPUps = new Dictionary<int, int>();
        for (int i = 0; i < 4; i++)
        {
            int m = original.GetMove(i);
            if (m != 0 && !oldMovePPUps.ContainsKey(m))
                oldMovePPUps[m] = GetPPUps(original, i);
        }
        bool movesChanged = false;
        for (int i = 0; i < 4; i++)
        {
            Range(MovePPUps[i], 0, 3, "PP 提升");
            bool moveChanged = Moves[i] != original.GetMove(i);
            bool ppChanged = MovePPUps[i] != GetPPUps(original, i);
            if (!moveChanged && !ppChanged) continue;
            if (moveChanged)
            {
                movesChanged = true;
                pk.SetMove(i, (ushort)Moves[i]);
                int targetPPUp = ppChanged ? MovePPUps[i] : (Moves[i] != 0 && oldMovePPUps.TryGetValue(Moves[i], out int prev) ? prev : 0);
                SetPPUps(pk, i, targetPPUp);
                pk.HealPPIndex(i);
            }
            else
            {
                SetPPUps(pk, i, MovePPUps[i]);
                pk.HealPPIndex(i);
            }
        }
        if (movesChanged)
        {
            var learned = Moves.Where(m => m != 0).ToArray();
            if (learned.Length == 0 || learned.Distinct().Count() != learned.Length)
                throw new InvalidDataException("请保留至少一个招式，并移除重复招式。");
            pk.FixMoves();
        }
        bool statsChanged = Level != original.CurrentLevel || Nature != (int)original.StatAlignment;
        bool effortChanged = false;
        for (int i = 0; i < 6; i++)
        {
            if (pk.Format <= 2 && i == 5) continue;
            if (IV[i] != original.GetIV(i) && !(pk.Format <= 2 && i == 0))
            {
                Range(IV[i], 0, pk.MaxIV, "个体值");
                pk.SetIV(i, IV[i]);
                statsChanged = true;
            }
            int old = original switch { IAwakened av => av.GetAV(i), IGanbaru gv => gv.GetGV(i), _ => original.GetEV(i) };
            if (Effort[i] == old) continue;
            effortChanged = statsChanged = true;
            switch (pk)
            {
                case IAwakened av:
                    Range(Effort[i], 0, AwakeningUtil.AwakeningMax, "觉醒值");
                    av.SetAV(i, (byte)Effort[i]); break;
                case IGanbaru gv:
                    Range(Effort[i], 0, pk.GetMaxGanbaru(i), "奋斗值");
                    gv.SetGV(i, (byte)Effort[i]); break;
                default:
                    Range(Effort[i], 0, pk.MaxEV, "努力值");
                    pk.SetEV(i, Effort[i]); break;
            }
        }
        if (effortChanged && pk.Format >= 3 && pk is not (IAwakened or IGanbaru) && Effort.Sum() > 510)
            throw new InvalidDataException("努力值合计不能超过 510。");
        if (statsChanged && original.PartyStatsPresent)
        {
            int damage = original.Stat_HPMax - original.Stat_HPCurrent;
            Span<ushort> stats = stackalloc ushort[6];
            pk.LoadStats(pk.PersonalInfo, stats);
            pk.SetStats(stats);
            pk.Stat_Level = pk.CurrentLevel;
            pk.Stat_HPCurrent = original.Stat_HPCurrent == 0 ? 0 : Math.Clamp(pk.Stat_HPMax - damage, 1, pk.Stat_HPMax);
        }
        pk.RefreshChecksum();
        return pk;
    }

    private static void Range(int value, int min, int max, string field)
    {
        if (value < min || value > max) throw new InvalidDataException($"{field}范围是 {min}–{max}。");
    }
}
