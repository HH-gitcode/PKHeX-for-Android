using PKHeX.Core;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    void SpecialFields(PKM pk,Action<PKM> finish)
    {
        var ribbons=RibbonInfo.GetRibbonInfo(pk).ToDictionary(r=>r.Name);
        // Only properties represented by the standard editor's specialized controls.
        string[] names=["DynamaxLevel","CanGigantamax","IsAlpha","TeraTypeOverride","Scale","HeightScalar","WeightScalar",
            "ContestCool","ContestBeauty","ContestCute","ContestSmart","ContestTough","ContestSheen",
            "OriginalTrainerFriendship","HandlingTrainerFriendship","Affection","Enjoyment","Fullness",
            "Sociability","BattleVersion","ObedienceLevel","FormArgument","HyperTrainFlags"];
        var properties=pk.GetType().GetProperties().Where(p=>p.CanRead && p.SetMethod?.IsPublic==true && p.GetIndexParameters().Length==0 &&
            (ribbons.ContainsKey(p.Name)||names.Contains(p.Name)) &&
            (p.PropertyType==typeof(bool)||p.PropertyType==typeof(byte)||p.PropertyType==typeof(ushort)||p.PropertyType==typeof(uint)||p.PropertyType==typeof(int)||p.PropertyType.IsEnum)).ToArray();
        SearchChoice("奖章与世代专有字段",properties.Select((p,i)=>new ComboItem($"{p.Name} · {p.GetValue(pk)}",i)).ToList(),e=>
        {
            var prop=properties[e.Value];var current=prop.GetValue(pk);
            if(prop.PropertyType==typeof(bool)){
                Confirm($"切换 {prop.Name}？","切换",()=>{prop.SetValue(pk,!((bool)current!));finish(pk);});return;
            }
            Ask(prop.Name,current?.ToString()??"",t=>{
                var value=prop.PropertyType.IsEnum?Enum.Parse(prop.PropertyType,t,true):Convert.ChangeType(t,prop.PropertyType);
                if(ribbons.TryGetValue(prop.Name,out var r)&&Convert.ToInt32(value)>r.MaxCount)throw new InvalidDataException("超过该奖章的数量上限。");
                prop.SetValue(pk,value);finish(pk);
            });
        });
    }
}
