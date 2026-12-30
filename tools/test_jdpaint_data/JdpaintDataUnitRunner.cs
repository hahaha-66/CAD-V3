using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PureCS.Infra.Storage;
using PureCS.Jdpaint;

namespace PureCS.Tests.JdpaintDataUnit
{
    internal static class JdpaintDataUnitRunner
    {
        private static int _passed;
        private static int _failed;
        private static readonly Encoding Gbk = Encoding.GetEncoding(936);

        private delegate void ActionDelegate();

        private static int Main()
        {
            string fixtureDir = Path.Combine(
                Path.GetTempPath(),
                "purecs_jdpaint_data_unit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixtureDir);
            try
            {
                Run("ParametersFormatChoicesNumbersBooleans", delegate { TestParametersBasics(); });
                Run("ParametersNamesAndSchemeRoundtrip", delegate { TestParametersNamesAndScheme(); });
                Run("ToolLibraryGoodAndLookup", delegate { TestToolLibraryGoodAndLookup(fixtureDir); });
                Run("ToolLibraryCorruptFixtures", delegate { TestToolLibraryCorruptFixtures(fixtureDir); });
                Run("ToolLibrarySettingsPersistence", delegate { TestToolLibrarySettingsPersistence(fixtureDir); });
                Run("SchemeStoreCrudAndBackupRecovery", delegate { TestSchemeStoreCrudAndRecovery(fixtureDir); });
                Run("SchemeStoreMixedPreserveAndExactTool", delegate { TestSchemeStoreMixedAndExactTool(fixtureDir); });
                Run("MethodLibraryGoodAndChoices", delegate { TestMethodLibraryGoodAndChoices(fixtureDir); });
                Run("MethodLibraryCorruptAndEdgeCases", delegate { TestMethodLibraryCorruptAndEdgeCases(fixtureDir); });
                Run("MethodLibraryDetailsAndHeuristics", delegate { TestMethodLibraryDetailsAndHeuristics(fixtureDir); });
                Run("MethodLibraryCalibrationCache", delegate { TestMethodLibraryCalibrationCache(fixtureDir); });
                Run("MethodLibraryVirtualStorePriority", delegate { TestMethodLibraryVirtualStorePriority(fixtureDir); });
                Run("PathDiscoveryCommandLineExtraction", delegate { TestPathDiscoveryCommandLineExtraction(); });
                Run("PathDiscoveryLnkBinaryParser", delegate { TestPathDiscoveryLnkBinaryParser(); });
                Run("PathDiscoveryCustomNestedShallowScan", delegate { TestPathDiscoveryCustomNestedShallowScan(fixtureDir); });
                Run("PathDiscoveryRunningExeAndVirtualStore", delegate { TestPathDiscoveryRunningExeAndVirtualStore(fixtureDir); });
                Run("PathDiscoveryFollowDecisionStateMachine", delegate { TestPathDiscoveryFollowDecisionStateMachine(); });
                Run("PathDiscoveryRegistryAndShortcutHooks", delegate { TestPathDiscoveryRegistryAndShortcutHooks(fixtureDir); });
                Run("MethodLibraryIgnoreSavedMth", delegate { TestMethodLibraryIgnoreSavedMth(fixtureDir); });
                Run("PathDiscoveryGbkTrailPipeAndMalformedLnk", delegate { TestPathDiscoveryGbkTrailPipeAndMalformedLnk(); });
                Run("PathDiscoveryNonSystemDriveFirst", delegate { TestPathDiscoveryNonSystemDriveFirst(); });
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
                ToolLibraryReader.SavedMthPathOverride = null;
                ToolLibraryReader.SavedToolLibraryPathOverride = null;
                MethodLibrary.ExpandVarsOverride = null;
                ResetPathDiscoveryProviders();
                MethodLibrary.ClearMthCache();
                try
                {
                    if (Directory.Exists(fixtureDir))
                    {
                        Directory.Delete(fixtureDir, true);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("CLEANUP_WARN: " + ex.Message);
                }
            }

            Console.WriteLine("SUMMARY: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, ActionDelegate test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond)
            {
                throw new InvalidOperationException(msg);
            }
        }

        private static void AssertEqual(object expected, object actual, string msg)
        {
            if (!object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    msg + " (expected=" + (expected ?? "<null>") + ", actual=" + (actual ?? "<null>") + ")");
            }
        }

        private static void AssertThrows(ActionDelegate fn, string msg)
        {
            bool threw = false;
            try
            {
                fn();
            }
            catch (Exception)
            {
                threw = true;
            }
            if (!threw)
            {
                throw new InvalidOperationException("Expected exception: " + msg);
            }
        }

        private sealed class SynthTool
        {
            public string Name;
            public Dictionary<string, double> Values;
            public SynthTool(string name, Dictionary<string, double> values)
            {
                Name = name;
                Values = values ?? new Dictionary<string, double>(StringComparer.Ordinal);
            }
        }

        private sealed class SynthToolGroup
        {
            public string Name;
            public string Description;
            public SynthTool[] Tools;
            public SynthToolGroup(string name, string desc, SynthTool[] tools)
            {
                Name = name;
                Description = desc;
                Tools = tools ?? new SynthTool[0];
            }
        }

        private static void WriteBytes(string path, byte[] data)
        {
            File.WriteAllBytes(path, data);
        }

        private static void WriteInt32LE(byte[] buf, int off, int val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Array.Copy(b, 0, buf, off, 4);
        }

        private static void WriteDoubleLE(byte[] buf, int off, double val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Array.Copy(b, 0, buf, off, 8);
        }

        private static void WriteGbk(byte[] buf, int off, string text, int maxBytes)
        {
            byte[] raw = Gbk.GetBytes(text);
            int n = Math.Min(raw.Length, maxBytes);
            Array.Copy(raw, 0, buf, off, n);
        }

        private static byte[] BuildToolLib(SynthToolGroup[] groups)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] header = new byte[ToolLibraryReader.FIRST_GROUP_OFFSET];
                Array.Copy(ToolLibraryReader.MAGIC, 0, header, 0, ToolLibraryReader.MAGIC.Length);
                WriteInt32LE(header, ToolLibraryReader.GROUP_COUNT_OFFSET, groups.Length);
                ms.Write(header, 0, header.Length);

                for (int g = 0; g < groups.Length; g++)
                {
                    SynthToolGroup grp = groups[g];
                    if (grp.Tools.Length == 0)
                    {
                        byte[] ghdr = new byte[0x240 - ToolLibraryReader.TOOL_RECORD_SIZE];
                        WriteGbk(ghdr, 0, grp.Name, ToolLibraryReader.GROUP_NAME_LIMIT - 1);
                        WriteGbk(ghdr, ToolLibraryReader.GROUP_DESCRIPTION_OFFSET, grp.Description, ToolLibraryReader.GROUP_DESCRIPTION_LIMIT - 1);
                        WriteInt32LE(ghdr, ToolLibraryReader.GROUP_TOOL_COUNT_OFFSET, 0);
                        ms.Write(ghdr, 0, ghdr.Length);
                        continue;
                    }
                    byte[] ghdr2 = new byte[ToolLibraryReader.FIRST_TOOL_OFFSET];
                    WriteGbk(ghdr2, 0, grp.Name, ToolLibraryReader.GROUP_NAME_LIMIT - 1);
                    WriteGbk(ghdr2, ToolLibraryReader.GROUP_DESCRIPTION_OFFSET, grp.Description, ToolLibraryReader.GROUP_DESCRIPTION_LIMIT - 1);
                    WriteInt32LE(ghdr2, ToolLibraryReader.GROUP_TOOL_COUNT_OFFSET, grp.Tools.Length);
                    ms.Write(ghdr2, 0, ghdr2.Length);

                    for (int t = 0; t < grp.Tools.Length; t++)
                    {
                        SynthTool tool = grp.Tools[t];
                        byte[] rec = new byte[ToolLibraryReader.TOOL_RECORD_SIZE];
                        WriteGbk(rec, 0, tool.Name, ToolLibraryReader.TOOL_NAME_LIMIT - 1);
                        for (int f = 0; f < ToolLibraryReader.TOOL_DOUBLE_FIELDS.Length; f++)
                        {
                            ToolDoubleField field = ToolLibraryReader.TOOL_DOUBLE_FIELDS[f];
                            double v = 0.0;
                            if (tool.Values.ContainsKey(field.Name))
                            {
                                v = tool.Values[field.Name];
                            }
                            WriteDoubleLE(rec, field.Offset, v);
                        }
                        int writeLen = (t == grp.Tools.Length - 1)
                            ? (0x240 - ToolLibraryReader.FIRST_TOOL_OFFSET)
                            : rec.Length;
                        ms.Write(rec, 0, writeLen);
                    }
                }
                return ms.ToArray();
            }
        }

