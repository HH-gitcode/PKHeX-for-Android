using System.IO.Compression;
using PKHeX.Core;
using PocketEditor;

internal static class WorkshopChecks
{
    public static void Run(string savePath, string upstream)
    {
        var ctx=new SaveSession(File.ReadAllBytes(savePath),Path.GetFileName(savePath));
        var sav=ctx.Save;
        void Require(bool ok,string what){if(!ok)throw new InvalidDataException(what);}
        var lead=ctx.Read(new(-1,0));
        var desktop=new LegalityAnalysis(lead,sav.Personal);
        Require(EntityWorkshop.Analyze(lead,sav).Details==desktop.Report("zh-Hans",true),"Chinese legality report");
        var batch=EntityWorkshop.AnalyzeSave(sav);
        Console.WriteLine($"White: full scan {batch.Members.Count} entities, {batch.Members.Count(m=>m.Position?.Party==true && !m.Report.Passed)} invalid party members");
        Require(batch.Members.Count(m=>m.Position?.Party==true && !m.Report.Passed)==6,"Party reports");
        var blank=EntityWorkshop.NewEntity(sav,506,0);
        Require(blank.OriginalTrainerName==sav.OT && blank.Species==506,"Blank trainer/template");
        var enc=EntityWorkshop.Encounters(blank,sav,GameVersion.W).First();
        var generated=EntityWorkshop.Generate(enc,sav,GameVersion.W);
        var blackEncounter=EntityWorkshop.Encounters(blank,sav,GameVersion.B).First();
        var black=EntityWorkshop.Generate(blackEncounter,sav,GameVersion.B);
        Require(black.Version==GameVersion.B && EntityWorkshop.Analyze(black,sav).Passed,"Black encounter in White save");
        Require(EntityWorkshop.Analyze(generated,sav).Passed,"Generated White encounter: "+EntityWorkshop.Analyze(generated,sav).Summary);
        var target=new Position(0,0);
        var previous=SaveSession.ExportEntity(ctx.Read(target));
        ctx.Put(target,generated,true);
        ctx.Undo();Require(previous.SequenceEqual(SaveSession.ExportEntity(ctx.Read(target))),"Undo");
        ctx.Redo();Require(ctx.Read(target).Species==506,"Redo");
        var reopened=SaveUtil.GetSaveFile(ctx.ExportSave())!;
        Require(reopened.ChecksumsValid && reopened.GetBoxSlotAtIndex(0,0).Species==506,"Workshop save export");
        var file=SaveSession.ExportEntity(generated);
        Require(EntityWorkshop.ReadEntity(file,"Lillipup.pk5").Species==506,"Individual readback");
        var broken=generated.Clone();broken.Move1=ushort.MaxValue;broken.RefreshChecksum();
        Require(!EntityWorkshop.Analyze(broken,sav).Passed,"Impossible move");
        try{EntityWorkshop.ReadEntity([1,2,3],"bad.pk5");throw new Exception("Accepted bad file");}catch(InvalidDataException){}
        using var zip=ZipFile.OpenRead(upstream);
        foreach(var category in new[]{"Legal","Illegal"}){
            var entry=zip.Entries.First(e=>e.FullName.Contains("/Legality/"+category+"/") && e.Name.EndsWith(".pk5"));
            using var ins=entry.Open();using var ms=new MemoryStream();ins.CopyTo(ms);
            var fixture=EntityWorkshop.ReadEntity(ms.ToArray(),entry.Name);
            Require(EntityWorkshop.Analyze(fixture,sav).Passed==(category=="Legal"),category+" fixture "+entry.Name);
        }
        if(Environment.GetEnvironmentVariable("PKHEX_SMOKE_OUTPUT") is string dir){
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir,"created.pk5"),file);
            File.WriteAllBytes(Path.Combine(dir,"created-white.sav"),ctx.ExportSave());
        }
        Console.WriteLine("PASS draft creation, encounter, Chinese reports, legal/illegal/broken samples, undo/redo, save and entity export");
    }
}
