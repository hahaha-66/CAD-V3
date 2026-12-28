[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "Missing .NET 2.0 csc.exe: $csc"
}

$tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ("PureCS_InfraBh_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

$testSource = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Contracts;
using PureCS.Core.Bh;
using PureCS.Infra.Storage;

internal static class InfraBhTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        else
        {
            _failed++;
            Console.WriteLine("FAIL " + name);
        }
    }

    private static void CheckClose(double expected, double actual, double tolerance, string name)
    {
        bool ok = Math.Abs(expected - actual) <= tolerance;
        Check(
            ok,
            name + " expected=" + expected.ToString("R", CultureInfo.InvariantCulture) +
            " actual=" + actual.ToString("R", CultureInfo.InvariantCulture));
    }

    private static BhOpenRow Row(
        string handle,
        string entityType,
        double startX,
        double startY,
        double endX,
        double endY)
    {
        BhOpenRow row = new BhOpenRow();
        row.Handle = handle;
        row.EntityType = entityType;
        row.Start = new BhPoint(startX, startY);
        row.End = new BhPoint(endX, endY);
        row.HasLength = false;
        return row;
    }

    private static bool BytesEqual(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length)
        {
            return false;
        }
        for (int index = 0; index < left.Length; index++)
        {
            if (left[index] != right[index])
            {
                return false;
            }
        }
        return true;
    }

    private static void TestMiniJson()
    {
        Dictionary<string, object> payload = new Dictionary<string, object>();
        payload["\u4e2d\u6587\u952e"] = "\u5149\u4e00\u7f8e\u5b9a\u5236\u7ebf\u578b\u706f";
        payload["flag"] = true;
        payload["none"] = null;
        payload["count"] = 42L;
        payload["big"] = 9007199254740993L;
        payload["pi"] = 3.14159265358979;

        List<object> list = new List<object>();
        list.Add(1L);
        list.Add("\u4e8c");
        list.Add(false);
        list.Add(null);
        list.Add(2.5);
        payload["list"] = list;

        Dictionary<string, object> nested = new Dictionary<string, object>();
        nested["k"] = "\u503c";
        payload["nested"] = nested;

        string json = MiniJson.Serialize(payload, false, true, 2);
        Check(json.IndexOf("\u5149\u4e00\u7f8e") >= 0, "json utf8 raw chinese preserved");
        Check(json.IndexOf("\\u5149", StringComparison.Ordinal) < 0, "json ensure_ascii=false does not escape chinese");

        Dictionary<string, object> back = MiniJson.Parse(json) as Dictionary<string, object>;
        Check(back != null, "json object parses as dictionary");
        Check((string)back["\u4e2d\u6587\u952e"] == "\u5149\u4e00\u7f8e\u5b9a\u5236\u7ebf\u578b\u706f", "json chinese roundtrip");
        Check(back["flag"] is bool && (bool)back["flag"], "json bool roundtrip");
        Check(back.ContainsKey("none") && back["none"] == null, "json null roundtrip");
        Check(back["count"] is long && (long)back["count"] == 42L, "json int parses as long");
        Check(back["big"] is long && (long)back["big"] == 9007199254740993L, "json 64-bit long precise");
        Check(back["pi"] is double && Math.Abs((double)back["pi"] - 3.14159265358979) < 1e-15, "json double precise");
        List<object> backList = back["list"] as List<object>;
        Check(backList != null && backList.Count == 5, "json list roundtrip count");
        Check(backList[0] is long && (long)backList[0] == 1L, "json list int element");
        Check((string)backList[1] == "\u4e8c", "json list string element");
        Check(backList[2] is bool && !(bool)backList[2], "json list bool element");
        Check(backList[3] == null, "json list null element");
        Check(backList[4] is double && (double)backList[4] == 2.5, "json list double element");
        Dictionary<string, object> backNested = back["nested"] as Dictionary<string, object>;
        Check(backNested != null && (string)backNested["k"] == "\u503c", "json nested object roundtrip");

        string ascii = MiniJson.Serialize(payload, true, true, -1);
        bool allAscii = true;
        for (int index = 0; index < ascii.Length; index++)
        {
            if (ascii[index] > 0x7F)
            {
                allAscii = false;
                break;
            }
        }
        Check(allAscii, "json ensure_ascii=true produces pure ascii");
        Check(ascii.IndexOf("\\u5149", StringComparison.Ordinal) >= 0, "json ensure_ascii=true escapes chinese");
        Dictionary<string, object> asciiBack = MiniJson.Parse(ascii) as Dictionary<string, object>;
        Check(asciiBack != null && (string)asciiBack["\u4e2d\u6587\u952e"] == "\u5149\u4e00\u7f8e\u5b9a\u5236\u7ebf\u578b\u706f", "json escaped chinese parses back");

        byte[] body = new UTF8Encoding(false).GetBytes("{\"\u4e2d\u6587\":\"\u503c\"}");
        byte[] withBom = new byte[body.Length + 3];
        withBom[0] = 0xEF;
        withBom[1] = 0xBB;
        withBom[2] = 0xBF;
        Array.Copy(body, 0, withBom, 3, body.Length);
        Dictionary<string, object> bom = MiniJson.Parse(withBom) as Dictionary<string, object>;
        Check(bom != null && (string)bom["\u4e2d\u6587"] == "\u503c", "json utf8 bom tolerated");

        bool threw = false;
        try
        {
            MiniJson.Parse("{\"a\": }");
        }
        catch (FormatException)
        {
            threw = true;
        }
        Check(threw, "invalid json throws FormatException");

        bool threwTrailing = false;
        try
        {
            MiniJson.Parse("{\"a\":1} trailing");
        }
        catch (FormatException)
        {
            threwTrailing = true;
        }
        Check(threwTrailing, "trailing json content throws FormatException");
    }

    private static void TestGoldenJson(string root)
    {
        string goldenPath = Path.Combine(
            root,
            "tests\\golden\\v2_baseline\\\u5149\u4e00\u7f8e26-11-15\u8ba2\u5355-\u5b9a\u5236\u7ebf\u578b\u706f\\bh_before_dims.json");
        Check(File.Exists(goldenPath), "v2 golden bh_before_dims.json exists");
        if (!File.Exists(goldenPath))
        {
            return;
        }

        Dictionary<string, object> golden = AtomicJson.ReadJsonDict(goldenPath);
        Check((string)golden["schema"] == "v2_golden_bh_dims_v1", "golden schema matches");
        Check(golden["dimension_count"] is long && (long)golden["dimension_count"] == 6L, "golden dimension_count=6");
        List<object> dims = golden["dimensions"] as List<object>;
        Check(dims != null && dims.Count == 6, "golden dimensions list count=6");
        if (dims != null && dims.Count == 6)
        {
            Dictionary<string, object> first = dims[0] as Dictionary<string, object>;
            Check(first != null && (string)first["handle"] == "EDA", "golden first dimension handle=EDA");
            Check(first != null && first["measurement"] is double && (double)first["measurement"] == 200.0, "golden first measurement=200.0");
            Check(first != null && (string)first["object_name"] == "AcDbRotatedDimension", "golden first object_name");
        }

        string firstJson = MiniJson.Serialize(golden, false, true, 2);
        Dictionary<string, object> again = MiniJson.Parse(firstJson) as Dictionary<string, object>;
        Check(again != null, "golden json reparses");
        string secondJson = MiniJson.Serialize(again, false, true, 2);
        Check(
            string.Equals(firstJson, secondJson, StringComparison.Ordinal),
            "golden json serialization is lossless and idempotent");
    }

    private static void TestAtomicJson()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "PureCS_AtomicJson_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string settingsPath = Path.Combine(dir, "settings.json");
        string backupPath = settingsPath + ".bak";
        try
        {
            Dictionary<string, object> data1 = new Dictionary<string, object>();
            data1["schema_version"] = 1L;
            data1["clean_impurity_hotkey"] = "alt+0";
            data1["value"] = 12.5;
            data1["layer"] = Defaults.INSET_DEFAULT_LAYER;
            data1["\u4e2d\u6587"] = "\u4fdd\u7559";

            Exception saveError;
            bool saved = AtomicJson.SaveJsonWithBackup(settingsPath, data1, null, out saveError);
            Check(saved && saveError == null, "atomic save initial ok");
            Check(File.Exists(settingsPath), "atomic main file created");
            Check(!File.Exists(backupPath), "atomic no initial backup");
            Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "atomic no temp files after save");

            List<string> warnings = new List<string>();
            Dictionary<string, object> migrated = AtomicJson.LoadJsonWithBackup(
                settingsPath,
                null,
                warnings,
                true,
                true);
            Check(migrated != null && warnings.Count == 0, "atomic load clean file ok");
            Check(migrated["schema_version"] is long && (long)migrated["schema_version"] == 2L, "migration schema_version 1 -> 2");
            Check((string)migrated["clean_impurity_hotkey"] == "Alt+Q", "migration legacy hotkey alt+0 -> Alt+Q");
            Check((string)migrated["layer"] == Defaults.INSET_DEFAULT_LAYER, "migration preserves layer");
            Check(migrated["value"] is double && (double)migrated["value"] == 12.5, "migration preserves value");
            Check((string)migrated["\u4e2d\u6587"] == "\u4fdd\u7559", "migration preserves chinese");

            Dictionary<string, object> data2 = new Dictionary<string, object>(migrated);
            data2["value"] = 99.0;
            Exception saveError2;
            bool saved2 = AtomicJson.SaveJsonWithBackup(settingsPath, data2, null, out saveError2);
            Check(saved2 && saveError2 == null, "atomic second save ok");
            Check(File.Exists(backupPath), "atomic backup created on overwrite");
            Dictionary<string, object> backupLoaded = AtomicJson.ReadJsonDict(backupPath);
            Check(backupLoaded["value"] is double && (double)backupLoaded["value"] == 12.5, "atomic backup holds prior version");

            File.WriteAllText(settingsPath, "{broken", new UTF8Encoding(false));
            List<string> recoveryWarnings = new List<string>();
            Dictionary<string, object> recovered = AtomicJson.LoadJsonWithBackup(
                settingsPath,
                null,
                recoveryWarnings,
                true,
                true);
            Check(recovered != null, "atomic recovers from corrupted main");
            Check(recovered["value"] is double && (double)recovered["value"] == 12.5, "atomic recovered value from backup");
            Check(recovered["schema_version"] is long && (long)recovered["schema_version"] == 2L, "atomic recovered payload is migrated");
            Check((string)recovered["clean_impurity_hotkey"] == "Alt+Q", "atomic recovered hotkey migrated");
            Check(recoveryWarnings.Count >= 2, "atomic recovery reports warnings");
            Dictionary<string, object> healed = AtomicJson.ReadJsonDict(settingsPath);
            Check(healed["value"] is double && (double)healed["value"] == 12.5, "atomic main self-healed from backup");

            byte[] backupBefore = File.ReadAllBytes(backupPath);
            File.WriteAllText(settingsPath, "{broken-again", new UTF8Encoding(false));
            Dictionary<string, object> data3 = new Dictionary<string, object>();
            data3["value"] = 777.0;
            AtomicJson.WriteJsonAtomically(
                settingsPath,
                data3,
                backupPath,
                1,
                true,
                false,
                6,
                0.05);
            byte[] backupAfter = File.ReadAllBytes(backupPath);
            Check(BytesEqual(backupBefore, backupAfter), "invalid main does not overwrite valid backup");
            Dictionary<string, object> newMain = AtomicJson.ReadJsonDict(settingsPath);
            Check(newMain["value"] is double && (double)newMain["value"] == 777.0, "new main written after invalid main");
            Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "atomic no temp files after recovery");

            Dictionary<string, object> boolPayload = new Dictionary<string, object>();
            boolPayload["schema_version"] = true;
            boolPayload["clean_impurity_hotkey"] = " ALT+0 ";
            Dictionary<string, object> boolMigrated = AtomicJson.MigrateGuiSettingsPayload(boolPayload);
            Check(boolMigrated["schema_version"] is long && (long)boolMigrated["schema_version"] == 2L, "migration treats bool schema_version as invalid");
            Check((string)boolMigrated["clean_impurity_hotkey"] == "Alt+Q", "migration trims/cases legacy hotkey");

            Dictionary<string, object> intPayload = new Dictionary<string, object>();
            intPayload["schema_version"] = 1;
            Dictionary<string, object> intMigrated = AtomicJson.MigrateGuiSettingsPayload(intPayload);
            Check(intMigrated["schema_version"] is long && (long)intMigrated["schema_version"] == 2L, "migration accepts non-long integer schema_version");
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    private static void TestBhFilter()
    {
        Check(BhFilter.JOIN_TOL == 8.0, "bh join tol == 8.0");
        double[] fuzz = BhFilter.FuzzPasses;
        Check(
            fuzz.Length == 4 &&
            fuzz[0] == 0.05 &&
            fuzz[1] == 0.5 &&
            fuzz[2] == 2.0 &&
            fuzz[3] == 8.0,
            "bh fuzz passes == [0.05, 0.5, 2.0, 8.0]");

        List<BhOpenRow> p1Rows = new List<BhOpenRow>();
        BhOpenRow p1 = Row("P1", "LWPOLYLINE", 0.0, 0.0, 0.5, 0.0);
        p1.HasLength = true;
        p1.Length = 50.0;
        p1Rows.Add(p1);
        BhFilterResult p1Result = BhFilter.FilterJoinCandidates(p1Rows, 2.0, null);
        Check(
            p1Result.SelfClose.Count == 1 &&
            p1Result.SelfClose[0] == "P1" &&
            p1Result.JoinHandles.Count == 0,
            "bh P1 short-poly self-close");

        List<BhOpenRow> zeroRows = new List<BhOpenRow>();
        BhOpenRow loop0 = Row("LOOP0", "LWPOLYLINE", 100.0, 500.0, 100.0, 500.0);
        loop0.HasLength = true;
        loop0.Length = 1020.0;
        zeroRows.Add(loop0);
        zeroRows.Add(Row("NEAR_LINE", "LINE", 103.0, 500.0, 103.0, 600.0));
        BhOpenRow gapLoop = Row("GAP_LOOP", "LWPOLYLINE", 0.0, 0.0, 4.0, 0.0);
        gapLoop.HasLength = true;
        gapLoop.Length = 400.0;
        zeroRows.Add(gapLoop);
        zeroRows.Add(Row("BRIDGE_ARC", "ARC", 0.0, 0.0, 4.0, 0.0));
        BhOpenRow tinySeg = Row("TINY_SEG", "LWPOLYLINE", 200.0, 0.0, 200.03, 0.0);
        tinySeg.HasLength = true;
        tinySeg.Length = 0.03;
        zeroRows.Add(tinySeg);
        zeroRows.Add(Row("TINY_NBR", "LINE", 200.03, 0.0, 250.0, 0.0));
        BhFilterResult zero = BhFilter.FilterJoinCandidates(zeroRows, 8.0, null);
        Check(zero.SelfClose.Contains("LOOP0"), "bh zero-gap LOOP0 self-closes");
        Check(!zero.JoinHandles.Contains("LOOP0"), "bh zero-gap LOOP0 not cross-welded");
        Check(!zero.JoinHandles.Contains("NEAR_LINE"), "bh zero-gap NEAR_LINE not joined");
        Check(zero.JoinHandles.Contains("GAP_LOOP"), "bh zero-gap GAP_LOOP joins");
        Check(zero.JoinHandles.Contains("BRIDGE_ARC"), "bh zero-gap BRIDGE_ARC joins");
        Check(!zero.SelfClose.Contains("TINY_SEG"), "bh zero-gap TINY_SEG not self-closed");
        Check(zero.JoinHandles.Contains("TINY_SEG"), "bh zero-gap TINY_SEG joins");
        Check(zero.IsolatedCount == 1, "bh zero-gap isolated == 1");

        List<BhOpenRow> neighborRows = new List<BhOpenRow>();
        neighborRows.Add(Row("P1", "LWPOLYLINE", 0.0, 0.0, 3.0, 4.0));
        neighborRows.Add(Row("L1", "LINE", 100.0, 0.0, 200.0, 0.0));
        neighborRows.Add(Row("L2", "LINE", 206.0, 0.0, 206.0, 50.0));
        neighborRows.Add(Row("L3", "LINE", 500.0, 500.0, 600.0, 500.0));
        BhFilterResult neighbor = BhFilter.FilterJoinCandidates(neighborRows);
        Check(
            neighbor.SelfClose.Count == 1 && neighbor.SelfClose[0] == "P1",
            "bh neighbor self_close == [P1]");
        Check(
            neighbor.JoinHandles.Count == 2 &&
            neighbor.JoinHandles[0] == "L1" &&
            neighbor.JoinHandles[1] == "L2",
            "bh neighbor join_handles == [L1, L2]");
        Check(neighbor.IsolatedCount == 1, "bh neighbor isolated == 1");

        string scanText =
            "O|SHORT|LWPOLYLINE|0,0|5,0|5.0\n" +
            "O|L1|LINE|5,0|5,50\n" +
            "O|LOOP|LWPOLYLINE|100,0|104,0|196.0\n" +
            "S|SP1|300,0|300,50\n" +
            "O|L2|LINE|300,50|350,50\n" +
            "STAT|2|0|5|0\n";
        BhScanResult scan = BhFilter.ParseScanOutput(scanText);
        Check(scan.Warnings.Count == 0, "bh scan parse no warnings");
        Check(scan.Stat.Total == 2 && scan.Stat.Closed == 0 && scan.Stat.Open == 5 && scan.Stat.SkipLock == 0, "bh scan STAT parsed");
        Check(scan.SplineHandles.Count == 1 && scan.SplineHandles[0] == "SP1", "bh scan spline handle parsed");
        Check(scan.Stat.SplineEndpoints.Count == 2, "bh scan spline endpoints parsed");
        Check(scan.OpenRows[0].HasLength && scan.OpenRows[0].Length == 5.0, "bh scan optional length parsed");
        Check(!scan.OpenRows[1].HasLength, "bh scan absent length leaves HasLength false");
        BhFilterResult scanFilter = BhFilter.FilterJoinCandidates(
            scan.OpenRows,
            BhFilter.JOIN_TOL,
            scan.Stat.SplineEndpoints);
        Check(
            scanFilter.SelfClose.Count == 1 && scanFilter.SelfClose[0] == "LOOP",
            "bh scan self_close == [LOOP]");
        Check(
            scanFilter.JoinHandles.Contains("SHORT") &&
            scanFilter.JoinHandles.Contains("L1") &&
            scanFilter.JoinHandles.Contains("L2"),
            "bh scan SHORT/L1/L2 join with spline endpoint");
        Check(scanFilter.IsolatedCount == 0, "bh scan isolated == 0");

        List<BhColorPair> targets = new List<BhColorPair>();
        targets.Add(new BhColorPair(1, 0));
        Check(BhFilter.MatchesTargetColor(targets, 1, 0), "bh target aci matches");
        Check(!BhFilter.MatchesTargetColor(targets, 2, 0), "bh target aci mismatch");
        targets.Clear();
        targets.Add(new BhColorPair(0, 0xFF0000));
        Check(BhFilter.MatchesTargetColor(targets, 7, 0xFF0000), "bh target truecolor matches");
        Check(!BhFilter.MatchesTargetColor(targets, 7, 0x00FF00), "bh target truecolor mismatch");

        BhPickResult pick = BhFilter.ParsePickResult(
            "READY\nCOLOR|1|0\nCOLOR|1|0\nCOLOR|2|255\nRGN|a1\nRGN|A1\nRGN|b2\nEND\n");
        Check(pick.Colors.Count == 2, "bh pick colors deduplicated");
        Check(pick.RegionHandles.Count == 2 && pick.RegionHandles[0] == "A1" && pick.RegionHandles[1] == "B2", "bh pick region handles normalized/deduplicated");
    }

    public static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : Environment.CurrentDirectory;
        TestMiniJson();
        TestGoldenJson(root);
        TestAtomicJson();
        TestBhFilter();
        Console.WriteLine("INFRA_BH_TESTS passed=" + _passed + " failed=" + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
'@

$testFile = Join-Path $tmpDir "InfraBhTests.cs"
$testExe = Join-Path $tmpDir "InfraBhTests.exe"
[System.IO.File]::WriteAllText($testFile, $testSource, [System.Text.Encoding]::UTF8)

$sources = @(
    (Join-Path $root "src\Contracts\Defaults.cs"),
    (Join-Path $root "src\Infra\Storage\MiniJson.cs"),
    (Join-Path $root "src\Infra\Storage\AtomicJson.cs"),
    (Join-Path $root "src\Core\Bh\BhFilter.cs"),
    $testFile
)

try {
    $compileArgs = @(
        "/nologo",
        "/target:exe",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/optimize+",
        "/codepage:65001",
        "/r:System.dll",
        "/out:$testExe"
    )
    $compileArgs += $sources
    & $csc @compileArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Test compile failed (exit $LASTEXITCODE)"
    }

    & $testExe $root
    $testExit = $LASTEXITCODE
    if ($testExit -ne 0) {
        throw "Infra/BH tests failed (exit $testExit)"
    }
    Write-Host "INFRA_BH_TESTS=OK"
    exit 0
}
finally {
    if (Test-Path -LiteralPath $tmpDir) {
        Remove-Item -LiteralPath $tmpDir -Recurse -Force
    }
}
