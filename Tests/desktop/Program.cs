using System.Reflection;
using System.Runtime.CompilerServices;
using PKHeX.Core;
using PKHeX.WinForms;
using PKHeX.WinForms.Controls;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length != 3)
            throw new ArgumentException("输入原始白存档、导出存档和 PK5，或输入 --games、样本目录和导出目录。");

        var mainType = typeof(PKHeX.WinForms.Main);
        RuntimeHelpers.RunClassConstructor(mainType.Assembly.GetType("PKHeX.WinForms.Program")!.TypeHandle);
        using var window = new PKHeX.WinForms.Main();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var open = mainType.GetMethod("OpenFile", flags, [typeof(Memory<byte>), typeof(string), typeof(string)])!;
        void Open(string path, bool memoryOnly = false) => open.Invoke(window,
            [new Memory<byte>(File.ReadAllBytes(path)), memoryOnly ? string.Empty : path, Path.GetExtension(path)]);
        var saveEditor = (SAVEditor)mainType.GetField("C_SAV", flags)!.GetValue(window)!;
        var entityEditor = (PKMEditor)mainType.GetField("PKME_Tabs", flags)!.GetValue(window)!;

        if (args[0] == "--encounter")
        {
            Open(args[1], memoryOnly: true);
            Open(args[2]);
            var pk = entityEditor.Data;
            var report = new LegalityAnalysis(pk, saveEditor.SAV.Personal);
            if (pk is not PK5 || pk.Species != 506 || pk.CurrentLevel != 2 || !pk.ChecksumValid || !report.Valid)
                throw new InvalidDataException(report.Report("zh-Hans", true));
            Console.WriteLine("PASS 桌面回读独立相遇 PK5，2 级小约克，合法性通过。");
            return;
        }
        if (args[0] == "--games")
        {
            string[] files = ["pokemon_red.sav", "pokemon_crystal.sav", "pokemon_emerald.sav",
                "pokemon_platinum.sav", "X-main", "Shield-main"];
            foreach (var file in files)
            {
                var source = Path.Combine(args[1], file);
                Open(source);
                var expected = saveEditor.SAV;
                Open(Path.Combine(args[2], file));
                var result = saveEditor.SAV;
                if (!result.ChecksumsValid || result.Version != expected.Version || result.OT != expected.OT
                    || result.PartyCount != expected.PartyCount || result.BoxCount != expected.BoxCount)
                    throw new InvalidDataException($"{file}: 来源 {expected.Version}/{expected.OT}/{expected.PartyCount}/{expected.BoxCount}, "
                        + $"桌面回读 {result.Version}/{result.OT}/{result.PartyCount}/{result.BoxCount}, 校验 {result.ChecksumsValid}。");
                for (int i = 0; i < expected.PartyCount; i++)
                {
                    var a = expected.GetPartySlotAtIndex(i);
                    var b = result.GetPartySlotAtIndex(i);
                    if (a.Species != b.Species || a.CurrentLevel != b.CurrentLevel || a.Nickname != b.Nickname)
                        throw new InvalidDataException($"{file} 队伍第 {i + 1} 位有误。");
                }
                Console.WriteLine($"PASS {file} {result.Version}, party {result.PartyCount}, boxes {result.BoxCount}");
            }
            return;
        }

        // The source may be a read-only message attachment. Only exported copies need a writable path.
        Open(args[0], memoryOnly: true);
        var original = saveEditor.SAV;
        if (original.Version != GameVersion.W || original.PartyCount != 6 || original.GetBoxSlotAtIndex(7, 0).Species != 0)
            throw new InvalidDataException("输入存档与本测试的白版样本不匹配。");
        Open(args[1]);
        var edited = saveEditor.SAV;
        if (edited.Version != GameVersion.W || !edited.ChecksumsValid || edited.PartyCount != 6)
            throw new InvalidDataException("桌面版回读的存档或队伍有误。");
        for (int i = 0; i < original.PartyCount; i++)
        {
            var before = new LegalityAnalysis(original.GetPartySlotAtIndex(i), original.Personal);
            var after = new LegalityAnalysis(edited.GetPartySlotAtIndex(i), edited.Personal);
            if (!before.Parsed || before.Valid || before.Report("zh-Hans", true) != after.Report("zh-Hans", true))
                throw new InvalidDataException($"队伍第 {i + 1} 位的合法性报告与预期不符。");
        }
        var member = edited.GetBoxSlotAtIndex(7, 0);
        var legality = new LegalityAnalysis(member, edited.Personal);
        if (member.Species != 506 || member.CurrentLevel != 2 || !legality.Valid)
            throw new InvalidDataException(legality.Report("zh-Hans"));
        Console.WriteLine("PASS 桌面回读白存档：校验和正确，队伍六只原始报告一致，盒子 8 第 1 位是通过检查的 2 级小约克。");

        Open(args[2]);
        var single = entityEditor.Data;
        if (single is not PK5 || single.Species != 506 || single.CurrentLevel != 1 || !single.ChecksumValid)
            throw new InvalidDataException("桌面版回读的空白创建 PK5 有误。");
        Console.WriteLine("PASS 桌面回读独立 PK5：1 级小约克，个体校验和正确。");
    }
}
