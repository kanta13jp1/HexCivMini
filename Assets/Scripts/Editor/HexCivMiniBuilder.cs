using System;
using System.IO;
using HexCivMini.Core;
using HexCivMini.Runtime;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class HexCivMiniBuilder
{
    private const string ScenePath = "Assets/Scenes/Main.unity";
    private const string WebGLOutDir = "Build/WebGL";

    public static void RunCoreTests()
    {
        try
        {
            RunCoreTestsInternal();
            Debug.Log("[CORE_TESTS_OK] 20/20 PASSED");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[CORE_TESTS_FAILED] {ex}");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }

    public static void PerformWebGLBuild()
    {
        try
        {
            RunCoreTestsInternal();
            BuildMainScene();
            ApplyWebGLSettings();

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            }

            Directory.CreateDirectory(WebGLOutDir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = WebGLOutDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[WEBGL_BUILD_FAILED] result={report.summary.result} errors={report.summary.totalErrors}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            Debug.Log($"[WEBGL_BUILD_OK] totalSize={report.summary.totalSize} output={Path.GetFullPath(WebGLOutDir)}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[WEBGL_BUILD_FAILED] {ex}");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else throw;
        }
    }

    public static void BuildMainScene()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("HexCivMiniController");
        root.AddComponent<HexCivMiniController>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log($"[SCENE_OK] Saved {ScenePath}");
    }

    public static void ApplyWebGLSettings()
    {
        EnsureAlwaysIncludedShaders();

        PlayerSettings.productName = "HexCiv Mini";
        PlayerSettings.companyName = "JibunInc";
        PlayerSettings.runInBackground = true;
        PlayerSettings.defaultWebScreenWidth = 960;
        PlayerSettings.defaultWebScreenHeight = 600;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.WebGL.template = "APPLICATION:Default";
        AssetDatabase.SaveAssets();
    }

    private static void EnsureAlwaysIncludedShaders()
    {
        var graphicsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        var graphicsAsset = graphicsAssets != null && graphicsAssets.Length > 0 ? graphicsAssets[0] : null;
        if (graphicsAsset == null) return;
        var so = new SerializedObject(graphicsAsset);
        var prop = so.FindProperty("m_AlwaysIncludedShaders");
        if (prop == null || !prop.isArray) return;

        string[] required = { "Standard", "Unlit/Color", "Sprites/Default", "UI/Default" };
        foreach (string sName in required)
        {
            Shader s = Shader.Find(sName);
            if (s == null) continue;
            bool exists = false;
            for (int i = 0; i < prop.arraySize; i++)
            {
                if (prop.GetArrayElementAtIndex(i).objectReferenceValue == s)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                int idx = prop.arraySize;
                prop.InsertArrayElementAtIndex(idx);
                prop.GetArrayElementAtIndex(idx).objectReferenceValue = s;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new Exception("Assertion failed: " + msg);
    }

    private static void RunCoreTestsInternal()
    {
        // 1. All 3 stages load cleanly
        var engine = new SiegeGameEngine();
        for (int i = 0; i < SiegeGameEngine.StageCount; i++)
        {
            engine.LoadStage(i);
            AssertTrue(engine.Tiles.Count == 35, $"Stage {i} tile count == 35");
            AssertTrue(engine.CountAlive(Faction.Player) >= 3, $"Stage {i} player units >= 3");
            AssertTrue(engine.CountAlive(Faction.Enemy) >= 3, $"Stage {i} enemy units >= 3");
            AssertTrue(engine.Outcome == GameOutcome.Ongoing, $"Stage {i} ongoing");
        }

        // 2. Hex distance & offset conversion
        AssertTrue(HexCoord.Distance(new HexCoord(0, 0), new HexCoord(2, -1)) == 2, "Hex distance == 2");

        // 3. BFS reachable excludes Water and occupied tiles
        engine.LoadStage(0);
        var sword = engine.Units[0];
        var reach = engine.GetReachableTiles(sword.Id);
        AssertTrue(reach.Count > 0, "Sword has reachable tiles");
        foreach (var c in reach)
        {
            AssertTrue(engine.Tiles[c].IsPassable, "Reachable tile must be passable");
            AssertTrue(engine.GetUnitAt(c) == null, "Reachable tile must be unoccupied");
        }

        // 4. Archer range 2
        var archer = engine.Units[2];
        AssertTrue(archer.Kind == UnitKind.Archer && archer.Rng == 2, "Archer rng == 2");
        var adjPos = new HexCoord(sword.Pos.Q + 1, sword.Pos.R);
        // Move archer next to enemy manually via fresh test scenario
        engine.LoadStage(0);
        var pArcher = engine.Units[2];
        var enemy0 = engine.Units[3];
        pArcher.Pos = new HexCoord(enemy0.Pos.Q - 2, enemy0.Pos.R);
        var atkIds = engine.GetAttackableUnitIds(pArcher.Id);
        AssertTrue(atkIds.Contains(enemy0.Id), "Archer hits at distance 2");

        // 5. Combat damage & terrain defense bonus (+1)
        int beforeHp = enemy0.Hp;
        var combat = engine.TryAttack(pArcher.Id, enemy0.Id);
        AssertTrue(combat != null && combat.DamageToDefender == 3, "Plains archer hit deals 3");
        AssertTrue(combat.CounterDamage == 0, "Melee enemy cannot counter range 2 archer");
        AssertTrue(enemy0.Hp == beforeHp - 3, "Enemy HP reduced");

        // 6. Forest/Hill gives +1 defense against melee
        engine.LoadStage(0);
        var pSword = engine.Units[0];
        var eSword = engine.Units[3];
        var forestCoord = SiegeGameEngine.OffsetToAxial(4, 1);
        AssertTrue(engine.Tiles[forestCoord].DefenseBonus == 1, "Forest grants +1 def");
        eSword.Pos = forestCoord;
        pSword.Pos = SiegeGameEngine.OffsetToAxial(3, 1); // adjacent to (4,1)
        var c2 = engine.TryAttack(pSword.Id, eSword.Id);
        AssertTrue(c2 != null && c2.DamageToDefender == 3, "Atk 4 - Forest Def 1 == 3");
        AssertTrue(c2.CounterDamage == 3, "Enemy counter (4-1) - Plains 0 == 3");

        // 7. Capturing citadel triggers Victory when total==1
        engine.LoadStage(0);
        var cav = engine.Units[1];
        var citCoord = SiegeGameEngine.OffsetToAxial(6, 2);
        var guard = engine.GetUnitAt(citCoord);
        if (guard != null) guard.Hp = 0; // clear garrison for capture move test
        cav.Pos = SiegeGameEngine.OffsetToAxial(5, 2);
        var blocker = engine.GetUnitAt(cav.Pos);
        if (blocker != null && blocker.Id != cav.Id) blocker.Hp = 0;
        bool movedCap = engine.TryMoveUnit(cav.Id, citCoord, out bool didCapture);
        AssertTrue(movedCap && didCapture, "Move onto Citadel captures it");
        AssertTrue(engine.Outcome == GameOutcome.Victory, "Stage 1 Victory on single citadel capture");
        AssertTrue(engine.ComputeScore() > 0, "Positive victory score");

        // 8. Eliminating all enemies triggers Victory
        engine.LoadStage(1);
        foreach (var u in engine.Units)
        {
            if (u.Faction == Faction.Enemy && u.Id != engine.Units[4].Id) u.Hp = 0;
        }
        var lastEnemy = engine.Units[4];
        lastEnemy.Hp = 1;
        var killer = engine.Units[0];
        killer.Pos = SiegeGameEngine.OffsetToAxial(4, 1);
        lastEnemy.Pos = SiegeGameEngine.OffsetToAxial(5, 1);
        var c3 = engine.TryAttack(killer.Id, lastEnemy.Id);
        AssertTrue(c3 != null && c3.DefenderDefeated && engine.Outcome == GameOutcome.Victory, "Victory on enemy wipe");

        // 9. Turn limit exceeded triggers Defeat
        engine.LoadStage(0);
        for (int t = 0; t < engine.MaxTurns; t++)
        {
            if (engine.Outcome != GameOutcome.Ongoing) break;
            engine.EndPlayerTurn();
        }
        AssertTrue(engine.Outcome == GameOutcome.Defeat, "Defeat after exceeding max turns or losing all units");

        // 10. AI acts deterministically on EndPlayerTurn
        engine.LoadStage(0);
        int turnBefore = engine.CurrentTurn;
        engine.EndPlayerTurn();
        AssertTrue(engine.CurrentTurn == turnBefore + 1, "Turn increments after EndPlayerTurn");

        // 11. ResetStage restores initial state
        engine.ResetStage();
        AssertTrue(engine.CurrentTurn == 1 && engine.Outcome == GameOutcome.Ongoing, "ResetStage restores turn 1");

        // 12. FullGameUrl contains utm attribution
        AssertTrue(SiegeGameEngine.FullGameUrl.Contains("utm_source=itch_io") && SiegeGameEngine.FullGameUrl.Contains("/shop/hexciv"), "FullGameUrl valid");

        // 13. Stage 4 (Iron Pass) loads with 35 tiles, 2 citadels, 5 player & 6 enemy units on valid unique passable hexes
        AssertTrue(SiegeGameEngine.StageCount == 5, "StageCount == 5");
        engine.LoadStage(3);
        AssertTrue(engine.StageName == "Iron Pass", "Stage 4 name == Iron Pass");
        AssertTrue(engine.Tiles.Count == 35, "Stage 4 tile count == 35");
        var citProg = engine.GetCitadelProgress();
        AssertTrue(citProg.total == 2 && citProg.captured == 0, "Stage 4 has 2 uncaptured citadels");
        AssertTrue(engine.CountAlive(Faction.Player) == 5, "Stage 4 player units == 5");
        AssertTrue(engine.CountAlive(Faction.Enemy) == 6, "Stage 4 enemy units == 6");
        var seenCoords = new System.Collections.Generic.HashSet<HexCoord>();
        foreach (var u in engine.Units)
        {
            AssertTrue(engine.Tiles.TryGetValue(u.Pos, out var ut) && ut.IsPassable, "Stage 4 unit on passable tile");
            AssertTrue(seenCoords.Add(u.Pos), "Stage 4 unit coordinates are unique");
        }

        // 14. PreviewCombat accurately predicts melee damage/counter without mutating state and matches TryAttack
        engine.LoadStage(0);
        var prevSword = engine.Units[0];
        var prevEnemy = engine.Units[3];
        var forestHex = SiegeGameEngine.OffsetToAxial(4, 1);
        prevEnemy.Pos = forestHex;
        prevSword.Pos = SiegeGameEngine.OffsetToAxial(3, 1);
        int swordHpBefore = prevSword.Hp;
        int enemyHpBefore = prevEnemy.Hp;
        var preview = engine.PreviewCombat(prevSword.Id, prevEnemy.Id);
        AssertTrue(preview != null && preview.DamageToDefender == 3 && preview.CounterDamage == 3, "PreviewCombat melee matches forest bonus");
        AssertTrue(!preview.DefenderDefeated && !preview.AttackerDefeated, "PreviewCombat KO flags accurate");
        AssertTrue(prevSword.Hp == swordHpBefore && prevEnemy.Hp == enemyHpBefore && !prevSword.HasActed, "PreviewCombat does not mutate state");
        var actual = engine.TryAttack(prevSword.Id, prevEnemy.Id);
        AssertTrue(actual != null && actual.DamageToDefender == preview.DamageToDefender && actual.CounterDamage == preview.CounterDamage, "TryAttack matches PreviewCombat");

        // 15. PreviewCombat predicts 0 counter damage for range-2 Archer without mutating state
        engine.LoadStage(0);
        var prevArcher = engine.Units[2];
        var targetEnemy = engine.Units[3];
        prevArcher.Pos = new HexCoord(targetEnemy.Pos.Q - 2, targetEnemy.Pos.R);
        int tHpBefore = targetEnemy.Hp;
        var archPrev = engine.PreviewCombat(prevArcher.Id, targetEnemy.Id);
        AssertTrue(archPrev != null && archPrev.DamageToDefender == 3 && archPrev.CounterDamage == 0, "PreviewCombat range-2 predicts 0 counter");
        AssertTrue(targetEnemy.Hp == tHpBefore && !prevArcher.HasActed, "Range-2 PreviewCombat leaves state unchanged");

        // 16. Stage 5 (Sun Bastion) loads with 35 tiles, 2 citadels, 5 player & 6 enemy units on unique passable hexes
        engine.LoadStage(4);
        AssertTrue(engine.StageName == "Sun Bastion", "Stage 5 name == Sun Bastion");
        AssertTrue(engine.Tiles.Count == 35, "Stage 5 tile count == 35");
        var s5Cit = engine.GetCitadelProgress();
        AssertTrue(s5Cit.total == 2 && s5Cit.captured == 0, "Stage 5 has 2 uncaptured citadels");
        AssertTrue(engine.CountAlive(Faction.Player) == 5, "Stage 5 player units == 5");
        AssertTrue(engine.CountAlive(Faction.Enemy) == 6, "Stage 5 enemy units == 6");
        var s5Coords = new System.Collections.Generic.HashSet<HexCoord>();
        foreach (var u in engine.Units)
        {
            AssertTrue(engine.Tiles.TryGetValue(u.Pos, out var ut5) && ut5.IsPassable, "Stage 5 unit on passable tile");
            AssertTrue(s5Coords.Add(u.Pos), "Stage 5 unit coordinates are unique");
        }

        // 17. UndoLastMove restores non-combat move position & HasMoved flag and clears CanUndoMove
        engine.LoadStage(0);
        var uMove = engine.Units[0];
        var origPos = uMove.Pos;
        var uReach = engine.GetReachableTiles(uMove.Id);
        AssertTrue(uReach.Count > 0, "Undo test has reachable hex");
        var uDest = uReach[0];
        AssertTrue(!engine.CanUndoMove, "Cannot undo before moving");
        AssertTrue(engine.TryMoveUnit(uMove.Id, uDest, out bool uCap) && !uCap, "Move succeeds for undo test");
        AssertTrue(engine.CanUndoMove && uMove.HasMoved && uMove.Pos == uDest, "CanUndoMove true after non-capture move");
        AssertTrue(engine.UndoLastMove(), "UndoLastMove succeeds");
        AssertTrue(!engine.CanUndoMove && !uMove.HasMoved && uMove.Pos == origPos, "Unit restored to origin");

        // 18. TryAttack, Citadel capture, and EndPlayerTurn clear CanUndoMove
        engine.LoadStage(0);
        var uAtk = engine.Units[0];
        var uAtkDest = engine.GetReachableTiles(uAtk.Id)[0];
        AssertTrue(engine.TryMoveUnit(uAtk.Id, uAtkDest, out _) && engine.CanUndoMove, "CanUndoMove true before EndPlayerTurn");
        engine.EndPlayerTurn();
        AssertTrue(!engine.CanUndoMove, "EndPlayerTurn clears CanUndoMove");

        engine.LoadStage(0);
        var uCapUnit = engine.Units[1];
        var citHex = SiegeGameEngine.OffsetToAxial(6, 2);
        var gUnit = engine.GetUnitAt(citHex);
        if (gUnit != null) gUnit.Hp = 0;
        uCapUnit.Pos = SiegeGameEngine.OffsetToAxial(5, 2);
        var bUnit = engine.GetUnitAt(uCapUnit.Pos);
        if (bUnit != null && bUnit.Id != uCapUnit.Id) bUnit.Hp = 0;
        AssertTrue(engine.TryMoveUnit(uCapUnit.Id, citHex, out bool didCapUndo) && didCapUndo && !engine.CanUndoMove, "Citadel capture clears CanUndoMove");

        engine.LoadStage(0);
        var aMove = engine.Units[0];
        var aDest = engine.GetReachableTiles(aMove.Id)[0];
        AssertTrue(engine.TryMoveUnit(aMove.Id, aDest, out _) && engine.CanUndoMove, "CanUndoMove true before TryAttack");
        var eNear = engine.Units[3];
        eNear.Pos = new HexCoord(aMove.Pos.Q + 1, aMove.Pos.R);
        AssertTrue(engine.TryAttack(aMove.Id, eNear.Id) != null && !engine.CanUndoMove, "TryAttack clears CanUndoMove");

        // 19. Stage 5 (Sun Bastion) reload restores initial unit position, turn, and clears undo state
        engine.LoadStage(4);
        var s5Unit = engine.Units[0];
        var s5Origin = s5Unit.Pos;
        var s5Reach = engine.GetReachableTiles(s5Unit.Id);
        AssertTrue(s5Reach.Count > 0 && engine.TryMoveUnit(s5Unit.Id, s5Reach[0], out _), "Stage 5 unit moves for reset test");
        AssertTrue(engine.CanUndoMove, "Stage 5 CanUndoMove true after move");
        engine.LoadStage(4);
        AssertTrue(!engine.CanUndoMove && engine.CurrentTurn == 1 && engine.Units[0].Pos == s5Origin && !engine.Units[0].HasMoved, "Stage 5 reload restores initial state");

        // 20. Double UndoLastMove returns false on second call without mutating restored state
        engine.LoadStage(0);
        var dblUnit = engine.Units[0];
        var dblOrigin = dblUnit.Pos;
        var dblDest = engine.GetReachableTiles(dblUnit.Id)[0];
        AssertTrue(engine.TryMoveUnit(dblUnit.Id, dblDest, out _), "Move succeeds for double-undo test");
        AssertTrue(engine.UndoLastMove(), "First UndoLastMove succeeds");
        AssertTrue(!engine.UndoLastMove() && dblUnit.Pos == dblOrigin && !dblUnit.HasMoved, "Second UndoLastMove returns false cleanly");
    }
}
