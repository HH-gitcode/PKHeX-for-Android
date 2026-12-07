using PKHeX.Core;

namespace PocketEditor;

public sealed class MemberEdits(PKM original)
{
    public string Nickname = original.Nickname;
    public int Level = original.CurrentLevel;
    public int Nature = (int)original.StatAlignment;
    public int Ability = original.Ability;
    public int Item = original.HeldItem;
    public int[] Moves = Enumerable.Range(0, 4).Select(i => (int)original.GetMove(i)).ToArray();
    public int[] IV = Enumerable.Range(0, 6).Select(original.GetIV).ToArray();
    public int[] Effort = Enumerable.Range(0, 6).Select(i => original switch
    {
        IAwakened av => (int)av.GetAV(i),
        IGanbaru gv => gv.GetGV(i),
        _ => original.GetEV(i)
    }).ToArray();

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
        if (Nature != (int)original.StatAlignment) pk.SetNature((Nature)Nature);
        if (Ability != original.Ability) pk.SetAbility(Ability);
        if (Item != original.HeldItem) pk.HeldItem = Item;
        for (int i = 0; i < 4; i++)
        {
            if (Moves[i] == original.GetMove(i)) continue;
            pk.SetMove(i, (ushort)Moves[i]);
            switch (i)
            {
                case 0: pk.Move1_PPUps = 0; break;
                case 1: pk.Move2_PPUps = 0; break;
                case 2: pk.Move3_PPUps = 0; break;
                case 3: pk.Move4_PPUps = 0; break;
            }
            pk.HealPPIndex(i);
        }
        if (Enumerable.Range(0, 4).Any(i => Moves[i] != original.GetMove(i)))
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
