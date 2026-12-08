using PKHeX.Core;
using PocketEditor;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

static void Exercise(byte[] data, string name)
{
    var session = new SaveSession(data, name);
    var save = session.Save;
    Console.WriteLine($"{session.VersionName} ({save.Version}): {save.PartyCount} party, {save.BoxCount} boxes");
    var lead = new Position(-1, 0);
    var pk = session.Read(lead);
    Check(pk.Species != 0, "Missing party leader");
    Console.WriteLine($"{session.SpeciesName(pk)}, Lv.{pk.CurrentLevel}");
    var edit = new MemberEdits(pk) { Level = pk.CurrentLevel == 100 ? 99 : pk.CurrentLevel + 1 };
    edit.IV[1] = pk.GetIV(1) == 0 ? 1 : pk.GetIV(1) - 1;
    edit.Effort[1] = Math.Max(0, edit.Effort[1] - 1);
    if (pk.Format >= 3) edit.Nature = (edit.Nature + 1) % 25;
    int move = session.Choices.Moves.First(m => m.Value > 0 && !edit.Moves.Contains(m.Value)).Value;
    edit.Moves[0] = move;
    session.Put(lead, edit.Apply());
    int originalCount = save.PartyCount;
    var end = new Position(save.BoxCount - 1, save.BoxSlotCount - 1);
    var other = new Position(0, 0);
    var entity = SaveSession.ExportEntity(session.Read(lead));
    session.Import(end, entity, "member." + pk.Extension);
    var boxEdit = new MemberEdits(session.Read(end)) { Nickname = "TEST" };
    session.Put(end, boxEdit.Apply());
    session.Swap(end, other);
    Check(session.Read(other).Nickname == "TEST", "Box move");
    session.Swap(lead, other);
    Check(session.Read(lead).Nickname == "TEST", "Party/box swap");
    Check(session.Read(other).CurrentLevel == edit.Level && save.PartyCount == originalCount, "Swap changed party size or level");
    var before = SaveSession.ExportEntity(session.Read(other));
    try { session.Import(other, [1,2,3], "bad.pk5"); throw new Exception("Invalid import accepted"); }
    catch (InvalidDataException) { }
    Check(before.SequenceEqual(SaveSession.ExportEntity(session.Read(other))), "Failed import changed destination");
    var reopened = SaveUtil.GetSaveFile(session.ExportSave(), name) ?? throw new Exception("Unrecognized export");
    Check(reopened.ChecksumsValid, "Invalid save checksums");
    Check(reopened.GetPartySlotAtIndex(0).Nickname == "TEST" && reopened.GetBoxSlotAtIndex(0,0).CurrentLevel == edit.Level, "Readback mismatch");
    var result = reopened.GetBoxSlotAtIndex(0,0);
    Check(result.GetIV(1) == edit.IV[1] && result.GetMove(0) == move && (pk.Format < 3 || (int)result.StatAlignment == edit.Nature), "Battle field mismatch");
    if (Environment.GetEnvironmentVariable("PKHEX_SMOKE_OUTPUT") is string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, $"roundtrip-{save.Version}.sav"), session.ExportSave());
    }
    Check(session.Dirty, "Export cleared unsaved changes before file write");
    var scratch = new SaveSession(session.ExportSave(), name);
    scratch.Save.PartyData = new List<PKM> { scratch.Read(lead) };
    var empty = new Position(0, 1);
    scratch.Save.SetBoxSlotAtIndex(scratch.Save.BlankPKM, empty.Box, empty.Index);
    try { scratch.Swap(lead, empty); throw new Exception("Last party member removed"); }
    catch (InvalidDataException) { }
    Check(scratch.Save.PartyCount == 1 && scratch.Read(empty).Species == 0, "Last-party rejection changed save");
    scratch.Swap(other, new Position(-1, 1));
    Check(scratch.Save.PartyCount == 2 && scratch.Read(other).Species == 0, "Move into party failed");
    scratch.Swap(new Position(-1, 1), empty);
    Check(scratch.Save.PartyCount == 1 && scratch.Read(empty).Species != 0, "Move to empty box failed");
}

if (args.Length == 1 && args[0] == "--unit") { EditorUnitChecks.Run(); return 0; }
if(args.Length==3 && args[0]=="--workshop") { WorkshopChecks.Run(args[1],args[2]); return 0; }
if (args.Length == 0) throw new ArgumentException("Supply a real save to exercise first.");
var failures = new List<string>();
foreach (string path in args)
{
    try
    {
        Exercise(File.ReadAllBytes(path), Path.GetFileName(path));
    }
    catch (Exception e) { failures.Add($"{Path.GetFileName(path)}: {e}"); }
}
foreach (var failure in failures) Console.WriteLine(failure);
return failures.Count == 0 ? 0 : 1;
