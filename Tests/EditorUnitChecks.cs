using PKHeX.Core;
using PocketEditor;

internal static class EditorUnitChecks
{
    public static void Run()
    {
        void Require(bool ok, string what)
        {
            if (!ok) throw new InvalidDataException("FAIL: " + what);
        }

        // 1. Gen 9 OriginalNature vs StatAlignment (Mint) independence
        {
            var sav9 = BlankSaveFile.Get(GameVersion.SL, "Test", LanguageID.ChineseS);
            var pk9 = EntityWorkshop.NewEntity(sav9, (ushort)Species.Pikachu, 0);
            pk9.Nature = Nature.Hardy;
            pk9.StatAlignment = Nature.Hardy;
            pk9.RefreshChecksum();

            var edit = new MemberEdits(pk9)
            {
                OriginalNature = (int)Nature.Adamant,
                Nature = (int)Nature.Jolly,
            };
            var applied = edit.Apply();
            Require(applied.Nature == Nature.Adamant, "Gen 9 OriginalNature should be Adamant");
            Require(applied.StatAlignment == Nature.Jolly, "Gen 9 StatAlignment (Mint) should be Jolly");

            var editMintOnly = new MemberEdits(applied) { Nature = (int)Nature.Timid };
            var applied2 = editMintOnly.Apply();
            Require(applied2.Nature == Nature.Adamant, "Changing Mint should not overwrite OriginalNature");
            Require(applied2.StatAlignment == Nature.Timid, "Mint should update to Timid");
        }

        // 2. Ability slot switching (including Hidden Ability)
        {
            var sav9 = BlankSaveFile.Get(GameVersion.SL, "Test", LanguageID.ChineseS);
            var pk9 = EntityWorkshop.NewEntity(sav9, (ushort)Species.Pikachu, 0);
            Require(pk9.PersonalInfo.AbilityCount >= 3, "Pikachu should have 3 ability slots in Gen 9");

            var edit = new MemberEdits(pk9) { AbilityIndex = 2 };
            var applied = edit.Apply();
            Require(applied.AbilityNumber == 4, "AbilityIndex=2 should set AbilityNumber=4 (Hidden)");
            Require(MemberEdits.ResolveAbilityIndex(applied) == 2, "ResolveAbilityIndex should return 2");
        }

        // 3. Move reordering preserves PPUps, replacement resets PPUps, manual PPUps respected
        {
            var sav5 = BlankSaveFile.Get(GameVersion.W, "Test", LanguageID.English);
            var pk5 = EntityWorkshop.NewEntity(sav5, (ushort)Species.Lillipup, 0);
            pk5.Move1 = (ushort)Move.Tackle;
            pk5.Move2 = (ushort)Move.Bite;
            pk5.Move1_PPUps = 3;
            pk5.Move2_PPUps = 1;
            pk5.HealPP();
            pk5.RefreshChecksum();

            // Swap Move 1 and Move 2 without changing PPUps explicitly
            var swapEdit = new MemberEdits(pk5);
            (swapEdit.Moves[0], swapEdit.Moves[1]) = (swapEdit.Moves[1], swapEdit.Moves[0]);
            var swapped = swapEdit.Apply();
            Require(swapped.Move1 == (ushort)Move.Bite && swapped.Move1_PPUps == 1, "Swapped Move 1 should preserve Bite's PPUps (1)");
            Require(swapped.Move2 == (ushort)Move.Tackle && swapped.Move2_PPUps == 3, "Swapped Move 2 should preserve Tackle's PPUps (3)");

            // Replace Move 1 with a new move -> PPUps should reset to 0
            var replaceEdit = new MemberEdits(swapped);
            replaceEdit.Moves[0] = (ushort)Move.TakeDown;
            var replaced = replaceEdit.Apply();
            Require(replaced.Move1 == (ushort)Move.TakeDown && replaced.Move1_PPUps == 0, "Replaced move should reset PPUps to 0");

            // Manually set Move 1 PPUps to 2
            var ppEdit = new MemberEdits(replaced);
            ppEdit.MovePPUps[0] = 2;
            var ppApplied = ppEdit.Apply();
            Require(ppApplied.Move1_PPUps == 2, "Manual PP Up should apply");
        }

        // 4. Cross-version Legalize (Black encounter legalized inside White save)
        {
            var savW = BlankSaveFile.Get(GameVersion.W, "Test", LanguageID.English);
            var pk = EntityWorkshop.NewEntity(savW, (ushort)Species.Lillipup, 0);
            pk.Version = GameVersion.B;
            pk.CurrentLevel = 5;
            pk.RefreshChecksum();

            var (legalized, _) = EntityWorkshop.Legalize(pk, savW);
            Require(legalized.Species == (ushort)Species.Lillipup, "Legalized species mismatch");
            Require(EntityWorkshop.Analyze(legalized, savW).Passed, "Cross-version Legalize should pass legality check");
        }

        // 5. Thread-safe GetLegalMoves + Analyze concurrency
        {
            var sav9 = BlankSaveFile.Get(GameVersion.SL, "Test", LanguageID.ChineseS);
            var pk9 = EntityWorkshop.NewEntity(sav9, (ushort)Species.Pikachu, 0);
            var tasks = Enumerable.Range(0, 8).Select(i => Task.Run(() =>
            {
                for (int k = 0; k < 5; k++)
                {
                    if ((i + k) % 2 == 0)
                    {
                        var legal = EntityWorkshop.GetLegalMoves(pk9, sav9);
                        Require(legal.CanLearn((ushort)Move.Thunderbolt), "Pikachu should be able to learn Thunderbolt");
                    }
                    else
                    {
                        var report = EntityWorkshop.Analyze(pk9, sav9);
                        Require(report.Status.Length > 0, "Analyze should return status");
                    }
                }
            })).ToArray();
            Task.WaitAll(tasks);
        }

        // 6. Chinese localized location lists across generations
        {
            var g2 = SaveSession.Chinese.Met.GetLocationList(GameVersion.C, EntityContext.Gen2, false);
            var g5 = SaveSession.Chinese.Met.GetLocationList(GameVersion.W, EntityContext.Gen5, false);
            var g9 = SaveSession.Chinese.Met.GetLocationList(GameVersion.SL, EntityContext.Gen9, false);
            Require(g2.Count > 10 && g5.Count > 10 && g9.Count > 10, "Localized location lists should be populated");
        }

        // 7. In-place surgical Legalize on Legends: Z-A Lv.60 Altaria (missing Plus Move flags)
        {
            var savZA = BlankSaveFile.Get(GameVersion.ZA, "小智", LanguageID.ChineseS);
            var altariaTemplate = EntityWorkshop.NewEntity(savZA, (ushort)Species.Altaria, 0);
            var enc = EntityWorkshop.Encounters(altariaTemplate, savZA, GameVersion.ZA).First();
            var altaria = EntityWorkshop.Generate(enc, savZA, GameVersion.ZA);
            altaria.CurrentLevel = 60; // raises level without updating Plus Move flags -> reproduces user's exact screenshot!
            altaria.OriginalTrainerName = "小霞";
            altaria.RefreshChecksum();
            Require(!EntityWorkshop.Analyze(altaria, savZA).Passed, "Lv.60 Altaria without updated Plus flags should fail legality");

            var (fixedAltaria, changes) = EntityWorkshop.Legalize(altaria, savZA);
            Require(EntityWorkshop.Analyze(fixedAltaria, savZA).Passed, "Surgically legalized Lv.60 Altaria should pass legality");
            Require(fixedAltaria.CurrentLevel == 60, "In-place Legalize MUST preserve Level 60");
            Require(fixedAltaria.OriginalTrainerName == "小霞", "In-place Legalize MUST preserve OriginalTrainerName");
            Require(changes.Contains("原地修复"), "Should use in-place repair rather than template rebuild: " + changes);
        }

        // 8. In-place surgical Legalize replacing ONLY an illegal move while preserving Level, valid moves, OT & IVs
        {
            var savW = BlankSaveFile.Get(GameVersion.W, "Trainer", LanguageID.English);
            var template = EntityWorkshop.NewEntity(savW, (ushort)Species.Lillipup, 0);
            var enc = EntityWorkshop.Encounters(template, savW, GameVersion.W).First();
            var pup = EntityWorkshop.Generate(enc, savW, GameVersion.W);
            pup.CurrentLevel = 55;
            pup.OriginalTrainerName = "KeepMe";
            pup.Move1 = (ushort)Move.Tackle;
            pup.Move2 = (ushort)Move.Judgment; // illegal move!
            pup.HealPP();
            pup.RefreshChecksum();
            Require(!EntityWorkshop.Analyze(pup, savW).Passed, "Lillipup with Judgment should fail legality");

            var (fixedPup, changes) = EntityWorkshop.Legalize(pup, savW);
            Require(EntityWorkshop.Analyze(fixedPup, savW).Passed, "In-place move repair should pass legality");
            Require(fixedPup.CurrentLevel == 55, "In-place move repair MUST preserve Level 55");
            Require(fixedPup.OriginalTrainerName == "KeepMe", "In-place move repair MUST preserve OT");
            Require(fixedPup.Move1 == (ushort)Move.Tackle || fixedPup.Move2 == (ushort)Move.Tackle, "Valid move Tackle should be preserved");
            Require(changes.Contains("原地修复"), "Should report in-place repair: " + changes);
        }

        // 9. Template fallback still preserves user's Level, EVs, and Mint Nature
        {
            var savSV = BlankSaveFile.Get(GameVersion.SL, "Trainer", LanguageID.ChineseS);
            var blank = EntityWorkshop.NewEntity(savSV, (ushort)Species.Pikachu, 0);
            blank.CurrentLevel = 75;
            blank.StatAlignment = Nature.Timid;
            blank.SetEV(3, 252);
            blank.SetEV(4, 252);
            blank.RefreshChecksum();

            var (rebuilt, changes) = EntityWorkshop.Legalize(blank, savSV);
            Require(EntityWorkshop.Analyze(rebuilt, savSV).Passed, "Fallback legalized Pikachu should pass legality");
            Require(rebuilt.CurrentLevel == 75, "Fallback Legalize should preserve Level 75");
            Require(rebuilt.StatAlignment == Nature.Timid, "Fallback Legalize should preserve Mint Nature Timid");
            Require(rebuilt.GetEV(3) == 252 && rebuilt.GetEV(4) == 252, "Fallback Legalize should preserve EVs");
        }

        // 10. Cross-version & cross-generation Legalize keeps original source.Version (never silently overwritten to save.Version or ZA)
        {
            // 10a: Scarlet origin inside Violet save
            var savVL = BlankSaveFile.Get(GameVersion.VL, "Trainer", LanguageID.English);
            var blankSl = EntityWorkshop.NewEntity(savVL, (ushort)Species.Pikachu, 0);
            blankSl.Version = GameVersion.SL;
            blankSl.CurrentLevel = 65;
            blankSl.RefreshChecksum();

            var (legalizedSl, _) = EntityWorkshop.Legalize(blankSl, savVL);
            Require(EntityWorkshop.Analyze(legalizedSl, savVL).Passed, "Scarlet->Violet Legalize should pass");
            Require(legalizedSl.Version == GameVersion.SL, $"Expected Scarlet origin to be preserved, got {legalizedSl.Version}");
            Require(legalizedSl.CurrentLevel == 65, "Expected Level 65 to be preserved");

            // 10b: Emerald (Gen 3 Hoenn) origin inside White (Gen 5 Unova) save
            var savW = BlankSaveFile.Get(GameVersion.W, "Trainer", LanguageID.English);
            var blankE = EntityWorkshop.NewEntity(savW, (ushort)Species.Pikachu, 0);
            blankE.Version = GameVersion.E;
            blankE.CurrentLevel = 65;
            blankE.RefreshChecksum();

            var (legalizedE, _) = EntityWorkshop.Legalize(blankE, savW);
            Require(EntityWorkshop.Analyze(legalizedE, savW).Passed, "Emerald->White Legalize should pass");
            Require(legalizedE.Version == GameVersion.E, $"Expected Emerald origin to be preserved, got {legalizedE.Version}");
            Require(legalizedE.CurrentLevel == 65, "Expected Level 65 to be preserved");
        }

        // 11. Evolved-only Pokémon (Gholdengo in Legends: Z-A & Scarlet) via pre-evolution (Gimmighoul -> Gholdengo)
        {
            var savZA = BlankSaveFile.Get(GameVersion.ZA, "小智", LanguageID.ChineseS);
            var gholdengoZA = EntityWorkshop.NewEntity(savZA, (ushort)Species.Gholdengo, 0);
            var inPlace = EntityWorkshop.TryRepairInPlace(gholdengoZA, savZA);
            Require(inPlace.NeedsOptions, "Blank Gholdengo should request template options");
            var resZA = EntityWorkshop.LegalizeFromTemplate(gholdengoZA, savZA, new LegalizeOptions());
            Require(resZA.Entity != null, "Gholdengo in ZA should succeed via Gimmighoul pre-evolution: " + resZA.ConflictReason);
            Require(resZA.Entity!.Species == (ushort)Species.Gholdengo && EntityWorkshop.Analyze(resZA.Entity, savZA).Passed, "Gholdengo ZA should pass legality");

            // Gholdengo in Scarlet (always evolves from Gimmighoul with FormArgument=999)
            var savSL = BlankSaveFile.Get(GameVersion.SL, "小智", LanguageID.ChineseS);
            var gholdengoSL = EntityWorkshop.NewEntity(savSL, (ushort)Species.Gholdengo, 0);
            gholdengoSL.CurrentLevel = 50;
            var resSL = EntityWorkshop.LegalizeFromTemplate(gholdengoSL, savSL, new LegalizeOptions());
            Require(resSL.Entity != null, "Gholdengo in Scarlet should succeed via Gimmighoul pre-evolution: " + resSL.ConflictReason);
            Require(resSL.Entity!.Species == (ushort)Species.Gholdengo && resSL.Entity.CurrentLevel == 50, "Gholdengo SL should keep Species & Level 50");
            Require(EntityWorkshop.Analyze(resSL.Entity, savSL).Passed, "Gholdengo SL should pass legality");
        }

        // 12. Shiny-locked conflict diagnosis + one-tap relax (Shiny Victini in White)
        {
            var savW = BlankSaveFile.Get(GameVersion.W, "Trainer", LanguageID.English);
            var victini = EntityWorkshop.NewEntity(savW, (ushort)Species.Victini, 0);
            victini.SetIsShiny(true);
            victini.RefreshChecksum();

            var strict = EntityWorkshop.LegalizeFromTemplate(victini, savW, new LegalizeOptions(LockShiny: true, LockOrigin: true));
            Require(strict.Entity == null, "Shiny Victini with LockShiny=true should report conflict");
            Require(strict.RelaxedOptions is { LockShiny: false }, "Should diagnose LockShiny conflict: " + strict.ConflictReason);

            var relaxed = EntityWorkshop.LegalizeFromTemplate(victini, savW, strict.RelaxedOptions!);
            Require(relaxed.Entity != null && EntityWorkshop.Analyze(relaxed.Entity, savW).Passed, "Relaxed Victini should pass legality");
        }

        // 13. Origin-locked conflict diagnosis + one-tap relax (Sword origin in Violet save)
        {
            var savVL = BlankSaveFile.Get(GameVersion.VL, "小智", LanguageID.ChineseS);
            var blankSw = EntityWorkshop.NewEntity(savVL, (ushort)Species.Pikachu, 0);
            blankSw.Version = GameVersion.SW;
            blankSw.RefreshChecksum();

            var strict = EntityWorkshop.LegalizeFromTemplate(blankSw, savVL, new LegalizeOptions(LockShiny: true, LockOrigin: true));
            Require(strict.Entity == null, "Sword origin in Violet with LockOrigin=true (no HOME tracker) should report conflict");
            Require(strict.RelaxedOptions is { LockOrigin: false }, "Should diagnose LockOrigin conflict: " + strict.ConflictReason);

            var relaxed = EntityWorkshop.LegalizeFromTemplate(blankSw, savVL, strict.RelaxedOptions!);
            Require(relaxed.Entity != null && EntityWorkshop.Analyze(relaxed.Entity, savVL).Passed, "Relaxed Sword->Violet should pass legality");
        }

        Console.WriteLine("PASS all standalone Editor unit checks (13/13)");
    }
}
