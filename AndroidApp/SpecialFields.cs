using PKHeX.Core;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    static readonly Dictionary<string, string> FieldLabels = new()
    {
        ["DynamaxLevel"] = "极巨化等级",
        ["CanGigantamax"] = "超极巨化因子",
        ["IsAlpha"] = "头目",
        ["TeraTypeOverride"] = "太晶属性覆盖",
        ["Scale"] = "体型",
        ["HeightScalar"] = "身高值",
        ["WeightScalar"] = "体重值",
        ["ContestCool"] = "帅气（华丽大赛）",
        ["ContestBeauty"] = "美丽（华丽大赛）",
        ["ContestCute"] = "可爱（华丽大赛）",
        ["ContestSmart"] = "聪明（华丽大赛）",
        ["ContestTough"] = "强壮（华丽大赛）",
        ["ContestSheen"] = "光泽度",
        ["OriginalTrainerFriendship"] = "原训练家亲密度",
        ["HandlingTrainerFriendship"] = "当前训练家亲密度",
        ["Affection"] = "友好度",
        ["Enjoyment"] = "愉悦度",
        ["Fullness"] = "饱食度",
        ["Sociability"] = "社交度",
        ["BattleVersion"] = "对战版本标记",
        ["ObedienceLevel"] = "听话等级",
        ["FormArgument"] = "形态参数",
    };

    void SpecialFields(PKM pk, Action<PKM> finish)
    {
        var ribbons = RibbonInfo.GetRibbonInfo(pk).ToDictionary(r => r.Name);
        // Only properties represented by the standard editor's specialized controls (HyperTrainFlags is edited on the Stats tab).
        var properties = pk.GetType().GetProperties().Where(p => p.CanRead && p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 &&
            (ribbons.ContainsKey(p.Name) || FieldLabels.ContainsKey(p.Name)) &&
            (p.PropertyType == typeof(bool) || p.PropertyType == typeof(byte) || p.PropertyType == typeof(ushort) || p.PropertyType == typeof(uint) || p.PropertyType == typeof(int) || p.PropertyType.IsEnum)).ToArray();
        string Label(System.Reflection.PropertyInfo p) => FieldLabels.TryGetValue(p.Name, out var zh) ? $"{zh} ({p.Name})" : p.Name;
        SearchChoice("奖章与世代专有字段", properties.Select((p, i) => new ComboItem($"{Label(p)} · {p.GetValue(pk)}", i)).ToList(), e =>
        {
            var prop = properties[e.Value]; var current = prop.GetValue(pk);
            if (prop.PropertyType == typeof(bool))
            {
                Confirm($"切换 {Label(prop)}？", "切换", () => { prop.SetValue(pk, !((bool)current!)); finish(pk); }); return;
            }
            Ask(Label(prop), current?.ToString() ?? "", t =>
            {
                var value = prop.PropertyType.IsEnum ? Enum.Parse(prop.PropertyType, t, true) : Convert.ChangeType(t, prop.PropertyType);
                if (ribbons.TryGetValue(prop.Name, out var r) && Convert.ToInt32(value) > r.MaxCount) throw new InvalidDataException("超过该奖章的数量上限。");
                prop.SetValue(pk, value); finish(pk);
            });
        });
    }
}
