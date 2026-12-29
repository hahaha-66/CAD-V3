using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace PureCS.Jdpaint
{
    /// <summary>
    /// Template choice extraction and 4-page binary/heuristic parameter decoding.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/method_library.py:430-972.
    /// </summary>
    public static partial class MethodLibrary
    {
        private static readonly Regex TemplateAngleRegex = new Regex(
            @"\((\d+(?:\.\d+)?)[度deg]?\)",
            RegexOptions.Compiled | RegexOptions.ECMAScript);

        private static readonly Regex TemplateNumbersRegex = new Regex(
            @"\d+(?:\.\d+)?",
            RegexOptions.Compiled | RegexOptions.ECMAScript);

        // V2 Source: src/jdpaint_samecolor/method_library.py:430-433 (read_mth_template_choices)
        public static List<MthTemplateChoice> ReadMthTemplateChoices(
            IList<string> candidates,
            JdpaintLogCallback logger)
        {
            return ReadMthTemplateChoicesWithPath(candidates, logger).Choices;
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:436-479 (read_mth_template_choices_with_path)
        public static MthChoicesResult ReadMthTemplateChoicesWithPath(
            IList<string> candidates,
            JdpaintLogCallback logger)
        {
            List<MthTemplateChoice> choices = new List<MthTemplateChoice>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            string hitPath = "";
            if (candidates == null)
            {
                return new MthChoicesResult(choices, hitPath);
            }

            for (int c = 0; c < candidates.Count; c++)
            {
                string cp = candidates[c];
                if (string.IsNullOrEmpty(cp) || !File.Exists(cp))
                {
                    continue;
                }
                try
                {
                    List<MthMethodRecord> rows = ReadMthMethodsCached(cp);
                    Dictionary<string, int> groupCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        MthMethodRecord r = rows[i];
                        if (r.MethodName == "默认轮廓切割")
                        {
                            continue;
                        }
                        int existingCount;
                        groupCounts.TryGetValue(r.GroupName, out existingCount);
                        groupCounts[r.GroupName] = existingCount + 1;
                    }
                    for (int i = 0; i < rows.Count; i++)
                    {
                        string name = rows[i].GroupName;
                        string method = rows[i].MethodName;
                        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(method))
                        {
                            continue;
                        }
                        if (name == "默认轮廓切割" || method == "默认轮廓切割")
                        {
                            continue;
                        }
                        int gCount;
                        groupCounts.TryGetValue(name, out gCount);
                        string label;
                        if (IsGenericGroup(name) && !string.IsNullOrEmpty(method))
                        {
                            label = method;
                        }
                        else if (gCount > 1 && !string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(method))
                        {
                            label = name + " / " + method;
                        }
                        else if (!string.IsNullOrEmpty(name))
                        {
                            label = name;
                        }
                        else
                        {
                            label = method;
                        }
                        if (!string.IsNullOrEmpty(label) && !seen.ContainsKey(label) && label != "默认轮廓切割")
                        {
                            seen[label] = true;
                            string groupOrLabel = !string.IsNullOrEmpty(name) ? name : label;
                            string methodOrLabel = !string.IsNullOrEmpty(method) ? method : label;
                            string methodPath = (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(method))
                                ? (name + " / " + method)
                                : label;
                            choices.Add(new MthTemplateChoice(
                                label,
                                groupOrLabel,
                                groupOrLabel,
                                methodOrLabel,
                                methodPath));
                        }
                    }
                    if (choices.Count > 0)
                    {
                        hitPath = cp;
                        break;
                    }
                }
                catch (Exception err)
                {
                    SafeLog(logger, "读取精雕模板库 Method.mth 失败（" + cp + "）：" + err.Message);
                }
            }
            return new MthChoicesResult(choices, hitPath);
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:482-496 (parse_native_template_details)
        public static TemplateDetailResult ParseNativeTemplateDetails(
            string templateName,
            IList<string> candidates,
            ToolLibrary library,
            Scheme scheme,
            JdpaintLogCallback logger,
            bool preferCalibrated)
        {
            return ParseNativeTemplateDetailsWithSource(
                templateName, candidates, library, scheme, logger, preferCalibrated);
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:499-972 (parse_native_template_details_with_source)
        public static TemplateDetailResult ParseNativeTemplateDetailsWithSource(
            string templateName,
            IList<string> candidates,
            ToolLibrary library,
            Scheme scheme,
            JdpaintLogCallback logger,
            bool preferCalibrated)
        {
            if (string.IsNullOrEmpty(templateName))
            {
                return new TemplateDetailResult(new List<TemplateDetailGroup>(), "", 0.0, "", "");
            }

            string targetNorm = NormalizeTemplateName(templateName);
            byte[] recData = null;
            string matchedMthPath = "";
            double matchedMthMtime = 0.0;
            string firstExistingMth = "";

            if (candidates != null)
            {
                for (int c = 0; c < candidates.Count; c++)
                {
                    if (!string.IsNullOrEmpty(candidates[c]) && File.Exists(candidates[c]))
                    {
                        firstExistingMth = candidates[c];
                        break;
                    }
                }
            }

            if (preferCalibrated)
            {
                CalibratedDetailsResult earlyCal = LoadCalibratedTemplateDetails(templateName, firstExistingMth);
                if (earlyCal.Groups != null && earlyCal.Groups.Count > 0)
                {
                    double earlyMtime = string.IsNullOrEmpty(firstExistingMth)
                        ? 0.0
                        : ToolLibraryReader.GetFileMtimeUnix(firstExistingMth);
                    return new TemplateDetailResult(
                        earlyCal.Groups, firstExistingMth, earlyMtime, "calibrated", earlyCal.CalibratedAt);
                }
            }

            if (candidates != null)
            {
                for (int c = 0; c < candidates.Count; c++)
                {
                    string cp = candidates[c];
                    if (string.IsNullOrEmpty(cp) || !File.Exists(cp))
                    {
                        continue;
                    }
                    try
                    {
                        List<MthMethodRecord> allRows = ReadMthMethodsCached(cp);
                        List<MthMethodRecord> rows = new List<MthMethodRecord>();
                        for (int i = 0; i < allRows.Count; i++)
                        {
                            if (allRows[i].MethodName != "默认轮廓切割" &&
                                allRows[i].GroupName != "默认轮廓切割")
                            {
                                rows.Add(allRows[i]);
                            }
                        }

                        List<byte[]> gmHits = new List<byte[]>();
                        for (int i = 0; i < rows.Count; i++)
                        {
                            string n1 = NormalizeTemplateName(rows[i].GroupName + " / " + rows[i].MethodName);
                            string n2 = NormalizeTemplateName(rows[i].GroupName + "/" + rows[i].MethodName);
                            if (n1 == targetNorm || n2 == targetNorm)
                            {
                                gmHits.Add(rows[i].RawBytes);
                            }
                        }
                        if (gmHits.Count == 1)
                        {
                            recData = gmHits[0];
                        }
                        else if (gmHits.Count == 0)
                        {
                            List<byte[]> grpHits = new List<byte[]>();
                            for (int i = 0; i < rows.Count; i++)
                            {
                                if (NormalizeTemplateName(rows[i].GroupName) == targetNorm)
                                {
                                    grpHits.Add(rows[i].RawBytes);
                                }
                            }
                            if (grpHits.Count == 1)
                            {
                                recData = grpHits[0];
                            }
                            else if (grpHits.Count == 0)
                            {
                                List<byte[]> mHits = new List<byte[]>();
                                for (int i = 0; i < rows.Count; i++)
                                {
                                    if (NormalizeTemplateName(rows[i].MethodName) == targetNorm)
                                    {
                                        mHits.Add(rows[i].RawBytes);
                                    }
                                }
                                if (mHits.Count == 1)
                                {
                                    recData = mHits[0];
                                }
                            }
                        }

                        if (recData != null)
                        {
                            matchedMthPath = cp;
                            matchedMthMtime = ToolLibraryReader.GetFileMtimeUnix(cp);
                            break;
                        }
                    }
                    catch (Exception err)
                    {
                        SafeLog(logger, "解析 Method.mth 列表失败（" + cp + "）：" + err.Message);
                    }
                }
            }

            if (preferCalibrated &&
                !string.IsNullOrEmpty(matchedMthPath) &&
                !string.Equals(matchedMthPath, firstExistingMth, StringComparison.OrdinalIgnoreCase))
            {
                CalibratedDetailsResult cal = LoadCalibratedTemplateDetails(templateName, matchedMthPath);
                if (cal.Groups != null && cal.Groups.Count > 0)
                {
                    return new TemplateDetailResult(
                        cal.Groups, matchedMthPath, matchedMthMtime, "calibrated", cal.CalibratedAt);
                }
            }

            string methodName = "";
            string category = "";
            string toolRaw = "";
            double shankRaw = 0.0;
            double cutDRaw = 0.0;
            double tipD = 0.0;
            double taperA = 0.0;
            double cornerR = 0.0;
            double stepover = 0.0;
            double pathSpacingVal = 0.5;
            double angle = 0.0;
            double surfaceHeightVal = 0.0;
            double depth = 0.0;
            bool depthDecoded = false;
            double sideA = 0.0;
            double allowanceVal = 0.0;
            double cutDepth = 0.0;
            double slotDepth = 0.0;
            int spindleSpeedVal = 16000;
            double precisionVal = 0.01;

            string radiusCompText = "向外偏移";
            bool? defineCompFlag = false;
            double? compValueVal = 0.0;
            bool? retainCurveHeightFlag = false;
            bool? cutFromBottomFlag = false;
            string approachMethodText = "圆弧";
            string cuttingDirectionText = "逆铣优先";
            string machiningOrderText = "区域优先";
            string rampingModeText = "关闭";
            string approachStyleText = "圆弧相切";
            double approachLineLen = 2.0;
            double approachArcRad = 3.0;
            double approachArcAng = 90.0;
            string approachFailureText = "缩短进刀长度";
            string approachPositionText = "左上角";
            double feedSpeedVal = 6.0;
            double rampingAngleVal = 0.5;

            if (recData != null && recData.Length >= MTH_METHOD_SIZE)
            {
                try
                {
                    methodName = DecodeGbkZ(recData, 0, 60);
                    category = DecodeGbkZ(recData, 60, 100);
                    toolRaw = DecodeGbkZ(recData, 160, 60);

                    double vShank = BitConverter.ToDouble(recData, 232);
                    if (vShank > 0.0 && vShank < 1000.0) shankRaw = vShank;
                    double vCutd = BitConverter.ToDouble(recData, 240);
                    if (vCutd > 0.0 && vCutd < 1000.0) cutDRaw = vCutd;
                    double vTip = BitConverter.ToDouble(recData, 248);
                    if (vTip >= 0.0 && vTip < 1000.0) tipD = vTip;
                    double vTaper = BitConverter.ToDouble(recData, 256);
                    if (vTaper >= 0.0 && vTaper <= 90.0) taperA = vTaper;
                    double vCorner = BitConverter.ToDouble(recData, 264);
                    if (vCorner >= 0.0 && vCorner < 1000.0) cornerR = vCorner;

                    double vTop = BitConverter.ToDouble(recData, 312);
                    if (IsFinite(vTop) && vTop > -100000.0 && vTop < 100000.0) surfaceHeightVal = vTop;
                    double vDepth = BitConverter.ToDouble(recData, 320);
                    if (IsFinite(vDepth) && vDepth > -100000.0 && vDepth < 100000.0)
                    {
                        depth = vDepth;
                        depthDecoded = true;
                    }
                    double vAllow = BitConverter.ToDouble(recData, 336);
                    if (IsFinite(vAllow) && vAllow > -10000.0 && vAllow < 10000.0) allowanceVal = vAllow;
                    double vSideA = BitConverter.ToDouble(recData, 352);
                    if (IsFinite(vSideA) && vSideA >= -90.0 && vSideA <= 90.0) sideA = vSideA;

                    int vSpindle = BitConverter.ToInt32(recData, 460);
                    if (vSpindle >= 0 && vSpindle <= 200000) spindleSpeedVal = vSpindle;
                    double vFeed = BitConverter.ToDouble(recData, 464);
                    if (IsFinite(vFeed) && vFeed >= 0.0 && vFeed < 100000.0) feedSpeedVal = vFeed;

                    double vPrec = BitConverter.ToDouble(recData, 560);
                    if (vPrec >= 0.0001 && vPrec <= 10.0) precisionVal = vPrec;

                    int amCode = BitConverter.ToInt32(recData, 576);
                    if (amCode == 0) approachMethodText = "直线";
                    else if (amCode == 1) approachMethodText = "圆弧";

                    int dirCode = BitConverter.ToInt32(recData, 632);
                    if (dirCode == 0) cuttingDirectionText = "逆铣优先";
                    else if (dirCode == 1) cuttingDirectionText = "顺铣优先";

                    int ordCode = BitConverter.ToInt32(recData, 640);
                    if (ordCode == 0) machiningOrderText = "区域优先";
                    else if (ordCode == 1) machiningOrderText = "高度优先";

                    double vCutD = BitConverter.ToDouble(recData, 744);
                    if (IsFinite(vCutD) && vCutD >= 0.0 && vCutD < 10000.0)
                    {
                        cutDepth = vCutD;
                    }
                    double vSlot = BitConverter.ToDouble(recData, 784);
                    if (IsFinite(vSlot) && vSlot >= 0.0 && vSlot < 10000.0)
                    {
                        slotDepth = vSlot;
                    }
                    double vSpacing = BitConverter.ToDouble(recData, 976);
                    if (IsFinite(vSpacing) && vSpacing > 0.0 && vSpacing < 1000.0)
                    {
                        pathSpacingVal = vSpacing;
                        stepover = vSpacing;
                    }
                    else
                    {
                        double vSpFb = BitConverter.ToDouble(recData, 544);
                        if (IsFinite(vSpFb) && vSpFb > 0.0 && vSpFb < 1000.0)
                        {
                            pathSpacingVal = vSpFb;
                            stepover = vSpFb;
                        }
                        else if (IsFinite(vSpacing) && vSpacing >= 0.0 && vSpacing < 1000.0)
                        {
                            pathSpacingVal = vSpacing;
                            stepover = vSpacing;
                        }
                    }

                    int styleCode = BitConverter.ToInt32(recData, 808);
                    string mappedStyle = MapApproachStyle(styleCode);
                    if (mappedStyle != null)
                    {
                        approachStyleText = mappedStyle;
                        rampingModeText = mappedStyle;
                    }

                    double vLine = BitConverter.ToDouble(recData, 816);
                    if (vLine >= 0.0 && vLine < 10000.0) approachLineLen = vLine;
                    double vRad = BitConverter.ToDouble(recData, 824);
                    if (vRad >= 0.0 && vRad < 10000.0) approachArcRad = vRad;
                    double vAng = BitConverter.ToDouble(recData, 832);
                    if (vAng >= 0.0 && vAng <= 360.0) approachArcAng = vAng;

                    int posCode = BitConverter.ToInt32(recData, 840);
                    string mappedPos = MapApproachPosition(posCode);
                    if (mappedPos != null) approachPositionText = mappedPos;

                    int failCode = BitConverter.ToInt32(recData, 872);
                    string mappedFail = MapApproachFailure(failCode);
                    if (mappedFail != null) approachFailureText = mappedFail;

                    double vRampA = BitConverter.ToDouble(recData, 912);
                    if (vRampA >= 0.0 && vRampA <= 90.0) rampingAngleVal = vRampA;

                    int methodType = BitConverter.ToInt32(recData, 1080);
                    if (methodType == 3)
                    {
                        int cFlags = BitConverter.ToInt32(recData, 1088);
                        defineCompFlag = (cFlags & 0x01) != 0;
                        cutFromBottomFlag = (cFlags & 0x10) != 0;
                        retainCurveHeightFlag = (cFlags & 0x20) != 0;
                        int rcCode = BitConverter.ToInt32(recData, 1092);
                        if (rcCode == 0) radiusCompText = "向外偏移";
                        else if (rcCode == 1) radiusCompText = "向内偏移";
                        else if (rcCode == 2) radiusCompText = "关闭";
                        double vComp = BitConverter.ToDouble(recData, 1096);
                        if (IsFinite(vComp) && vComp > -1000.0 && vComp < 1000.0) compValueVal = vComp;
                    }
                    else
                    {
                        radiusCompText = "-";
                        defineCompFlag = null;
                        compValueVal = null;
                        retainCurveHeightFlag = null;
                        cutFromBottomFlag = null;
                    }

                    double vSurfAng = BitConverter.ToDouble(recData, 1136);
                    if (vSurfAng >= 0.0 && vSurfAng <= 360.0) angle = vSurfAng;
                }
                catch (Exception err)
                {
                    SafeLog(logger, "解码 Method.mth 记录失败（模板=" + templateName + "）：" + err.Message);
                }
            }

            if (recData == null)
            {
                Match mAng = TemplateAngleRegex.Match(templateName);
                if (mAng.Success)
                {
                    double parsedAngle;
                    if (double.TryParse(mAng.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedAngle))
                    {
                        angle = parsedAngle;
                    }
                }
                MatchCollection mParts = TemplateNumbersRegex.Matches(templateName);
                if ((tipD <= 0.0 || tipD > 100.0) && mParts.Count >= 2)
                {
                    double p0, p1;
                    if (double.TryParse(mParts[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out p0) &&
                        double.TryParse(mParts[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out p1))
                    {
                        taperA = p0;
                        tipD = p1 >= 10.0 ? (p1 / 100.0) : p1;
                    }
                }
                if ((stepover <= 0.0 || stepover > 50.0) && mParts.Count >= 3)
                {
                    double p2;
                    if (double.TryParse(mParts[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out p2))
                    {
                        stepover = p2;
                    }
                }
                if (IsAllAsciiDigits(templateName))
                {
                    double val;
                    if (double.TryParse(templateName, NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val <= 45.0)
                    {
                        sideA = val;
                    }
                }
            }

            bool isSurface =
                (category.IndexOf("曲面", StringComparison.Ordinal) >= 0 ||
                 methodName.IndexOf("截线", StringComparison.Ordinal) >= 0 ||
                 methodName.IndexOf("曲面", StringComparison.Ordinal) >= 0) &&
                !(methodName.IndexOf("轮廓", StringComparison.Ordinal) >= 0 ||
                  category.IndexOf("轮廓", StringComparison.Ordinal) >= 0 ||
                  methodName.IndexOf("切割", StringComparison.Ordinal) >= 0);

            string toolGroup = "平底刀";
            string toolClean = toolRaw;
            if (toolRaw.StartsWith("[", StringComparison.Ordinal) && toolRaw.IndexOf(']') >= 0)
            {
                int bracketIdx = toolRaw.IndexOf(']');
                string typeStr = toolRaw.Substring(1, bracketIdx - 1);
                if (typeStr.Length > 0)
                {
                    toolGroup = typeStr + (typeStr.EndsWith("刀", StringComparison.Ordinal) ? "" : "刀");
                }
            }
            if (string.IsNullOrEmpty(toolClean))
            {
                if (isSurface)
                {
                    toolClean = "[锥度平底]JD-" +
                        JdpaintParameters.FormatNumber(taperA > 0 ? taperA : 15.0) + "-" +
                        JdpaintParameters.FormatNumber(tipD > 0 ? tipD : 0.4);
                    toolGroup = "锥度平底刀";
                }
                else
                {
                    toolClean = "[平底]JD-4.00";
                    toolGroup = "平底刀";
                }
            }

            string resolvedGroup;
            Tool realTool = ToolLibraryReader.FindToolInLibrary(
                library, toolGroup, toolClean, logger, out resolvedGroup);
            toolGroup = resolvedGroup;

            double shank = shankRaw > 0 ? shankRaw : 20.0;
            double cutD = cutDRaw > 0 ? cutDRaw : 4.0;
            if (realTool != null)
            {
                if (shankRaw <= 0) shank = realTool.ShankDiameter;
                if (cutDRaw <= 0) cutD = realTool.CuttingDiameter;
                if (realTool.TipDiameter > 0 && tipD <= 0) tipD = realTool.TipDiameter;
                if (realTool.TaperAngle > 0 && taperA <= 0) taperA = realTool.TaperAngle;
                if (realTool.CornerRadius > 0 && cornerR <= 0) cornerR = realTool.CornerRadius;
            }
            else if (cutDRaw <= 0)
            {
                Match mDia = TemplateNumbersRegex.Match(toolClean);
                if (mDia.Success)
                {
                    double parsedDia;
                    if (double.TryParse(mDia.Groups[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedDia))
                    {
                        cutD = parsedDia;
                    }
                }
            }

            if (recData == null)
            {
                if (slotDepth <= 0.0) slotDepth = 1.0;
                if (cutDepth <= 0.0) cutDepth = depth > 0 ? depth : 1.0;
            }

            Scheme useScheme = recData == null ? scheme : null;
            string sourceKind;
            if (recData != null)
            {
                sourceKind = "mth";
            }
            else if (useScheme != null)
            {
                sourceKind = "scheme";
            }
            else
            {
                sourceKind = "heuristic";
            }

            List<TemplateDetailGroup> groups = new List<TemplateDetailGroup>();
            if (isSurface)
            {
                groups.Add(new TemplateDetailGroup("1 模板概要", new KeyValuePair<string, string>[]
                {
                    Kv("模板名称", templateName),
                    Kv("加工类别", !string.IsNullOrEmpty(category) ? category : "曲面精加工: 精修曲面模型"),
                    Kv("加工方法", !string.IsNullOrEmpty(methodName) ? methodName : "平行截线(精)"),
                    Kv("调用方式", "直调精雕已有路径模板")
                }, 2));
                groups.Add(new TemplateDetailGroup("2 刀具参数", new KeyValuePair<string, string>[]
                {
                    Kv("刀具组", toolGroup),
                    Kv("刀具", toolClean),
                    Kv("刀尖直径", Mm(tipD > 0 ? tipD : 0.4)),
                    Kv("锥度半角", Deg(taperA > 0 ? taperA : 15.0))
                }, 2));
                groups.Add(new TemplateDetailGroup("3 工艺与加工参数", new KeyValuePair<string, string>[]
                {
                    Kv("切削行距", Mm(stepover > 0 ? stepover : 0.15)),
                    Kv("加工角度", Deg(angle)),
                    Kv("走刀方向", cuttingDirectionText),
                    Kv("加工精度", Mm(precisionVal))
                }, 2));
            }
            else
            {
                groups.Add(new TemplateDetailGroup("1 轮廓切割", new KeyValuePair<string, string>[]
                {
                    Kv("半径补偿", useScheme != null ? useScheme.Contour.RadiusCompensation : radiusCompText),
                    Kv("表面高度", useScheme != null ? Mm(useScheme.Contour.SurfaceHeight) : Mm(surfaceHeightVal)),
                    Kv("加工深度", useScheme != null ? Mm(useScheme.Contour.MachiningDepth) : Mm((depthDecoded || depth > 0) ? depth : 25.0)),
                    Kv("侧面角度", useScheme != null ? Deg(useScheme.Contour.SideAngle) : Deg(sideA)),
                    Kv("加工余量", useScheme != null ? Mm(useScheme.Contour.Allowance) : Mm(allowanceVal))
                }, 2));
                groups.Add(new TemplateDetailGroup("2 刀具参数", new KeyValuePair<string, string>[]
                {
                    Kv("刀具组", useScheme != null ? useScheme.Tool.GroupName : toolGroup),
                    Kv("刀具", useScheme != null ? useScheme.Tool.ToolName : toolClean),
                    Kv("刀具类型", realTool != null ? realTool.Group : (!string.IsNullOrEmpty(toolGroup) ? toolGroup : "-")),
                    Kv("名义直径", (realTool != null && shankRaw <= 0) ? Mm(realTool.ShankDiameter) : Mm(shank)),
                    Kv("切削直径", (realTool != null && cutDRaw <= 0) ? Mm(realTool.CuttingDiameter) : Mm(cutD)),
                    Kv("刀尖直径", (realTool != null && recData == null) ? Mm(realTool.TipDiameter) : Mm(tipD)),
                    Kv("锥度角", (realTool != null && recData == null) ? Deg(realTool.TaperAngle) : Deg(taperA)),
                    Kv("圆角半径", (realTool != null && recData == null) ? Mm(realTool.CornerRadius) : Mm(cornerR)),
                    Kv("逼近方式", useScheme != null ? useScheme.Tool.ApproachMethod : approachMethodText),
                    Kv("加工精度", useScheme != null ? Mm(useScheme.Tool.MachiningPrecision) : Mm(precisionVal)),
                    Kv("走刀方向", useScheme != null ? useScheme.Tool.CuttingDirection : cuttingDirectionText),
                    Kv("加工顺序", useScheme != null ? useScheme.Tool.MachiningOrder : machiningOrderText)
                }, 2));
                groups.Add(new TemplateDetailGroup("3 切削用量", new KeyValuePair<string, string>[]
                {
                    Kv("主轴转速", useScheme != null
                        ? (JdpaintParameters.FormatNumber(useScheme.Cutting.SpindleSpeed) + " r/min")
                        : (JdpaintParameters.FormatNumber(spindleSpeedVal) + " r/min")),
                    Kv("进给速度", useScheme != null
                        ? JdpaintParameters.FormatNumber(useScheme.Cutting.FeedSpeed)
                        : JdpaintParameters.FormatNumber(feedSpeedVal)),
                    Kv("吃刀深度", useScheme != null ? Mm(useScheme.Cutting.CutDepth) : Mm(cutDepth)),
                    Kv("开槽深度", useScheme != null ? Mm(useScheme.Cutting.SlotDepth) : Mm(slotDepth)),
                    Kv("路径间距", useScheme != null ? Mm(useScheme.Cutting.PathSpacing) : Mm(pathSpacingVal)),
                    Kv("下刀角度", useScheme != null ? Deg(useScheme.Cutting.RampingAngle) : Deg(rampingAngleVal)),
                    Kv("进刀方式", useScheme != null ? useScheme.Cutting.RampingMode : rampingModeText)
                }, 2));
                groups.Add(new TemplateDetailGroup("4 加工路径", new KeyValuePair<string, string>[]
                {
                    Kv("半径补偿", useScheme != null ? useScheme.Path.RadiusCompensation : radiusCompText),
                    Kv("定义补偿值", useScheme != null ? Yn(useScheme.Path.DefineCompensation) : OptYn(defineCompFlag)),
                    Kv("补偿值", useScheme != null ? Mm(useScheme.Path.CompensationValue) : OptMm(compValueVal)),
                    Kv("保留曲线高度", useScheme != null ? Yn(useScheme.Path.RetainCurveHeight) : OptYn(retainCurveHeightFlag)),
                    Kv("从下向上切割", useScheme != null ? Yn(useScheme.Path.CutFromBottom) : OptYn(cutFromBottomFlag)),
                    Kv("进刀方式", useScheme != null ? useScheme.Path.ApproachStyle : approachStyleText),
                    Kv("直线长度", useScheme != null ? Mm(useScheme.Path.ApproachLineLength) : Mm(approachLineLen)),
                    Kv("圆弧半径", useScheme != null ? Mm(useScheme.Path.ApproachArcRadius) : Mm(approachArcRad)),
                    Kv("圆弧角度", useScheme != null ? Deg(useScheme.Path.ApproachArcAngle) : Deg(approachArcAng)),
                    Kv("计算失败时", useScheme != null ? useScheme.Path.ApproachFailure : approachFailureText),
                    Kv("进刀位置", useScheme != null ? useScheme.Path.ApproachPosition : approachPositionText)
                }, 2));
            }
            return new TemplateDetailResult(groups, matchedMthPath, matchedMthMtime, sourceKind, "");
        }

        private static bool IsGenericGroup(string name)
        {
            for (int i = 0; i < GENERIC_GROUPS.Length; i++)
            {
                if (GENERIC_GROUPS[i] == name)
                {
                    return true;
                }
            }
            return false;
        }

        private static string NormalizeTemplateName(string text)
        {
            string s = (text ?? "").Trim().Replace("／", "/");
            string[] parts = s.Split(new char[] { ' ', '\t', '\r', '\n', '\f', '\v' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts).ToLowerInvariant();
        }

        private static string MapApproachStyle(int code)
        {
            switch (code)
            {
                case 0: return "关闭";
                case 1: return "直线连接";
                case 2: return "直线相切";
                case 3: return "圆弧相切";
                default: return null;
            }
        }

        private static string MapApproachPosition(int code)
        {
            switch (code)
            {
                case 0: return "自动查找";
                case 1: return "轮廓起点";
                case 2: return "左下角";
                case 3: return "左上角";
                case 4: return "右下角";
                case 5: return "右上角";
                default: return null;
            }
        }

        private static string MapApproachFailure(int code)
        {
            switch (code)
            {
                case 0: return "忽略进刀";
                case 1: return "使用直线连接";
                case 2: return "缩短进刀长度";
                default: return null;
            }
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static bool IsAllAsciiDigits(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }
            return true;
        }

        private static string Mm(double val)
        {
            return JdpaintParameters.FormatNumber(val) + " mm";
        }

        private static string Deg(double val)
        {
            return JdpaintParameters.FormatNumber(val) + " 度";
        }

        private static string Yn(bool value)
        {
            return value ? "是" : "否";
        }

        private static string OptYn(bool? value)
        {
            return value.HasValue ? Yn(value.Value) : "-";
        }

        private static string OptMm(double? value)
        {
            return value.HasValue ? Mm(value.Value) : "-";
        }

        private static KeyValuePair<string, string> Kv(string k, string v)
        {
            return new KeyValuePair<string, string>(k, v);
        }

        private static void SafeLog(JdpaintLogCallback logger, string message)
        {
            if (logger == null)
            {
                return;
            }
            try
            {
                logger(message);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("MethodLibrary logger callback failed: " + ex.Message);
            }
        }
    }
}