        private static byte[] MakeMethodRec(
            string cat, string toolName, double shank, double cutD, double tipD, double taperA,
            double depth, int spindle, double feed, double pathSpacing, double spacingFb,
            int millDir, int methodType, int contourFlags, int radiusComp, double compVal)
        {
            byte[] rec = new byte[MethodLibrary.MTH_METHOD_SIZE];
            WriteGbk(rec, 60, cat, 90);
            WriteGbk(rec, 160, toolName, 60);
            WriteDoubleLE(rec, 232, shank);
            WriteDoubleLE(rec, 240, cutD);
            WriteDoubleLE(rec, 248, tipD);
            WriteDoubleLE(rec, 256, taperA);
            WriteDoubleLE(rec, 312, 0.02);
            WriteDoubleLE(rec, 320, depth);
            WriteDoubleLE(rec, 336, 0.25);
            WriteDoubleLE(rec, 352, 15.0);
            WriteInt32LE(rec, 460, spindle);
            WriteDoubleLE(rec, 464, feed);
            WriteDoubleLE(rec, 544, spacingFb);
            WriteDoubleLE(rec, 560, 0.01);
            WriteInt32LE(rec, 576, 1);
            WriteInt32LE(rec, 632, millDir);
            WriteInt32LE(rec, 640, 0);
            WriteDoubleLE(rec, 744, depth > 0.02 ? depth - 0.02 : 0.0);
            WriteDoubleLE(rec, 784, 1.5);
            WriteInt32LE(rec, 808, 3);
            WriteDoubleLE(rec, 816, 2.0);
            WriteDoubleLE(rec, 824, 3.0);
            WriteDoubleLE(rec, 832, 90.0);
            WriteInt32LE(rec, 840, 3);
            WriteInt32LE(rec, 872, 2);
            WriteDoubleLE(rec, 912, 28.0);
            WriteDoubleLE(rec, 976, pathSpacing);
            WriteInt32LE(rec, 1080, methodType);
            WriteInt32LE(rec, 1088, contourFlags);
            WriteInt32LE(rec, 1092, radiusComp);
            WriteDoubleLE(rec, 1096, compVal);
            return rec;
        }

        private sealed class SynthMthMethod
        {
            public string Name;
            public byte[] Rec;
            public SynthMthMethod(string name, byte[] rec) { Name = name; Rec = rec; }
        }

        private sealed class SynthMthGroup
        {
            public string Name;
            public SynthMthMethod[] Methods;
            public SynthMthGroup(string name, SynthMthMethod[] methods) { Name = name; Methods = methods; }
        }

        private static byte[] PackMth(SynthMthGroup[] groups)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] head = new byte[MethodLibrary.MTH_DATA_START];
                Array.Copy(MethodLibrary.MAGIC, 0, head, 0, MethodLibrary.MAGIC.Length);
                WriteInt32LE(head, 188, groups.Length);
                ms.Write(head, 0, head.Length);

                for (int g = 0; g < groups.Length; g++)
                {
                    byte[] ghdr = new byte[MethodLibrary.MTH_GROUP_SIZE];
                    WriteGbk(ghdr, 0, groups[g].Name, 59);
                    WriteInt32LE(ghdr, 160, groups[g].Methods.Length);
                    ms.Write(ghdr, 0, ghdr.Length);
                    for (int m = 0; m < groups[g].Methods.Length; m++)
                    {
                        byte[] buf = (byte[])groups[g].Methods[m].Rec.Clone();
                        byte[] mb = Gbk.GetBytes(groups[g].Methods[m].Name);
                        int n = Math.Min(mb.Length, 59);
                        Array.Copy(mb, 0, buf, 0, n);
                        buf[n] = 0;
                        ms.Write(buf, 0, buf.Length);
                    }
                }
                byte[] pad = new byte[260];
                ms.Write(pad, 0, pad.Length);
                return ms.ToArray();
            }
        }

        private static Dictionary<string, double> MakeVals(double shank, double cut, double tip, double taper, double corner, double spindle, double feed)
        {
            Dictionary<string, double> v = new Dictionary<string, double>(StringComparer.Ordinal);
            v["shank_diameter"] = shank;
            v["cutting_diameter"] = cut;
            v["tip_diameter"] = tip;
            v["taper_angle"] = taper;
            v["corner_radius"] = corner;
            v["default_spindle_speed"] = spindle;
            v["default_feed_speed"] = feed;
            return v;
        }

        private static string CreateGoodTst(string fixtureDir)
        {
            string path = Path.Combine(fixtureDir, "good_ToolLib.tst");
            byte[] data = BuildToolLib(new SynthToolGroup[]
            {
                new SynthToolGroup("空组", "无刀具", new SynthTool[0]),
                new SynthToolGroup("平底刀", "常用平底", new SynthTool[]
                {
                    new SynthTool("[平底]JD-4.00", MakeVals(6.0, 4.0, 0.0, 0.0, 0.0, 16000.0, 6.5)),
                    new SynthTool("[平底]JD-6.00", MakeVals(6.0, 6.0, 0.0, 0.0, 0.0, 14000.0, 8.0))
                }),
                new SynthToolGroup("锥度平底刀", "斜切", new SynthTool[]
                {
                    new SynthTool("[锥度平底]JD-15-0.4", MakeVals(4.0, 4.0, 0.4, 15.0, 0.25, 18000.0, 5.0))
                })
            });
            WriteBytes(path, data);
            return path;
        }

        private static string CreateSampleMth(string fixtureDir)
        {
            string path = Path.Combine(fixtureDir, "sample.mth");
            byte[] recCcw = MakeMethodRec("轮廓切割: 边界斜切路径", "[平底]JD-4.00", 6.0, 4.0, 0.0, 0.0, 25.02, 16000, 6.0, 0.35, 0.0, 0, 3, 0x01 | 0x10 | 0x20, 0, 0.5);
            byte[] recCw = MakeMethodRec("轮廓切割: 边界斜切路径", "[平底]JD-4.00", 6.0, 4.0, 0.0, 0.0, 25.02, 16000, 6.0, 0.35, 0.0, 1, 3, 0, 1, 0.0);
            byte[] recSurface = MakeMethodRec("曲面精加工: 精修曲面模型", "[锥度平底]JD-15-0.4", 4.0, 4.0, 0.4, 15.0, 12.0, 18000, 5.0, 0.0, 0.18, 0, 5, 0, 0, 0.0);
            byte[] recNoDia = MakeMethodRec("轮廓切割: 边界斜切路径", "[锥度平底]JD-15-0.4", 0.0, 0.0, 0.0, 0.0, 10.0, 18000, 5.0, 0.35, 0.0, 0, 3, 0, 0, 0.0);

            byte[] data = PackMth(new SynthMthGroup[]
            {
                new SynthMthGroup("路径模板", new SynthMthMethod[]
                {
                    new SynthMthMethod("默认轮廓切割", recCcw),
                    new SynthMthMethod("逆铣模板", recCcw),
                    new SynthMthMethod("顺铣模板", recCw)
                }),
                new SynthMthGroup("双项组", new SynthMthMethod[]
                {
                    new SynthMthMethod("曲面精加工模板", recSurface),
                    new SynthMthMethod("无直径模板", recNoDia)
                })
            });
            WriteBytes(path, data);
            return path;
        }

        private static string CreateZeroMth(string fixtureDir)
        {
            string path = Path.Combine(fixtureDir, "zero.mth");
            byte[] hdr = new byte[192];
            Array.Copy(MethodLibrary.MAGIC, 0, hdr, 0, MethodLibrary.MAGIC.Length);
            WriteInt32LE(hdr, 188, 1);
            byte[] grpHdr = new byte[168];
            WriteGbk(grpHdr, 0, "路径", 59);
            WriteInt32LE(grpHdr, 160, 1);
            byte[] rec = new byte[1400];
            WriteGbk(rec, 0, "零值模板", 59);
            WriteDoubleLE(rec, 280, 25.0);
            WriteDoubleLE(rec, 320, 0.0);
            WriteInt32LE(rec, 460, 0);
            WriteDoubleLE(rec, 464, 0.0);
            WriteDoubleLE(rec, 744, 0.0);
            WriteDoubleLE(rec, 784, 0.0);
            WriteInt32LE(rec, 1080, 3);

            byte[] all = new byte[hdr.Length + grpHdr.Length + rec.Length];
            Array.Copy(hdr, 0, all, 0, hdr.Length);
            Array.Copy(grpHdr, 0, all, hdr.Length, grpHdr.Length);
            Array.Copy(rec, 0, all, hdr.Length + grpHdr.Length, rec.Length);
            WriteBytes(path, all);
            return path;
        }

        private static void TestParametersBasics()
        {
            AssertEqual("0", JdpaintParameters.FormatNumber(-0.0), "FormatNumber -0.0");
            AssertEqual("0", JdpaintParameters.FormatNumber(-0.0000000005), "FormatNumber tiny negative");
            AssertEqual("16000", JdpaintParameters.FormatNumber(16000.0), "FormatNumber integer");
            AssertEqual("0.02", JdpaintParameters.FormatNumber(0.02), "FormatNumber decimal");

            AssertEqual("向外偏移", RadiusCompensation.Coerce(" 向 外 偏 移 ", "半径补偿"), "RadiusCompensation.Coerce");
            AssertEqual("圆弧", ApproachMethod.Coerce("圆弧", "逼近方式"), "ApproachMethod.Coerce");
            AssertEqual("顺铣优先", CuttingDirection.Coerce("顺铣优先", "走刀方向"), "CuttingDirection.Coerce");
            AssertEqual("高度优先", MachiningOrder.Coerce("高度优先", "加工顺序"), "MachiningOrder.Coerce");
            AssertEqual("圆弧相切", RampingMode.Coerce("圆弧相切", "进刀方式"), "RampingMode.Coerce");
            AssertEqual("直线相切", ApproachStyle.Coerce("直线相切", "进刀方式"), "ApproachStyle.Coerce");
            AssertEqual("忽略进刀", ApproachFailure.Coerce("忽略进刀", "计算失败时"), "ApproachFailure.Coerce");
            AssertEqual("左上角", ApproachPosition.Coerce("左上角", "进刀位置"), "ApproachPosition.Coerce");
            AssertThrows(delegate { ApproachMethod.Coerce("螺旋", "逼近方式"); }, "invalid approach method");

            AssertEqual(12.5, JdpaintParameters.Number(" 12.5 ", "深度", 0.0, 100.0, true), "Number string");
            AssertEqual(150.0, JdpaintParameters.Number("1.5e2", "深度", 0.0, 200.0, true), "Number sci");
            AssertEqual(16000, JdpaintParameters.NumberInt("16000.0", "转速", 0.0, 200000.0, true), "NumberInt");
            AssertThrows(delegate { JdpaintParameters.Number(null, "深度", 0.0, 100.0, true); }, "null number");
            AssertThrows(delegate { JdpaintParameters.Number(true, "深度", 0.0, 100.0, true); }, "bool number");
            AssertThrows(delegate { JdpaintParameters.Number(double.NaN, "深度", null, null, true); }, "NaN number");
            AssertThrows(delegate { JdpaintParameters.Number(-1.0, "余量", 0.0, 100.0, true); }, "below min");
            AssertThrows(delegate { JdpaintParameters.Number(0.0, "余量", null, null, false); }, "zero disallowed");
            AssertThrows(delegate { JdpaintParameters.NumberInt(1.5, "转速", 0.0, 200000.0, true); }, "non-int rejected");

            AssertEqual(true, JdpaintParameters.Boolean(true, "开关"), "Boolean true");
            AssertEqual(false, JdpaintParameters.Boolean(0L, "开关"), "Boolean 0L");
            AssertThrows(delegate { JdpaintParameters.Boolean("true", "开关"); }, "Boolean string rejected");
            AssertThrows(delegate { JdpaintParameters.Boolean(2L, "开关"); }, "Boolean 2 rejected");
        }

        private static void TestParametersNamesAndScheme()
        {
            AssertThrows(delegate { JdpaintParameters.CleanText("a\nb", "字段"); }, "control char rejected");
            AssertEqual("15-40-0.15(45度)", JdpaintParameters.ValidateNativeTemplate(" 15-40-0.15(45度) "), "valid native template");
            AssertThrows(delegate { JdpaintParameters.ValidateNativeTemplate("a/b"); }, "slash in template");
            AssertThrows(delegate { JdpaintParameters.ValidateNativeTemplate(new string('A', 81)); }, "overlong template");
            AssertThrows(delegate { JdpaintParameters.ValidateSchemeName("."); }, "scheme dot");
            AssertThrows(delegate { JdpaintParameters.ValidateSchemeName(".."); }, "scheme dotdot");
            AssertThrows(delegate { JdpaintParameters.ValidateSchemeName("x:y"); }, "scheme colon");

            Scheme def = JdpaintParameters.DefaultScheme("默认");
            Scheme rt = Scheme.FromDict(def.ToDict());
            AssertEqual(def.Name, rt.Name, "scheme roundtrip name");

            Dictionary<string, object> legacyPath = new Dictionary<string, object>(StringComparer.Ordinal);
            legacyPath["radius_compensation"] = "向内偏移";
            legacyPath["define_compensation"] = 1L;
            legacyPath["compensation_value"] = 0.25;
            legacyPath["retain_curve_height"] = 0L;
            legacyPath["cut_from_bottom"] = true;
            Assert(PathParameters.FromDict(legacyPath) != null, "legacy path defaults applied");

            Dictionary<string, object> nullPath = new Dictionary<string, object>(legacyPath, StringComparer.Ordinal);
            nullPath["approach_style"] = null;
            AssertThrows(delegate { PathParameters.FromDict(nullPath); }, "explicit null optional key rejected");
        }

        private static void TestToolLibraryGoodAndLookup(string fixtureDir)
        {
            AssertEqual("WizardToolLib", Encoding.ASCII.GetString(ToolLibraryReader.MAGIC), "ToolLib magic");
            string goodTst = CreateGoodTst(fixtureDir);
            ToolLibrary lib = ToolLibraryReader.ParseToolLibrary(goodTst);
            AssertEqual(3, lib.ToolCount, "good tool count");
            AssertEqual(3, lib.GroupNames().Count, "group count including empty");

            Tool t = lib.GetTool("平底刀", "[平底]JD-4.00");
            AssertEqual("平底刀", t.ToolType, "tool type");
            AssertEqual(4.0, t.CuttingDiameter, "cutting diameter");
            AssertEqual(8, t.DisplayValues().Length, "display values length");

            string resolved;
            Tool direct = ToolLibraryReader.FindToolInLibrary(lib, "平底刀", "[平底]JD-4.00", null, out resolved);
            Assert(direct != null && direct.Name == "[平底]JD-4.00", "direct lookup hit");
            Tool fallback = ToolLibraryReader.FindToolInLibrary(lib, "不存在组", "[锥度平底]JD-15-0.4", null, out resolved);
            Assert(fallback != null && fallback.Name == "[锥度平底]JD-15-0.4", "cross-group fallback hit");
            Tool miss = ToolLibraryReader.FindToolInLibrary(lib, "平底刀", "NO_SUCH", null, out resolved);
            Assert(miss == null, "missing tool returns null");

            AssertThrows(delegate { lib.GetTool("空组2", "x"); }, "missing group throws");
            AssertThrows(delegate { lib.GetTool("平底刀", "no_tool"); }, "missing tool throws");
        }

        private static void TestToolLibraryCorruptFixtures(string fixtureDir)
        {
            string goodTst = CreateGoodTst(fixtureDir);
            byte[] goodBytes = File.ReadAllBytes(goodTst);

            string pShort = Path.Combine(fixtureDir, "bad_short.tst");
            WriteBytes(pShort, Encoding.ASCII.GetBytes("WizardTool"));
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pShort); }, "short tst");

            string pMagic = Path.Combine(fixtureDir, "bad_magic.tst");
            byte[] badMagic = new byte[200];
            for (int i = 0; i < badMagic.Length; i++) badMagic[i] = (byte)'X';
            WriteBytes(pMagic, badMagic);
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pMagic); }, "bad magic tst");

            string pZeroG = Path.Combine(fixtureDir, "bad_zero_g.tst");
            WriteBytes(pZeroG, BuildToolLib(new SynthToolGroup[0]));
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pZeroG); }, "zero groups tst");

            string pNoNul = Path.Combine(fixtureDir, "bad_no_nul.tst");
            byte[] noNul = (byte[])goodBytes.Clone();
            for (int i = 0; i < ToolLibraryReader.GROUP_NAME_LIMIT; i++)
                noNul[ToolLibraryReader.FIRST_GROUP_OFFSET + i] = (byte)'A';
            WriteBytes(pNoNul, noNul);
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pNoNul); }, "no NUL terminator tst");

            string pBadGbk = Path.Combine(fixtureDir, "bad_gbk.tst");
            byte[] badGbk = (byte[])goodBytes.Clone();
            badGbk[ToolLibraryReader.FIRST_GROUP_OFFSET] = 0xFF;
            badGbk[ToolLibraryReader.FIRST_GROUP_OFFSET + 1] = 0xFE;
            badGbk[ToolLibraryReader.FIRST_GROUP_OFFSET + 2] = 0x00;
            WriteBytes(pBadGbk, badGbk);
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pBadGbk); }, "invalid GBK tst");

            string pNan = Path.Combine(fixtureDir, "bad_nan.tst");
            WriteBytes(pNan, BuildToolLib(new SynthToolGroup[]
            {
                new SynthToolGroup("平底刀", "", new SynthTool[]
                {
                    new SynthTool("T1", MakeVals(double.NaN, 4.0, 0.0, 0.0, 0.0, 0.0, 0.0))
                })
            }));
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pNan); }, "NaN double tst");

            string pDupG = Path.Combine(fixtureDir, "bad_dup_g.tst");
            WriteBytes(pDupG, BuildToolLib(new SynthToolGroup[]
            {
                new SynthToolGroup("平底刀", "", new SynthTool[] { new SynthTool("T1", null) }),
                new SynthToolGroup("平底刀", "", new SynthTool[] { new SynthTool("T2", null) })
            }));
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pDupG); }, "dup group tst");

            string pDupT = Path.Combine(fixtureDir, "bad_dup_t.tst");
            WriteBytes(pDupT, BuildToolLib(new SynthToolGroup[]
            {
                new SynthToolGroup("平底刀", "", new SynthTool[] { new SynthTool("T1", null), new SynthTool("T1", null) })
            }));
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pDupT); }, "dup tool tst");

            string pAllEmpty = Path.Combine(fixtureDir, "bad_all_empty.tst");
            WriteBytes(pAllEmpty, BuildToolLib(new SynthToolGroup[]
            {
                new SynthToolGroup("空组", "", new SynthTool[0])
            }));
            AssertThrows(delegate { ToolLibraryReader.ParseToolLibrary(pAllEmpty); }, "all empty groups tst");
        }

        private static void TestToolLibrarySettingsPersistence(string fixtureDir)
        {
            string goodTst = CreateGoodTst(fixtureDir);
            string cfgDir = Path.Combine(fixtureDir, "tl_cfg");
            Directory.CreateDirectory(cfgDir);
            ToolLibraryReader.SettingsFolderOverride = delegate { return cfgDir; };
            try
            {
                AssertEqual("", ToolLibraryReader.LoadSavedPath(), "initial tool path empty");
                ToolLibraryReader.SaveLibraryPath(goodTst);
                AssertEqual("good_ToolLib.tst", Path.GetFileName(ToolLibraryReader.LoadSavedPath()), "saved tool path loaded");
                Assert(ToolLibraryReader.ClearSavedPath(), "first clear returns true");
                Assert(ToolLibraryReader.ClearSavedPath(), "second clear is idempotent true");
                AssertEqual("", ToolLibraryReader.LoadSavedPath(), "cleared tool path empty");

                string mthPath = CreateSampleMth(fixtureDir);
                AssertEqual("", ToolLibraryReader.LoadSavedMthPath(), "initial mth path empty");
                ToolLibraryReader.SaveMthPath(mthPath);
                AssertEqual("sample.mth", Path.GetFileName(ToolLibraryReader.LoadSavedMthPath()), "saved mth path loaded");
                Assert(ToolLibraryReader.ClearSavedMthPath(), "first mth clear true");
                Assert(ToolLibraryReader.ClearSavedMthPath(), "second mth clear is idempotent true");

                File.WriteAllText(ToolLibraryReader.SettingsPath(), "{bad", Encoding.UTF8);
                AssertEqual("", ToolLibraryReader.LoadSavedPath(), "corrupt settings json -> empty string");
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
            }
        }

        private static void TestSchemeStoreCrudAndRecovery(string fixtureDir)
        {
            string cfgDir = Path.Combine(fixtureDir, "scheme_cfg");
            Directory.CreateDirectory(cfgDir);
            string storePath = Path.Combine(cfgDir, "schemes.json");
            SchemeStore store = new SchemeStore(storePath);
            List<SchemeIssue> issues;

            List<Scheme> empty = store.Load(out issues);
            AssertEqual(0, empty.Count, "empty store count 0");
            AssertEqual(0, issues.Count, "empty store issues 0");

            Scheme s1 = JdpaintParameters.DefaultScheme("方案甲");
            store.Save(s1, new List<Scheme>());
            Assert(!File.Exists(storePath + ".bak"), "no bak on first save");

            Scheme s2 = JdpaintParameters.DefaultScheme("方案乙");
            List<Scheme> saved = store.Save(s2, new List<Scheme>(new Scheme[] { s1 }));
            AssertEqual(2, saved.Count, "saved 2 schemes");
            Assert(File.Exists(storePath + ".bak"), "bak created on second save");

            // Corrupt main JSON -> recover from bak (clean backup yields 0 issues)
            File.WriteAllBytes(storePath, Encoding.UTF8.GetBytes("{ not json"));
            List<Scheme> rec1 = store.Load(out issues);
            AssertEqual(0, issues.Count, "clean backup recovery yields 0 entry issues");
            AssertEqual(1, rec1.Count, "recovered 1 scheme from bak");
            AssertEqual("方案甲", rec1[0].Name, "recovered scheme name");

            // Root array -> recover from bak
            File.WriteAllBytes(storePath, Encoding.UTF8.GetBytes("[]"));
            List<Scheme> rec2 = store.Load(out issues);
            AssertEqual(0, issues.Count, "clean backup recovery on root array yields 0 entry issues");
            AssertEqual(1, rec2.Count, "recovered from bak on root array");

            List<Scheme> afterDel = store.Delete("方案乙", saved);
            AssertEqual(1, afterDel.Count, "delete existing");
            AssertThrows(delegate { store.Delete("不存在", afterDel); }, "delete missing throws");
        }

        private static void TestSchemeStoreMixedAndExactTool(string fixtureDir)
        {
            string mixedPath = Path.Combine(fixtureDir, "mixed_schemes.json");
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["version"] = (long)SchemeStore.SCHEMA_VERSION;
            Dictionary<string, object> badEntry = new Dictionary<string, object>(StringComparer.Ordinal);
            badEntry["name"] = "坏参数";
            badEntry["contour"] = "bad";
            Dictionary<string, object> numName = new Dictionary<string, object>(StringComparer.Ordinal);
            numName["name"] = 12345L;
            numName["contour"] = null;
            root["schemes"] = new List<object>(new object[]
            {
                JdpaintParameters.DefaultScheme("方案甲").ToDict(),
                badEntry,
                JdpaintParameters.DefaultScheme("方案甲").ToDict(),
                numName
            });
            File.WriteAllText(mixedPath, MiniJson.Serialize(root, false, true, 2), new UTF8Encoding(false));

            SchemeStore store = new SchemeStore(mixedPath);
            List<SchemeIssue> issues;
            List<Scheme> loaded = store.Load(out issues);
            AssertEqual(1, loaded.Count, "only 1 valid unique scheme loaded");
            AssertEqual("方案甲", loaded[0].Name, "valid scheme name");
            Assert(issues.Count >= 2, "issues reported for corrupt/dup entries");

            // Saving must preserve corrupt raw entries
            store.Save(JdpaintParameters.DefaultScheme("方案丙"), loaded);
            Dictionary<string, object> reloadedRaw = MiniJson.AsDictionary(
                MiniJson.Parse(File.ReadAllText(mixedPath, Encoding.UTF8)));
            List<object> entries = MiniJson.AsList(reloadedRaw["schemes"]);
            Assert(entries.Count >= 4, "corrupt raw entries preserved across save");

            ToolLibrary lib = ToolLibraryReader.ParseToolLibrary(CreateGoodTst(fixtureDir));
            Scheme exactOk = new Scheme(
                "精准",
                new ContourParameters(),
                new ToolParameters("平底刀", "[平底]JD-4.00"),
                new CuttingParameters(),
                new PathParameters());
            AssertEqual("[平底]JD-4.00", SchemeStore.RequireExactTool(lib, exactOk).Name, "exact tool hit");
            AssertThrows(delegate
            {
                SchemeStore.RequireExactTool(lib, JdpaintParameters.DefaultScheme("缺刀"));
            }, "exact tool miss throws");
        }

        private static void TestMethodLibraryGoodAndChoices(string fixtureDir)
        {
            AssertEqual("WizardGraphLib", Encoding.ASCII.GetString(MethodLibrary.MAGIC), "MTH magic");
            string sampleMth = CreateSampleMth(fixtureDir);
            Assert(MethodLibrary.ValidateMthFile(sampleMth), "valid mth validates true");
            Assert(!MethodLibrary.IsMthTruncated(File.ReadAllBytes(sampleMth)), "sample mth not truncated");

            MthChoicesResult choicesRes = MethodLibrary.ReadMthTemplateChoicesWithPath(new string[] { sampleMth }, null);
            Assert(choicesRes.Choices.Count >= 4, "sample mth yields choices");
            AssertEqual("sample.mth", Path.GetFileName(choicesRes.HitPath), "choices hit path");
        }

        private static void TestMethodLibraryCorruptAndEdgeCases(string fixtureDir)
        {
            // Invalid GBK byte sequence with ignore semantics
            byte[] gbkSample = new byte[] { 0xC2, 0xB7, 0xBE, 0xB6, 0x81, 0x20, 0x00, 0x41, 0x42 };
            string decoded = MethodLibrary.DecodeGbkZ(gbkSample);
            Assert(decoded.StartsWith("路径", StringComparison.Ordinal), "DecodeGbkZ decodes prefix and stops at NUL");
            Assert(decoded.IndexOf("AB", StringComparison.Ordinal) < 0, "DecodeGbkZ stops before bytes after NUL");

            Assert(MethodLibrary.IsMthTruncated(new byte[0]), "empty bytes truncated");
            byte[] badG = new byte[MethodLibrary.MTH_DATA_START];
            Array.Copy(MethodLibrary.MAGIC, 0, badG, 0, MethodLibrary.MAGIC.Length);
            WriteInt32LE(badG, 188, 999);
            Assert(MethodLibrary.IsMthTruncated(badG), "excessive group count truncated");

            string badMth = Path.Combine(fixtureDir, "bad.mth");
            byte[] badBytes = new byte[2064];
            byte[] magicBad = Encoding.ASCII.GetBytes("NOT_A_MTH_FILE");
            Array.Copy(magicBad, 0, badBytes, 0, magicBad.Length);
            WriteBytes(badMth, badBytes);
            Assert(!MethodLibrary.ValidateMthFile(badMth), "bad magic mth invalid");
            AssertEqual(0, MethodLibrary.IterMthMethods(Encoding.ASCII.GetBytes("NOPE")).Count, "bad magic iter 0");

            string emptyMth = Path.Combine(fixtureDir, "empty.mth");
            WriteBytes(emptyMth, new byte[0]);
            AssertThrows(delegate { MethodLibrary.ReadMthCached(emptyMth); }, "empty mth throws");
        }

        private static void TestMethodLibraryDetailsAndHeuristics(string fixtureDir)
        {
            string sampleMth = CreateSampleMth(fixtureDir);
            string zeroMth = CreateZeroMth(fixtureDir);
            ToolLibrary lib = ToolLibraryReader.ParseToolLibrary(CreateGoodTst(fixtureDir));
            string[] cands = new string[] { sampleMth };

            TemplateDetailResult ccw = MethodLibrary.ParseNativeTemplateDetailsWithSource("逆铣模板", cands, null, null, null, false);
            Assert(ccw.Groups.Count >= 1, "ccw detail groups non-empty");
            AssertEqual("sample.mth", Path.GetFileName(ccw.MatchedMthPath), "ccw matched path");

            TemplateDetailResult cw = MethodLibrary.ParseNativeTemplateDetailsWithSource("顺铣模板", cands, null, null, null, false);
            Assert(cw.Groups.Count >= 1, "cw detail groups non-empty");

            TemplateDetailResult surf = MethodLibrary.ParseNativeTemplateDetailsWithSource("曲面精加工模板", cands, null, null, null, false);
            Assert(surf.Groups.Count >= 1, "surface detail groups non-empty");

            TemplateDetailResult withLib = MethodLibrary.ParseNativeTemplateDetailsWithSource("无直径模板", cands, lib, null, null, false);
            Assert(withLib.Groups.Count >= 1, "no-dia template enriched with ToolLibrary");

            TemplateDetailResult zero = MethodLibrary.ParseNativeTemplateDetailsWithSource("零值模板", new string[] { zeroMth }, null, null, null, false);
            Assert(zero.Groups.Count >= 1, "zero template parsed");

            TemplateDetailResult heur = MethodLibrary.ParseNativeTemplateDetailsWithSource("15-40-0.15(45度)", new string[0], null, null, null, false);
            Assert(heur.Groups.Count >= 1, "heuristic template parsed");

            TemplateDetailResult fallback = MethodLibrary.ParseNativeTemplateDetailsWithSource(
                "不在库模板", new string[0], null, JdpaintParameters.DefaultScheme("兜底"), null, false);
            Assert(fallback.Groups.Count >= 1, "scheme fallback detail parsed");
        }

        private static void TestMethodLibraryCalibrationCache(string fixtureDir)
        {
            string zeroMth = CreateZeroMth(fixtureDir);
            string calDir = Path.Combine(fixtureDir, "cal_cfg");
            Directory.CreateDirectory(calDir);
            string calMthCopy = Path.Combine(calDir, "Method.mth");
            File.Copy(zeroMth, calMthCopy, true);

            ToolLibraryReader.SettingsFolderOverride = delegate { return calDir; };
            try
            {
                List<TemplateDetailGroup> calGroups = new List<TemplateDetailGroup>();
                calGroups.Add(new TemplateDetailGroup("1 轮廓切割", new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("加工深度", "12.5 mm")
                }, 2));
                Assert(MethodLibrary.SaveCalibratedTemplateDetails("零值模板", calGroups, calMthCopy), "calibration saved");

                TemplateDetailResult hit = MethodLibrary.ParseNativeTemplateDetailsWithSource(
                    "零值模板", new string[] { calMthCopy }, null, null, null, true);
                AssertEqual("calibrated", hit.SourceKind, "calibration cache hit");
                Assert(!string.IsNullOrEmpty(hit.CalibratedAt), "calibrated timestamp present");

                // Modify file size -> invalidates stamp
                using (FileStream fs = new FileStream(calMthCopy, FileMode.Append, FileAccess.Write))
                {
                    fs.WriteByte(0);
                    fs.WriteByte(0);
                }
                MethodLibrary.ClearMthCache();
                TemplateDetailResult miss = MethodLibrary.ParseNativeTemplateDetailsWithSource(
                    "零值模板", new string[] { calMthCopy }, null, null, null, true);
                Assert(miss.SourceKind != "calibrated", "calibration invalidated on size change");

                // Corrupt calibration cache -> backed up to .corrupt
                string calCorruptDir = Path.Combine(fixtureDir, "cal_corrupt");
                Directory.CreateDirectory(calCorruptDir);
                ToolLibraryReader.SettingsFolderOverride = delegate { return calCorruptDir; };
                string calPath = MethodLibrary.CalibrationCachePath();
                File.WriteAllText(calPath, "{bad-json", Encoding.UTF8);
                AssertEqual(0, MethodLibrary.ReadCalibrationStore().Count, "corrupt calibration returns empty");
                Dictionary<string, object> okData = new Dictionary<string, object>(StringComparer.Ordinal);
                okData["ok"] = new Dictionary<string, object>(StringComparer.Ordinal);
                MethodLibrary.WriteCalibrationStore(okData);
                Assert(File.Exists(calPath + ".corrupt"), "corrupt calibration backed up");
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
            }
        }

        private static void TestMethodLibraryVirtualStorePriority(string fixtureDir)
        {
            string vsDir = Path.Combine(fixtureDir, "vs_test");
            string installDir = Path.Combine(vsDir, "Program Files (x86)");
            string virtDir = Path.Combine(vsDir, "VirtualStore");
            Directory.CreateDirectory(installDir);
            Directory.CreateDirectory(virtDir);
            string oldMth = Path.Combine(installDir, "Method.mth");
            string newMth = Path.Combine(virtDir, "Method.mth");
            WriteBytes(oldMth, Encoding.ASCII.GetBytes("old"));
            WriteBytes(newMth, Encoding.ASCII.GetBytes("new"));
            File.SetLastWriteTimeUtc(oldMth, DateTime.UtcNow.AddHours(-2));
            File.SetLastWriteTimeUtc(newMth, DateTime.UtcNow);

            string oldTst = Path.Combine(installDir, "ToolLib.tst");
            ToolLibraryReader.SavedMthPathOverride = delegate { return ""; };
            MethodLibrary.ExpandVarsOverride = delegate(string tmpl)
            {
                return tmpl.IndexOf("VirtualStore", StringComparison.Ordinal) >= 0 ? newMth : tmpl;
            };
            try
            {
                ToolLibrary fakeLib = new ToolLibrary(oldTst, new ToolGroup[0]);
                List<string> cands = MethodLibrary.GetMthCandidates(fakeLib);
                Assert(cands.Count > 0, "candidates returned");
                Assert(string.Equals(
                    Path.GetFullPath(cands[0]),
                    Path.GetFullPath(newMth),
                    StringComparison.OrdinalIgnoreCase),
                    "newer VirtualStore Method.mth ranked first");
            }
            finally
            {
                ToolLibraryReader.SavedMthPathOverride = null;
                MethodLibrary.ExpandVarsOverride = null;
            }
        }

        private static void ResetPathDiscoveryProviders()
        {
            JdpaintPathDiscovery.RunningExePathsProvider = null;
            JdpaintPathDiscovery.RegistryHintPathsProvider = null;
            JdpaintPathDiscovery.ShortcutHintPathsProvider = null;
            JdpaintPathDiscovery.FixedDriveRootsProvider = null;
            JdpaintPathDiscovery.PidExePathProvider = null;
            JdpaintPathDiscovery.ActiveRunningExePath = "";
            JdpaintPathDiscovery.InvalidateCache();
        }

        private static List<string> EmptyPathList() { return new List<string>(); }

        private static byte[] BuildSyntheticLnkWithLinkInfo(string localBasePath, string commonPathSuffix, bool unicode)
        {
            byte[] clsid = new byte[] { 0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46 };
            byte[] header = new byte[76];
            WriteInt32LE(header, 0, 0x4C);
            Array.Copy(clsid, 0, header, 4, clsid.Length);
            WriteInt32LE(header, 0x14, 0x02);

            byte[] ansiBase = unicode ? new byte[] { 0 } : AppendNul(Encoding.Default.GetBytes(localBasePath ?? ""));
            byte[] ansiSuffix = unicode ? new byte[] { 0 } : AppendNul(Encoding.Default.GetBytes(commonPathSuffix ?? ""));
            byte[] uniBase = unicode ? AppendNul16(Encoding.Unicode.GetBytes(localBasePath ?? "")) : new byte[0];
            byte[] uniSuffix = unicode ? AppendNul16(Encoding.Unicode.GetBytes(commonPathSuffix ?? "")) : new byte[0];

            int infoHeaderSize = unicode ? 0x24 : 0x1C;
            int localBaseOff = infoHeaderSize;
            int commonSuffixOff = localBaseOff + ansiBase.Length;
            int uniBaseOff = unicode ? (commonSuffixOff + ansiSuffix.Length) : 0;
            int uniSuffixOff = unicode ? (uniBaseOff + uniBase.Length) : 0;
            int infoSize = unicode ? (uniSuffixOff + uniSuffix.Length) : (commonSuffixOff + ansiSuffix.Length);

            byte[] info = new byte[infoSize];
            WriteInt32LE(info, 0, infoSize);
            WriteInt32LE(info, 4, infoHeaderSize);
            WriteInt32LE(info, 8, 0x01);
            WriteInt32LE(info, 16, localBaseOff);
            WriteInt32LE(info, 24, commonSuffixOff);
            if (unicode)
            {
                WriteInt32LE(info, 28, uniBaseOff);
                WriteInt32LE(info, 32, uniSuffixOff);
            }
            Array.Copy(ansiBase, 0, info, localBaseOff, ansiBase.Length);
            Array.Copy(ansiSuffix, 0, info, commonSuffixOff, ansiSuffix.Length);
            if (unicode)
            {
                Array.Copy(uniBase, 0, info, uniBaseOff, uniBase.Length);
                Array.Copy(uniSuffix, 0, info, uniSuffixOff, uniSuffix.Length);
            }
            byte[] all = new byte[header.Length + info.Length];
            Array.Copy(header, 0, all, 0, header.Length);
            Array.Copy(info, 0, all, header.Length, info.Length);
            return all;
        }

        private static byte[] BuildSyntheticLnkEmbeddedUtf16(string embeddedPath)
        {
            byte[] clsid = new byte[] { 0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46 };
            byte[] header = new byte[76];
            WriteInt32LE(header, 0, 0x4C);
            Array.Copy(clsid, 0, header, 4, clsid.Length);
            byte[] payload = AppendNul16(Encoding.Unicode.GetBytes(embeddedPath ?? ""));
            byte[] all = new byte[header.Length + payload.Length];
            Array.Copy(header, 0, all, 0, header.Length);
            Array.Copy(payload, 0, all, header.Length, payload.Length);
            return all;
        }

        private static byte[] AppendNul(byte[] src) { byte[] res = new byte[src.Length + 1]; Array.Copy(src, 0, res, 0, src.Length); return res; }
        private static byte[] AppendNul16(byte[] src) { byte[] res = new byte[src.Length + 2]; Array.Copy(src, 0, res, 0, src.Length); return res; }

        private static bool ListContainsPath(IList<string> list, string expectedPath)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (JdpaintPathDiscovery.PathsEqual(list[i], expectedPath)) return true;
            }
            return false;
        }

        private static void TestPathDiscoveryCommandLineExtraction()
        {
            AssertEqual(@"D:\精雕 5.21\JDPaint.exe", JdpaintPathDiscovery.ExtractPathFromCommandLine("\"D:\\精雕 5.21\\JDPaint.exe\" \"%1\""), "quoted command with arg");
            AssertEqual(@"E:\MyJD\JDPaint.exe", JdpaintPathDiscovery.ExtractPathFromCommandLine(@"E:\MyJD\JDPaint.exe,0"), "icon suffix");
            AssertEqual(@"F:\绿色精雕\JDPaint.exe", JdpaintPathDiscovery.ExtractPathFromCommandLine(@"F:\绿色精雕\JDPaint.exe.FriendlyAppName"), "MuiCache FriendlyAppName suffix");
            AssertEqual(@"F:\绿色精雕\JDPaint.exe", JdpaintPathDiscovery.ExtractPathFromCommandLine(@"F:\绿色精雕\JDPaint.exe.ApplicationCompany"), "MuiCache ApplicationCompany suffix");
            AssertEqual(@"D:\JD\JDPaint.exe", JdpaintPathDiscovery.ExtractPathFromCommandLine(@"D:\JD\JDPaint.exe /open test.jdp"), "unquoted exe with switch");
            AssertEqual("", JdpaintPathDiscovery.ExtractPathFromCommandLine(""), "empty string");
            AssertEqual("", JdpaintPathDiscovery.ExtractPathFromCommandLine("   "), "whitespace string");
            AssertEqual("", JdpaintPathDiscovery.ExtractPathFromCommandLine(null), "null string");
            AssertEqual("", JdpaintPathDiscovery.ExtractPathFromCommandLine("not_a_valid_path"), "invalid input");
        }

        private static void TestPathDiscoveryLnkBinaryParser()
        {
            AssertEqual(@"D:\MyJD\5.21\JDPaint.exe", JdpaintPathDiscovery.TryParseLnkTarget(BuildSyntheticLnkWithLinkInfo(@"D:\MyJD\5.21", "JDPaint.exe", false)), "ANSI LinkInfo");
            AssertEqual(@"D:\我的文件夹\精雕5.21\JDPaint.exe", JdpaintPathDiscovery.TryParseLnkTarget(BuildSyntheticLnkWithLinkInfo(@"D:\我的文件夹\精雕5.21", "JDPaint.exe", true)), "Unicode LinkInfo Chinese path");
            AssertEqual(@"E:\绿色版\精雕5.21\JDPaint.exe", JdpaintPathDiscovery.TryParseLnkTarget(BuildSyntheticLnkEmbeddedUtf16(@"E:\绿色版\精雕5.21\JDPaint.exe")), "embedded UTF-16LE fallback");
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(null), "null lnk");
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(new byte[16]), "short lnk");
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(new byte[76]), "invalid magic lnk");
        }

        private static void TestPathDiscoveryCustomNestedShallowScan(string fixtureDir)
        {
            string scanRoot = Path.Combine(fixtureDir, "pd_shallow_scan");
            string customToolDir = Path.Combine(scanRoot, @"CustomApps\Carving\MyJD521\tool");
            string winToolDir = Path.Combine(scanRoot, @"Windows\JDPaint\tool");
            Directory.CreateDirectory(customToolDir);
            Directory.CreateDirectory(winToolDir);

            string sampleMth = CreateSampleMth(fixtureDir);
            string goodTst = CreateGoodTst(fixtureDir);
            string customMth = Path.Combine(customToolDir, "Method.mth");
            string customTst = Path.Combine(customToolDir, "ToolLib.tst");
            string winMth = Path.Combine(winToolDir, "Method.mth");
            string winTst = Path.Combine(winToolDir, "ToolLib.tst");
            File.Copy(sampleMth, customMth, true);
            File.Copy(goodTst, customTst, true);
            File.Copy(sampleMth, winMth, true);
            File.Copy(goodTst, winTst, true);

            try
            {
                ResetPathDiscoveryProviders();
                JdpaintPathDiscovery.RegistryHintPathsProvider = EmptyPathList;
                JdpaintPathDiscovery.ShortcutHintPathsProvider = EmptyPathList;
                JdpaintPathDiscovery.RunningExePathsProvider = EmptyPathList;
                JdpaintPathDiscovery.FixedDriveRootsProvider = delegate
                {
                    List<string> roots = new List<string>();
                    roots.Add(scanRoot);
                    return roots;
                };

                List<string> foundMth = JdpaintPathDiscovery.DiscoverAutoResourcePaths("Method.mth", true);
                List<string> foundTst = JdpaintPathDiscovery.DiscoverAutoResourcePaths("ToolLib.tst", true);
                Assert(ListContainsPath(foundMth, customMth), "nested custom Method.mth discovered: count=" + foundMth.Count);
                Assert(!ListContainsPath(foundMth, winMth), "Windows Method.mth skipped");
                Assert(ListContainsPath(foundTst, customTst), "nested custom ToolLib.tst discovered: count=" + foundTst.Count);
                Assert(!ListContainsPath(foundTst, winTst), "Windows ToolLib.tst skipped");
            }
            finally
            {
                ResetPathDiscoveryProviders();
            }
        }

        private static void TestPathDiscoveryRunningExeAndVirtualStore(string fixtureDir)
        {
            string runRoot = Path.Combine(fixtureDir, "pd_running");
            string dirA = Path.Combine(runRoot, @"D_Drive\OtherJD");
            string dirB = Path.Combine(runRoot, @"E_Drive\MyJD");
            string toolA = Path.Combine(dirA, "tool");
            string toolB = Path.Combine(dirB, "tool");
            Directory.CreateDirectory(toolA);
            Directory.CreateDirectory(toolB);

            string sampleMth = CreateSampleMth(fixtureDir);
            string goodTst = CreateGoodTst(fixtureDir);
            string exeA = Path.Combine(dirA, "JDPaint.exe");
            string exeB = Path.Combine(dirB, "JDPaint.exe");
            WriteBytes(exeA, new byte[] { 0x4D, 0x5A });
            WriteBytes(exeB, new byte[] { 0x4D, 0x5A });

            string mthA = Path.Combine(toolA, "Method.mth");
            string tstA = Path.Combine(toolA, "ToolLib.tst");
            string mthB = Path.Combine(toolB, "Method.mth");
            string tstB = Path.Combine(toolB, "ToolLib.tst");
            File.Copy(sampleMth, mthA, true);
            File.Copy(goodTst, tstA, true);
            File.Copy(sampleMth, mthB, true);
            File.Copy(goodTst, tstB, true);
            File.SetLastWriteTimeUtc(mthA, DateTime.UtcNow);
            File.SetLastWriteTimeUtc(tstA, DateTime.UtcNow);
            File.SetLastWriteTimeUtc(mthB, DateTime.UtcNow.AddHours(-1));
            File.SetLastWriteTimeUtc(tstB, DateTime.UtcNow.AddHours(-1));

            try
            {
                ResetPathDiscoveryProviders();
                JdpaintPathDiscovery.RegistryHintPathsProvider = EmptyPathList;
                JdpaintPathDiscovery.ShortcutHintPathsProvider = EmptyPathList;
                JdpaintPathDiscovery.FixedDriveRootsProvider = EmptyPathList;
                JdpaintPathDiscovery.PidExePathProvider = delegate(int pid)
                {
                    return pid == 4242 ? exeB : "";
                };
                ToolLibraryReader.SavedMthPathOverride = delegate { return ""; };
                ToolLibraryReader.SavedToolLibraryPathOverride = delegate { return ""; };

                Assert(JdpaintPathDiscovery.PathsEqual(mthB, JdpaintPathDiscovery.ResolveMthForExePath(exeB)), "ResolveMthForExePath");
                Assert(JdpaintPathDiscovery.PathsEqual(tstB, JdpaintPathDiscovery.ResolveToolLibForExePath(exeB)), "ResolveToolLibForExePath");
                Assert(JdpaintPathDiscovery.PathsEqual(mthB, JdpaintPathDiscovery.ResolveMthForPid(4242)), "ResolveMthForPid");
                Assert(JdpaintPathDiscovery.PathsEqual(tstB, JdpaintPathDiscovery.ResolveToolLibForPid(4242)), "ResolveToolLibForPid");
                AssertEqual("", JdpaintPathDiscovery.ResolveMthForPid(9999), "ResolveMthForPid unknown");

                string vsMapped = JdpaintPathDiscovery.MapToVirtualStorePath(@"D:\MyJD\tool\Method.mth");
                Assert(vsMapped.IndexOf("VirtualStore", StringComparison.OrdinalIgnoreCase) >= 0, "MapToVirtualStorePath contains VirtualStore");
                AssertEqual("", JdpaintPathDiscovery.MapToVirtualStorePath(vsMapped), "MapToVirtualStorePath skips already-virtualstore");

                JdpaintPathDiscovery.ActiveRunningExePath = exeB;
                JdpaintPathDiscovery.RunningExePathsProvider = delegate
                {
                    List<string> exes = new List<string>();
                    exes.Add(exeA);
                    exes.Add(exeB);
                    return exes;
                };

                List<string> mthCands = MethodLibrary.GetMthCandidates(null);
                Assert(mthCands.Count > 0, "GetMthCandidates non-empty");
                Assert(JdpaintPathDiscovery.PathsEqual(mthB, mthCands[0]), "active running exe Method.mth ranked first");

                List<string> tstCands = ToolLibraryReader.ToolLibraryCandidates();
                Assert(tstCands.Count > 0, "ToolLibraryCandidates non-empty");
                Assert(JdpaintPathDiscovery.PathsEqual(tstB, tstCands[0]), "active running exe ToolLib.tst ranked first");
            }
            finally
            {
                ToolLibraryReader.SavedMthPathOverride = null;
                ToolLibraryReader.SavedToolLibraryPathOverride = null;
                ResetPathDiscoveryProviders();
            }
        }

        private static void TestPathDiscoveryFollowDecisionStateMachine()
        {
            string exe1 = @"D:\JD1\JDPaint.exe";
            string mth1 = @"D:\JD1\tool\Method.mth";
            string tst1 = @"D:\JD1\tool\ToolLib.tst";
            string exe2 = @"E:\JD2\JDPaint.exe";
            string mth2 = @"E:\JD2\tool\Method.mth";
            string tst2 = @"E:\JD2\tool\ToolLib.tst";

            RunningJdpaintFollowDecision dNone = JdpaintPathDiscovery.EvaluateRunningFollow(
                "", exe1, mth1, "", tst1, "");
            AssertEqual("no_running_jdpaint", dNone.Reason, "no running reason");
            Assert(!dNone.ShouldSwitchMth && !dNone.ShouldSwitchToolLib, "no running no switch");
            Assert(!dNone.ClearManualPin, "no running keeps pin");

            RunningJdpaintFollowDecision dFirst = JdpaintPathDiscovery.EvaluateRunningFollow(
                exe1, "", @"C:\Old\Method.mth", mth1, @"C:\Old\ToolLib.tst", tst1);
            AssertEqual("follow_switch", dFirst.Reason, "first follow reason");
            Assert(dFirst.ShouldSwitchMth && dFirst.ShouldSwitchToolLib, "first follow switches both");
            Assert(!dFirst.ClearManualPin, "first follow no clear");

            RunningJdpaintFollowDecision dAligned = JdpaintPathDiscovery.EvaluateRunningFollow(
                exe1, "", @"d:\jd1\tool\method.mth", mth1, @"d:\jd1\tool\toollib.tst", tst1);
            AssertEqual("already_aligned", dAligned.Reason, "already aligned reason");
            Assert(!dAligned.ShouldSwitchMth && !dAligned.ShouldSwitchToolLib, "already aligned no switch");

            RunningJdpaintFollowDecision dPinned = JdpaintPathDiscovery.EvaluateRunningFollow(
                exe1, @"d:\jd1\jdpaint.exe", @"C:\Manual\Method.mth", mth1, @"C:\Manual\ToolLib.tst", tst1);
            AssertEqual("manual_pinned_same_exe", dPinned.Reason, "manual pin same exe reason");
            Assert(!dPinned.ShouldSwitchMth && !dPinned.ShouldSwitchToolLib, "manual pin blocks overwrite");
            Assert(!dPinned.ClearManualPin, "manual pin retained");

            RunningJdpaintFollowDecision dSwitchExe = JdpaintPathDiscovery.EvaluateRunningFollow(
                exe2, exe1, @"C:\Manual\Method.mth", mth2, @"C:\Manual\ToolLib.tst", tst2);
            AssertEqual("follow_switch", dSwitchExe.Reason, "switch exe reason");
            Assert(dSwitchExe.ClearManualPin, "switch exe clears manual pin");
            AssertEqual("", dSwitchExe.NextManualPinnedExePath, "switch exe resets next pin");
            Assert(dSwitchExe.ShouldSwitchMth && dSwitchExe.ShouldSwitchToolLib, "switch exe switches both");
        }

        private static void TestPathDiscoveryRegistryAndShortcutHooks(string fixtureDir)
        {
            string hookRoot = Path.Combine(fixtureDir, "pd_hooks");
            string regDir = Path.Combine(hookRoot, "reg_jd");
            string muiDir = Path.Combine(hookRoot, "mui_jd");
            string lnkDir = Path.Combine(hookRoot, "lnk_jd");
            string regToolDir = Path.Combine(regDir, "tool");
            string muiToolDir = Path.Combine(muiDir, "tool");
            string lnkToolDir = Path.Combine(lnkDir, "tool");
            Directory.CreateDirectory(regToolDir);
            Directory.CreateDirectory(muiToolDir);
            Directory.CreateDirectory(lnkToolDir);

            string sampleMth = CreateSampleMth(fixtureDir);
            string goodTst = CreateGoodTst(fixtureDir);
            string regMth = Path.Combine(regToolDir, "Method.mth");
            string regTst = Path.Combine(regToolDir, "ToolLib.tst");
            string muiMth = Path.Combine(muiToolDir, "Method.mth");
            string muiTst = Path.Combine(muiToolDir, "ToolLib.tst");
            string lnkMth = Path.Combine(lnkToolDir, "Method.mth");
            string lnkTst = Path.Combine(lnkToolDir, "ToolLib.tst");
            File.Copy(sampleMth, regMth, true);
            File.Copy(goodTst, regTst, true);
            File.Copy(sampleMth, muiMth, true);
            File.Copy(goodTst, muiTst, true);
            File.Copy(sampleMth, lnkMth, true);
            File.Copy(goodTst, lnkTst, true);

            string regExe = Path.Combine(regDir, "JDPaint.exe");
            string muiExe = Path.Combine(muiDir, "JDPaint.exe");
            string lnkExe = Path.Combine(lnkDir, "JDPaint.exe");
            try
            {
                ResetPathDiscoveryProviders();
                JdpaintPathDiscovery.FixedDriveRootsProvider = EmptyPathList;
                JdpaintPathDiscovery.RunningExePathsProvider = EmptyPathList;
                JdpaintPathDiscovery.RegistryHintPathsProvider = delegate
                {
                    List<string> hints = new List<string>();
                    hints.Add("\"" + regExe + "\" \"%1\"");
                    hints.Add(muiExe + ".FriendlyAppName");
                    return hints;
                };
                JdpaintPathDiscovery.ShortcutHintPathsProvider = delegate
                {
                    List<string> hints = new List<string>();
                    hints.Add(lnkExe);
                    return hints;
                };

                List<string> foundMth = JdpaintPathDiscovery.DiscoverAutoResourcePaths("Method.mth", false);
                List<string> foundTst = JdpaintPathDiscovery.DiscoverAutoResourcePaths("ToolLib.tst", false);
                Assert(ListContainsPath(foundMth, regMth), "registry quoted cmd Method.mth discovered");
                Assert(ListContainsPath(foundMth, muiMth), "registry MuiCache Method.mth discovered");
                Assert(ListContainsPath(foundMth, lnkMth), "shortcut hook Method.mth discovered");
                Assert(ListContainsPath(foundTst, regTst), "registry quoted cmd ToolLib.tst discovered");
                Assert(ListContainsPath(foundTst, muiTst), "registry MuiCache ToolLib.tst discovered");
                Assert(ListContainsPath(foundTst, lnkTst), "shortcut hook ToolLib.tst discovered");
            }
            finally
            {
                ResetPathDiscoveryProviders();
            }
        }

        private static void TestMethodLibraryIgnoreSavedMth(string fixtureDir)
        {
            string savedDir = Path.Combine(fixtureDir, "ignore_saved_mth");
            string otherDir = Path.Combine(savedDir, "other");
            Directory.CreateDirectory(otherDir);
            string savedMth = Path.Combine(savedDir, "saved.mth");
            string autoMth = Path.Combine(otherDir, "Method.mth");
            string sampleMth = CreateSampleMth(fixtureDir);
            File.Copy(sampleMth, savedMth, true);
            File.Copy(sampleMth, autoMth, true);
            string exePath = Path.Combine(otherDir, "JDPaint.exe");
            WriteBytes(exePath, new byte[] { 0x4D, 0x5A });

            ToolLibraryReader.SavedMthPathOverride = delegate { return savedMth; };
            try
            {
                ResetPathDiscoveryProviders();
                JdpaintPathDiscovery.RegistryHintPathsProvider = EmptyPathList;
                JdpaintPathDiscovery.ShortcutHintPathsProvider = EmptyPathList;
                JdpaintPathDiscovery.FixedDriveRootsProvider = EmptyPathList;
                JdpaintPathDiscovery.ActiveRunningExePath = exePath;
                JdpaintPathDiscovery.RunningExePathsProvider = delegate
                {
                    List<string> list = new List<string>();
                    list.Add(exePath);
                    return list;
                };

                List<string> withSaved = MethodLibrary.GetMthCandidates(null, false, false);
                Assert(withSaved.Count > 0 && JdpaintPathDiscovery.PathsEqual(savedMth, withSaved[0]),
                    "ignoreSavedMth=false keeps saved path first");

                List<string> withoutSaved = MethodLibrary.GetMthCandidates(null, false, true);
                Assert(!ListContainsPath(withoutSaved, savedMth),
                    "ignoreSavedMth=true excludes saved path");
                Assert(withoutSaved.Count > 0 && JdpaintPathDiscovery.PathsEqual(autoMth, withoutSaved[0]),
                    "ignoreSavedMth=true ranks running exe Method.mth first");
            }
            finally
            {
                ToolLibraryReader.SavedMthPathOverride = null;
                ResetPathDiscoveryProviders();
            }
        }

        private static void TestPathDiscoveryGbkTrailPipeAndMalformedLnk()
        {
            byte[] clsid = new byte[] { 0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46 };
            byte[] header = new byte[76];
            WriteInt32LE(header, 0, 0x4C);
            Array.Copy(clsid, 0, header, 4, clsid.Length);

            // Build ANSI path D:\<GBK lead 0x81, trail 0x7C '|' >\JDPaint\JDPaint.exe\0
            byte[] prefix = Encoding.ASCII.GetBytes(@"D:\");
            byte[] gbkPipeChar = new byte[] { 0x81, 0x7C };
            byte[] suffix = Encoding.ASCII.GetBytes(@"\JDPaint\JDPaint.exe");
            byte[] payload = new byte[prefix.Length + gbkPipeChar.Length + suffix.Length + 1];
            Array.Copy(prefix, 0, payload, 0, prefix.Length);
            Array.Copy(gbkPipeChar, 0, payload, prefix.Length, gbkPipeChar.Length);
            Array.Copy(suffix, 0, payload, prefix.Length + gbkPipeChar.Length, suffix.Length);
            byte[] lnkGbk = new byte[header.Length + payload.Length];
            Array.Copy(header, 0, lnkGbk, 0, header.Length);
            Array.Copy(payload, 0, lnkGbk, header.Length, payload.Length);
            string parsedGbk = JdpaintPathDiscovery.TryParseLnkTarget(lnkGbk);
            Assert(parsedGbk.EndsWith(@"\JDPaint\JDPaint.exe", StringComparison.OrdinalIgnoreCase),
                "GBK trail byte 0x7C must not truncate path: actual=" + parsedGbk);

            // Malformed LinkItemIDList truncated length
            byte[] badItemId = new byte[78];
            WriteInt32LE(badItemId, 0, 0x4C);
            Array.Copy(clsid, 0, badItemId, 4, clsid.Length);
            WriteInt32LE(badItemId, 0x14, 0x01);
            badItemId[76] = 0xFF;
            badItemId[77] = 0x7F;
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(badItemId), "malformed LinkItemIDList does not throw");

            // Malformed LinkInfo negative/huge offsets
            byte[] badInfo = new byte[76 + 36];
            WriteInt32LE(badInfo, 0, 0x4C);
            Array.Copy(clsid, 0, badInfo, 4, clsid.Length);
            WriteInt32LE(badInfo, 0x14, 0x02);
            WriteInt32LE(badInfo, 76, 36);
            WriteInt32LE(badInfo, 80, 0x24);
            WriteInt32LE(badInfo, 84, 0x01);
            WriteInt32LE(badInfo, 92, -5);
            WriteInt32LE(badInfo, 100, 999999);
            WriteInt32LE(badInfo, 104, 999999);
            WriteInt32LE(badInfo, 108, -10);
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(badInfo), "malformed LinkInfo offsets do not throw");

            // Truncated LinkInfo header (< 28 bytes remaining)
            byte[] truncInfo = new byte[76 + 10];
            WriteInt32LE(truncInfo, 0, 0x4C);
            Array.Copy(clsid, 0, truncInfo, 4, clsid.Length);
            WriteInt32LE(truncInfo, 0x14, 0x02);
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(truncInfo), "truncated LinkInfo does not throw");

            // Malformed LinkInfo trailing GBK lead byte at end of buffer
            byte[] tailLead = new byte[header.Length + prefix.Length + 1];
            Array.Copy(header, 0, tailLead, 0, header.Length);
            Array.Copy(prefix, 0, tailLead, header.Length, prefix.Length);
            tailLead[tailLead.Length - 1] = 0x81;
            AssertEqual("", JdpaintPathDiscovery.TryParseLnkTarget(tailLead), "trailing GBK lead byte does not throw");
        }

        private static void TestPathDiscoveryNonSystemDriveFirst()
        {
            string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Trim().TrimEnd('\\', '/');
            if (sysDrive.Length == 0) sysDrive = "C:";
            string sysRoot = sysDrive + @"\";
            List<string> input = new List<string>(new string[] { sysRoot, @"D:\", @"E:\" });
            List<string> ordered = JdpaintPathDiscovery.OrderRootsNonSystemFirst(input);
            AssertEqual(3, ordered.Count, "ordered root count");
            AssertEqual(@"D:\", ordered[0], "first non-system drive before system drive");
            AssertEqual(@"E:\", ordered[1], "second non-system drive before system drive");
            AssertEqual(sysRoot, ordered[2], "system drive placed last");
        }
    }
}
