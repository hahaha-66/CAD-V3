using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using PureCS.Infra.Storage;
using PureCS.Jdpaint;

namespace PureCS.Jdpaint.Tests
{
    internal sealed class FakeTreeNode
    {
        public readonly uint Handle;
        public readonly string Name;
        public readonly List<FakeTreeNode> Children = new List<FakeTreeNode>();

        public FakeTreeNode(uint handle, string name)
        {
            Handle = handle;
            Name = name;
        }

        public FakeTreeNode Add(uint handle, string name)
        {
            FakeTreeNode child = new FakeTreeNode(handle, name);
            Children.Add(child);
            return child;
        }
    }

    internal sealed class FakeTemplateDialog : TemplateDialog
    {
        private readonly List<FakeTreeNode> _roots = new List<FakeTreeNode>();
        private readonly Dictionary<uint, FakeTreeNode> _byHandle = new Dictionary<uint, FakeTreeNode>();
        private readonly Dictionary<uint, uint> _nextSibling = new Dictionary<uint, uint>();
        public readonly List<uint> TextReadHandles = new List<uint>();

        public FakeTemplateDialog(params FakeTreeNode[] roots)
            : base(new WindowInfo(IntPtr.Zero, IntPtr.Zero, "Fake", 0), IntPtr.Zero, IntPtr.Zero)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                _roots.Add(roots[i]);
                if (i + 1 < roots.Length)
                {
                    _nextSibling[roots[i].Handle] = roots[i + 1].Handle;
                }
                Index(roots[i]);
            }
        }

        private void Index(FakeTreeNode node)
        {
            _byHandle[node.Handle] = node;
            for (int i = 0; i < node.Children.Count; i++)
            {
                if (i + 1 < node.Children.Count)
                {
                    _nextSibling[node.Children[i].Handle] = node.Children[i + 1].Handle;
                }
                Index(node.Children[i]);
            }
        }

        protected override uint NextItem(uint flag, uint handle)
        {
            if (flag == PathTemplateConsts.TVGN_ROOT)
            {
                return _roots.Count > 0 ? _roots[0].Handle : 0U;
            }
            if (flag == PathTemplateConsts.TVGN_NEXT)
            {
                uint next;
                return _nextSibling.TryGetValue(handle, out next) ? next : 0U;
            }
            if (flag == PathTemplateConsts.TVGN_CHILD)
            {
                FakeTreeNode node;
                if (_byHandle.TryGetValue(handle, out node) && node.Children.Count > 0)
                {
                    return node.Children[0].Handle;
                }
                return 0U;
            }
            return 0U;
        }

        protected override string ItemText(uint handle)
        {
            TextReadHandles.Add(handle);
            FakeTreeNode node;
            return _byHandle.TryGetValue(handle, out node) ? node.Name : string.Empty;
        }
    }

    internal static class JdpaintWin32UnitRunner
    {
        private static int _passed;
        private static int _failed;

        private static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + name + " -> " + detail);
            }
        }

        private static void CheckEqual(string name, int expected, int actual)
        {
            Check(name, expected == actual, "expected=" + expected + " actual=" + actual);
        }

        private static void CheckEqual(string name, string expected, string actual)
        {
            Check(name, expected == actual, "expected='" + (expected ?? "<null>") + "' actual='" + (actual ?? "<null>") + "'");
        }

        private static void CheckEqual(string name, uint expected, uint actual)
        {
            Check(name, expected == actual, "expected=0x" + expected.ToString("X") + " actual=0x" + actual.ToString("X"));
        }

        private static void TestStructSizes()
        {
            CheckEqual("IntPtr.Size==4 (x86)", 4, IntPtr.Size);
            CheckEqual("sizeof(POINT)", 8, Marshal.SizeOf(typeof(Win32Defs.POINT)));
            CheckEqual("sizeof(RECT)", 16, Marshal.SizeOf(typeof(Win32Defs.RECT)));
            CheckEqual("sizeof(MOUSEINPUT)", 24, Marshal.SizeOf(typeof(Win32Defs.MOUSEINPUT)));
            CheckEqual("sizeof(KEYBDINPUT)", 16, Marshal.SizeOf(typeof(Win32Defs.KEYBDINPUT)));
            CheckEqual("sizeof(HARDWAREINPUT)", 8, Marshal.SizeOf(typeof(Win32Defs.HARDWAREINPUT)));
            CheckEqual("sizeof(INPUT_UNION)", 24, Marshal.SizeOf(typeof(Win32Defs.INPUT_UNION)));
            CheckEqual("sizeof(INPUT)", 28, Marshal.SizeOf(typeof(Win32Defs.INPUT)));
            CheckEqual("sizeof(GUITHREADINFO)", 48, Marshal.SizeOf(typeof(Win32Defs.GUITHREADINFO)));
            CheckEqual("sizeof(MSG)", 28, Marshal.SizeOf(typeof(Win32Defs.MSG)));
            CheckEqual("sizeof(MSLLHOOKSTRUCT)", 24, Marshal.SizeOf(typeof(Win32Defs.MSLLHOOKSTRUCT)));
            CheckEqual("sizeof(KBDLLHOOKSTRUCT)", 20, Marshal.SizeOf(typeof(Win32Defs.KBDLLHOOKSTRUCT)));
            CheckEqual("sizeof(WIN32_GUID)", 16, Marshal.SizeOf(typeof(WIN32_GUID)));
            CheckEqual("sizeof(VARIANT)", 16, Marshal.SizeOf(typeof(VARIANT)));
            CheckEqual("sizeof(TVITEMW)", 40, Marshal.SizeOf(typeof(TVITEMW)));

            TVITEMW tv = new TVITEMW();
            tv.mask = PathTemplateConsts.TVIF_TEXT | PathTemplateConsts.TVIF_CHILDREN;
            tv.hItem = 0x12345678U;
            tv.pszText = 0x00401000U;
            tv.cchTextMax = PathTemplateConsts.MAX_TEXT_CHARS;
            byte[] packed = TemplateDialog.PackTvItemW(tv);
            CheckEqual("PackTvItemW.Length", 40, packed.Length);
            CheckEqual("PackTvItemW.mask", tv.mask, BitConverter.ToUInt32(packed, 0));
            CheckEqual("PackTvItemW.hItem", tv.hItem, BitConverter.ToUInt32(packed, 4));
            CheckEqual("PackTvItemW.pszText", tv.pszText, BitConverter.ToUInt32(packed, 16));
            CheckEqual("PackTvItemW.cchTextMax", PathTemplateConsts.MAX_TEXT_CHARS, BitConverter.ToInt32(packed, 20));

            byte[] utf16 = Encoding.Unicode.GetBytes("测试模板\0ignored");
            CheckEqual("DecodeUtf16NullTerminated", "测试模板", TemplateDialog.DecodeUtf16NullTerminated(utf16));
        }

        private static void TestHotkeyParsing()
        {
            ParsedHotkey h1 = HotkeyManager.ParseHotkey("F9");
            CheckEqual("ParseHotkey F9 mod", 0U, h1.Modifiers);
            Check("ParseHotkey F9 vk!=0", h1.Vk != 0U, "vk=" + h1.Vk);
            CheckEqual("ParseHotkey F9 canonical", "F9", h1.Canonical);

            ParsedHotkey h2 = HotkeyManager.ParseHotkey("ctrl+alt+f9");
            CheckEqual("ParseHotkey ctrl+alt+f9 mod", HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_ALT, h2.Modifiers);
            CheckEqual("ParseHotkey ctrl+alt+f9 canonical", "Ctrl+Alt+F9", h2.Canonical);
            CheckEqual("FormatHotkey roundtrip", h2.Canonical, HotkeyManager.FormatHotkey(h2.Modifiers, h2.Vk));

            ParsedHotkey h3 = HotkeyManager.ParseHotkey("Control＋Shift＋Space");
            CheckEqual("ParseHotkey fullwidth+alias mod", HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, h3.Modifiers);
            Check("ParseHotkey Space vk==0x20", h3.Vk == 0x20U, "vk=0x" + h3.Vk.ToString("X"));

            ParsedHotkey h4 = HotkeyManager.ParseHotkey("");
            CheckEqual("ParseHotkey empty vk", 0U, h4.Vk);
            CheckEqual("ParseHotkey empty canonical", "", h4.Canonical);

            ParsedHotkey h5 = HotkeyManager.ParseHotkey("Ctrl+Alt");
            CheckEqual("ParseHotkey mod-only vk", 0U, h5.Vk);

            Check("TitleMatchesJdpaintForeground positive", HotkeyManager.TitleMatchesJdpaintForeground("JDPaint 5.21 - 未命名"), "should match");
            Check("TitleMatchesJdpaintForeground negative", !HotkeyManager.TitleMatchesJdpaintForeground("Notepad"), "should not match");
            Check("TitleMatchesAutocadForeground positive", HotkeyManager.TitleMatchesAutocadForeground("AutoCAD 2007 - [Drawing1.dwg]"), "should match");
            Check("TitleMatchesAutocadForeground negative", !HotkeyManager.TitleMatchesAutocadForeground("JDPaint 5.21"), "should not match");
        }

        private static void TestStartpointStateMachine()
        {
            CheckEqual("NormalizeTriggerKey default", StartpointClick.DEFAULT_TRIGGER_KEY, StartpointClick.NormalizeTriggerKey(""));
            CheckEqual("NormalizeTriggerKey alt alias", "Alt", StartpointClick.NormalizeTriggerKey("alt_l"));
            Check("TriggerKeyToVk Alt != 0", StartpointClick.TriggerKeyToVk("Alt") != 0, "vk=0");
            Check("IsExcludedCanvasClass Button", StartpointClick.IsExcludedCanvasClass("Button"), "Button should be excluded");
            Check("IsValidCanvasCandidate JDPCLASS_V5X", StartpointClick.IsValidCanvasCandidate("JDPCLASS_V5X", ""), "should be valid");
            CheckEqual("LParamFromXY", (20 << 16) | 10, StartpointClick.LParamFromXY(10, 20));

            bool fg = true;
            bool can = true;
            bool hit = true;
            StartPointClickMonitor monitor = new StartPointClickMonitor(
                null,
                delegate { return fg; },
                delegate { return can; },
                null,
                delegate(int x, int y) { return hit; });

            string key = monitor.UpdateTriggerKey("Alt");
            CheckEqual("Monitor UpdateTriggerKey", "Alt", key);
            Check("Monitor CurrentVk != 0", monitor.CurrentVk != 0, "vk=0");

            Win32Defs.MSLLHOOKSTRUCT realClick = new Win32Defs.MSLLHOOKSTRUCT();
            realClick.pt.x = 120;
            realClick.pt.y = 240;
            realClick.flags = 0U;

            bool shouldFire;
            // 1. Trigger key NOT pressed -> pass through
            bool swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, false, out shouldFire);
            Check("SM no-key pass-through", !swallow && !shouldFire && !monitor.SwallowNextUp, "should not swallow");

            // 2. Injected click -> pass through
            Win32Defs.MSLLHOOKSTRUCT injected = realClick;
            injected.flags = Win32Defs.LLMHF_INJECTED;
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, injected, true, out shouldFire);
            Check("SM injected pass-through", !swallow && !shouldFire && !monitor.SwallowNextUp, "should not swallow injected");

            // 3. Foreground false -> pass through
            fg = false;
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, true, out shouldFire);
            Check("SM bg pass-through", !swallow && !shouldFire && !monitor.SwallowNextUp, "should not swallow bg");
            fg = true;

            // 4. Canvas hit false -> pass through
            hit = false;
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, true, out shouldFire);
            Check("SM outside-canvas pass-through", !swallow && !shouldFire && !monitor.SwallowNextUp, "should not swallow outside canvas");
            hit = true;

            // 5. All conditions met -> swallow DOWN & fire async, then swallow matching UP and reset
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, true, out shouldFire);
            Check("SM valid DOWN swallows & fires", swallow && shouldFire && monitor.SwallowNextUp, "expected swallow+fire");
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONUP, realClick, true, out shouldFire);
            Check("SM matching UP swallows & resets", swallow && !shouldFire && !monitor.SwallowNextUp, "expected swallow+reset");
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONUP, realClick, true, out shouldFire);
            Check("SM stray UP passes through", !swallow && !shouldFire, "stray UP must not swallow");

            // 6. DirectClickMode: no trigger key required on real canvas click
            monitor.DirectClickMode = true;
            Check("SM DirectClickMode enabled", monitor.DirectClickMode, "expected true");
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, false, out shouldFire);
            Check("SM DirectClickMode real click swallows & fires", swallow && shouldFire && monitor.SwallowNextUp, "expected swallow+fire without key");
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONUP, realClick, false, out shouldFire);
            Check("SM DirectClickMode matching UP swallows & resets", swallow && !shouldFire && !monitor.SwallowNextUp, "expected swallow+reset");

            // 7. DirectClickMode: still blocks injected, background, and outside-canvas clicks
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, injected, false, out shouldFire);
            Check("SM DirectClickMode blocks injected", !swallow && !shouldFire, "injected must pass through");
            fg = false;
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, false, out shouldFire);
            Check("SM DirectClickMode blocks background", !swallow && !shouldFire, "bg must pass through");
            fg = true;
            hit = false;
            swallow = monitor.EvaluateHookEvent(0, Win32Defs.WM_LBUTTONDOWN, realClick, false, out shouldFire);
            Check("SM DirectClickMode blocks outside canvas", !swallow && !shouldFire, "outside canvas must pass through");
            hit = true;

            // 8. Keyboard hook state machine: non-Esc does not exit; injected Esc does not exit; real Esc exits and never swallows
            Win32Defs.KBDLLHOOKSTRUCT keyA = new Win32Defs.KBDLLHOOKSTRUCT();
            keyA.vkCode = (uint)Win32Defs.VK_A;
            keyA.flags = 0U;
            bool shouldExit;
            bool kbSwallow = monitor.EvaluateKeyboardHookEvent(0, Win32Defs.WM_KEYDOWN, keyA, out shouldExit);
            Check("KB non-Esc ignored and not swallowed", !kbSwallow && !shouldExit && monitor.DirectClickMode, "non-Esc should stay active");

            Win32Defs.KBDLLHOOKSTRUCT injectedEsc = new Win32Defs.KBDLLHOOKSTRUCT();
            injectedEsc.vkCode = (uint)Win32Defs.VK_ESCAPE;
            injectedEsc.flags = Win32Defs.LLKHF_INJECTED;
            kbSwallow = monitor.EvaluateKeyboardHookEvent(0, Win32Defs.WM_KEYDOWN, injectedEsc, out shouldExit);
            Check("KB injected Esc ignored and not swallowed", !kbSwallow && !shouldExit && monitor.DirectClickMode, "injected Esc should stay active");

            Win32Defs.KBDLLHOOKSTRUCT realEsc = new Win32Defs.KBDLLHOOKSTRUCT();
            realEsc.vkCode = (uint)Win32Defs.VK_ESCAPE;
            realEsc.flags = 0U;
            kbSwallow = monitor.EvaluateKeyboardHookEvent(0, Win32Defs.WM_KEYDOWN, realEsc, out shouldExit);
            Check("KB real Esc exits direct mode without swallowing", !kbSwallow && shouldExit && !monitor.DirectClickMode, "real Esc should exit and never swallow");

            kbSwallow = monitor.EvaluateKeyboardHookEvent(0, Win32Defs.WM_SYSKEYDOWN, realEsc, out shouldExit);
            Check("KB Esc when already inactive is no-op", !kbSwallow && !shouldExit && !monitor.DirectClickMode, "inactive Esc should be no-op");
            monitor.DirectClickMode = true;
            kbSwallow = monitor.EvaluateKeyboardHookEvent(0, Win32Defs.WM_SYSKEYDOWN, realEsc, out shouldExit);
            Check("KB real Esc via WM_SYSKEYDOWN exits without swallowing", !kbSwallow && shouldExit && !monitor.DirectClickMode, "WM_SYSKEYDOWN Esc should exit");
        }

        private static void TestNodeEditButtonsWait()
        {
            // 1. Cold start with fake E=1 and flicker V=1,E=1 -> V=0,E=1 -> V=1,E=1 -> V=1,E=0
            int seqIdx = 0;
            IntPtr startOld = new IntPtr(0x1001);
            IntPtr insertOld = new IntPtr(0x1002);
            IntPtr startNew = new IntPtr(0x2001);
            IntPtr insertNew = new IntPtr(0x2002);
            NodeEditButtonsStateProbe coldProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                seqIdx++;
                if (seqIdx == 1)
                {
                    s = startOld;
                    ins = insertOld;
                    sEna = true;
                    iEna = true;
                }
                else if (seqIdx == 2)
                {
                    s = IntPtr.Zero;
                    ins = IntPtr.Zero;
                    sEna = true;
                    iEna = true;
                }
                else if (seqIdx == 3)
                {
                    s = startNew;
                    ins = insertNew;
                    sEna = true;
                    iEna = true;
                }
                else
                {
                    s = startNew;
                    ins = insertNew;
                    sEna = false;
                    iEna = false;
                }
            };
            IntPtr gotStart;
            IntPtr gotInsert;
            bool resetDone;
            bool ok = StartpointClick.WaitNodeEditButtonsReady(coldProbe, 0.50, 0.30, 0.01, out gotStart, out gotInsert, out resetDone);
            Check("Ready cold start flicker ok", ok && resetDone, "ok=" + ok + " resetDone=" + resetDone);
            CheckEqual("Ready cold start latest btnStart", startNew.ToInt32(), gotStart.ToInt32());
            CheckEqual("Ready cold start latest btnInsert", insertNew.ToInt32(), gotInsert.ToInt32());
            CheckEqual("Ready cold start probe calls", 4, seqIdx);

            // 2. Warm start: immediately V=1,E=0 returns on first probe without waiting
            int warmCalls = 0;
            NodeEditButtonsStateProbe warmProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                warmCalls++;
                s = startNew;
                ins = insertNew;
                sEna = false;
                iEna = false;
            };
            ok = StartpointClick.WaitNodeEditButtonsReady(warmProbe, 0.50, 0.30, 0.01, out gotStart, out gotInsert, out resetDone);
            Check("Ready warm start ok", ok && resetDone && gotStart == startNew && gotInsert == insertNew, "ok=" + ok + " resetDone=" + resetDone);
            CheckEqual("Ready warm start zero wait calls", 1, warmCalls);

            // 3. Fallback timeout: always V=1,E=1 past resetTimeout returns true with resetCompleted=false
            int stuckCalls = 0;
            NodeEditButtonsStateProbe stuckProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                stuckCalls++;
                s = startNew;
                ins = insertNew;
                sEna = true;
                iEna = true;
            };
            ok = StartpointClick.WaitNodeEditButtonsReady(stuckProbe, 0.40, 0.06, 0.01, out gotStart, out gotInsert, out resetDone);
            Check("Ready stuck E=1 fallback ok", ok && !resetDone && gotStart == startNew && gotInsert == insertNew && stuckCalls >= 2, "ok=" + ok + " resetDone=" + resetDone + " calls=" + stuckCalls);

            // 4. Never visible: always zero past visibleTimeout returns false and clears handles
            int missCalls = 0;
            NodeEditButtonsStateProbe missProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                missCalls++;
                s = IntPtr.Zero;
                ins = IntPtr.Zero;
                sEna = false;
                iEna = false;
            };
            ok = StartpointClick.WaitNodeEditButtonsReady(missProbe, 0.05, 0.30, 0.01, out gotStart, out gotInsert, out resetDone);
            Check("Ready never visible returns false", !ok && !resetDone && gotStart == IntPtr.Zero && gotInsert == IntPtr.Zero && missCalls >= 2, "ok=" + ok + " resetDone=" + resetDone + " calls=" + missCalls);

            // 5. WaitNodeEditButtonsHidden: already hidden / delayed hide / timeout
            int hiddenNowCalls = 0;
            NodeEditButtonsStateProbe hiddenNowProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                hiddenNowCalls++;
                s = IntPtr.Zero;
                ins = IntPtr.Zero;
                sEna = false;
                iEna = false;
            };
            Check("Hidden immediate returns true", StartpointClick.WaitNodeEditButtonsHidden(hiddenNowProbe, 0.10, 0.01) && hiddenNowCalls == 1, "calls=" + hiddenNowCalls);

            int delayedCalls = 0;
            NodeEditButtonsStateProbe delayedProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                delayedCalls++;
                if (delayedCalls < 3)
                {
                    s = startOld;
                    ins = IntPtr.Zero;
                }
                else
                {
                    s = IntPtr.Zero;
                    ins = IntPtr.Zero;
                }
                sEna = false;
                iEna = false;
            };
            Check("Hidden delayed returns true", StartpointClick.WaitNodeEditButtonsHidden(delayedProbe, 0.20, 0.01) && delayedCalls == 3, "calls=" + delayedCalls);

            int alwaysVisCalls = 0;
            NodeEditButtonsStateProbe alwaysVisProbe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
            {
                alwaysVisCalls++;
                s = startOld;
                ins = insertOld;
                sEna = false;
                iEna = false;
            };
            Check("Hidden timeout returns false", !StartpointClick.WaitNodeEditButtonsHidden(alwaysVisProbe, 0.05, 0.01) && alwaysVisCalls >= 2, "calls=" + alwaysVisCalls);
        }

        private static void TestPathTemplateConstsAndDialogs()
        {
            CheckEqual("TEMPLATE_COMMAND_ID", 41581, PathTemplateConsts.TEMPLATE_COMMAND_ID);
            CheckEqual("TEMPLATE_TREE_ID", 5048, PathTemplateConsts.TEMPLATE_TREE_ID);
            CheckEqual("BTN_EDIT", 1462, PathTemplateConsts.BTN_EDIT);
            CheckEqual("BTN_DELETE", 5039, PathTemplateConsts.BTN_DELETE);
            CheckEqual("BTN_ADD_METHOD", 5084, PathTemplateConsts.BTN_ADD_METHOD);
            CheckEqual("BTN_ADD_GROUP", 5058, PathTemplateConsts.BTN_ADD_GROUP);
            CheckEqual("CONFIG_VERSION", 5, PathTemplateConsts.CONFIG_VERSION);
            CheckEqual("PROTECTED_TEMPLATE_NAMES.Length", 5, PathTemplateConsts.PROTECTED_TEMPLATE_NAMES.Length);
            Check("IsValidWorkMode params", PathTemplateConsts.IsValidWorkMode("params"), "params");
            Check("IsValidWorkMode native", PathTemplateConsts.IsValidWorkMode("native"), "native");
            Check("IsValidWorkMode bad", !PathTemplateConsts.IsValidWorkMode("other"), "other");

            CheckEqual("Normalize fullwidth", "15-40-0.15(45度)", PathTemplateDialogs.Normalize(" 15－40–0.15（45度） "));
            CheckEqual("Normalize case", "abc-def", PathTemplateDialogs.Normalize("ABC - DEF"));

            List<TemplateItem> existing = new List<TemplateItem>();
            existing.Add(new TemplateItem(1, "方案_tmp", 1, "根 / 方案_tmp", 100));
            existing.Add(new TemplateItem(2, "方案_tmp2", 1, "根 / 方案_tmp2", 100));
            CheckEqual("UniqueName collision", "方案_tmp3", PathTemplateDialogs.UniqueName(existing, "方案", "_tmp"));
            string longName = new string('A', 100);
            string uniq = PathTemplateDialogs.UniqueName(existing, longName, "_保存中123456");
            Check("UniqueName max length <= 80", uniq.Length <= 80, "len=" + uniq.Length);

            Check("FindItemByHandle hit", PathTemplateDialogs.FindItemByHandle(existing, 2U) == existing[1], "should find handle 2");
            Check("FindItemByHandle miss", PathTemplateDialogs.FindItemByHandle(existing, 99U) == null, "should be null");
        }

        private static void TestPathTemplateTreeLogic()
        {
            FakeTreeNode root = new FakeTreeNode(1, "模板");
            FakeTreeNode gA = root.Add(10, "顺");
            gA.Add(101, "默认轮廓切割");
            gA.Add(102, "顺切方法");
            FakeTreeNode gB = root.Add(20, "路径");
            gB.Add(201, "自定义方法");
            FakeTreeNode gC = root.Add(30, "多方法组");
            gC.Add(301, "方法一");
            gC.Add(302, "方法二");
            FakeTreeNode gD = root.Add(40, "空组");
            gD.Add(401, "默认轮廓切割");

            FakeTemplateDialog dlg = new FakeTemplateDialog(root);
            List<TemplateItem> items = dlg.Items();
            CheckEqual("FakeDialog Items count", 11, items.Count);
            CheckEqual("Item Display root", "模板", items[0].Display());
            CheckEqual("Item Display child", "模板 / 顺", items[1].Display());

            // Early-stop FindGroupMethod: looking up 顺 must NOT read gC/gD nodes
            dlg.TextReadHandles.Clear();
            GroupMethodMatch fast = dlg.FindGroupMethod("顺", null);
            Check("FindGroupMethod early-stop found", fast.Group != null && fast.Method != null && fast.Method.Name == "顺切方法", "unexpected match");
            Check("FindGroupMethod skipped later group 30", !dlg.TextReadHandles.Contains(30U), "should stop before reading group 30");

            // Exact group+method match
            GroupMethodMatch exact = dlg.FindGroupMethod("多方法组", "方法二");
            Check("FindGroupMethod exact multi", exact.Group != null && exact.Method != null && exact.Method.Handle == 302U, "expected 302");

            // Missing returns full list
            GroupMethodMatch miss = dlg.FindGroupMethod("不存在组", null);
            Check("FindGroupMethod miss returns full list", miss.Group == null && miss.Method == null && miss.Items.Count == 11, "count=" + miss.Items.Count);

            // TemplateChoices rules
            List<TemplateChoice> choices = PathTemplate.TemplateChoices(items);
            CheckEqual("TemplateChoices count", 4, choices.Count);
            Dictionary<string, bool> labels = new Dictionary<string, bool>();
            for (int i = 0; i < choices.Count; i++)
            {
                labels[choices[i].Label] = true;
            }
            Check("TemplateChoices has 顺", labels.ContainsKey("顺"), "missing 顺");
            Check("TemplateChoices unwraps generic 路径 -> 自定义方法", labels.ContainsKey("自定义方法"), "missing 自定义方法");
            Check("TemplateChoices has 多方法组 / 方法一", labels.ContainsKey("多方法组 / 方法一"), "missing 多方法组 / 方法一");
            Check("TemplateChoices has 多方法组 / 方法二", labels.ContainsKey("多方法组 / 方法二"), "missing 多方法组 / 方法二");

            // RequireGroupMethod matches
            GroupMethodMatch r1 = PathTemplate.RequireGroupMethod(items, "顺");
            CheckEqual("RequireGroupMethod 顺", 102U, r1.Method.Handle);
            GroupMethodMatch r2 = PathTemplate.RequireGroupMethod(items, "自定义方法");
            CheckEqual("RequireGroupMethod generic unwrap", 201U, r2.Method.Handle);
            GroupMethodMatch r3 = PathTemplate.RequireGroupMethod(items, "多方法组 / 方法一");
            CheckEqual("RequireGroupMethod multi", 301U, r3.Method.Handle);

            bool threwMulti = false;
            try { PathTemplate.RequireGroupMethod(items, "多方法组"); }
            catch (TemplateError) { threwMulti = true; }
            Check("RequireGroupMethod ambiguous group throws", threwMulti, "expected TemplateError");

            bool threwEmpty = false;
            try { PathTemplate.RequireGroupMethod(items, "空组"); }
            catch (TemplateError) { threwEmpty = true; }
            Check("RequireGroupMethod empty group throws", threwEmpty, "expected TemplateError");

            bool threwMissing = false;
            try { PathTemplate.RequireGroupMethod(items, "不存在"); }
            catch (TemplateError) { threwMissing = true; }
            Check("RequireGroupMethod missing throws", threwMissing, "expected TemplateError");

            CheckEqual("ShortPath", "顺 / 顺切方法", PathTemplate.ShortPath("模板 / 顺 / 顺切方法"));
        }

        private static void TestSelectionProgressAndValidation()
        {
            Check("SearchSelectedObjects A", PathTemplate.SearchSelectedObjects("选中 5 个对象") == 5, "expected 5");
            Check("SearchSelectedObjects B", PathTemplate.SearchSelectedObjects("12 个对象被选中") == 12, "expected 12");
            Check("SearchSelectedObjects none", PathTemplate.SearchSelectedObjects("没有选中对象") == 0, "expected 0");
            Check("SearchSelectedObjects unrelated", !PathTemplate.SearchSelectedObjects("就绪").HasValue, "expected null");

            int callCount = 0;
            int? polled = PathTemplate.PollSelectionCount(
                delegate(RemoteMemory r)
                {
                    callCount++;
                    return callCount < 2 ? 0 : 7;
                },
                0.25,
                0.01,
                null,
                null,
                null);
            Check("PollSelectionCount recovers from transient 0", polled == 7 && callCount >= 2, "polled=" + polled + " calls=" + callCount);

            bool cancelled = false;
            try
            {
                PathTemplate.PollSelectionCount(
                    delegate(RemoteMemory r) { return 0; },
                    0.5,
                    0.01,
                    delegate { return true; },
                    null,
                    null);
            }
            catch (JdpaintCancelledException)
            {
                cancelled = true;
            }
            Check("PollSelectionCount honors cancelCheck", cancelled, "expected JdpaintCancelledException");

            Check("IsProgressTitleAndText progress", PathTemplate.IsProgressTitleAndText(IntPtr.Zero, "正在计算刀路...", "提示"), "expected true");
            Check("IsProgressTitleAndText fail overrides", !PathTemplate.IsProgressTitleAndText(IntPtr.Zero, "计算中发生错误", "提示"), "expected false");
            Check("IsProgressTitleAndText unrelated", !PathTemplate.IsProgressTitleAndText(IntPtr.Zero, "是否保存", "提示"), "expected false");

            // Protected template validation
            bool prot1 = false;
            try { PathTemplateWizardOps.ValidateTemplateSaveName("顺"); }
            catch (TemplateError) { prot1 = true; }
            Check("ValidateTemplateSaveName rejects 顺", prot1, "expected TemplateError");

            bool prot2 = false;
            try { PathTemplateWizardOps.ValidateTemplateSaveName("15-40-0.1"); }
            catch (TemplateError) { prot2 = true; }
            Check("ValidateTemplateSaveName rejects normalized protected", prot2, "expected TemplateError");

            bool emptyName = false;
            try { PathTemplateWizardOps.ValidateTemplateSaveName("  "); }
            catch (TemplateError) { emptyName = true; }
            Check("ValidateTemplateSaveName rejects empty", emptyName, "expected TemplateError");

            CheckEqual("ValidateTemplateSaveName accepts valid", "测试方案A", PathTemplateWizardOps.ValidateTemplateSaveName(" 测试方案A "));

            // Missing WizardBridge fails loudly
            IToolpathWizardBridge savedBridge = PathTemplateWizardOps.WizardBridge;
            PathTemplateWizardOps.WizardBridge = null;
            bool bridgeErr = false;
            try
            {
                PathTemplateWizardOps.SaveSchemeTemplate(null, null, null, "测试", null, 1.0, true);
            }
            catch (TemplateError)
            {
                bridgeErr = true;
            }
            finally
            {
                PathTemplateWizardOps.WizardBridge = savedBridge;
            }
            Check("SaveSchemeTemplate fails loudly without WizardBridge", bridgeErr, "expected TemplateError");
        }

        private static void TestConfigPersistence()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "purecs_pt_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string cfgPath = Path.Combine(tempDir, PathTemplateConsts.CONFIG_FILE_NAME);
            try
            {
                TemplateConfig cfg = new TemplateConfig(
                    "template",
                    "方案甲",
                    new string[] { "方案甲", " 方案乙 ", "方案甲", "" },
                    "方案甲",
                    "",
                    "native",
                    "原生模板1",
                    false,
                    "Ctrl+Alt+F9",
                    false,
                    "Shift",
                    true,
                    120,
                    340);
                Check("Config FastMode forced true", cfg.FastMode, "expected true");
                Check("Config UsesTemplate", cfg.UsesTemplate, "expected true");
                CheckEqual("Config KnownNames dedup count", 2, cfg.KnownNames.Count);

                PathTemplate.SaveConfig(cfg, cfgPath);
                Check("SaveConfig wrote file", File.Exists(cfgPath), "missing file");

                TemplateConfig loaded = PathTemplate.LoadConfig(cfgPath);
                CheckEqual("LoadConfig Mode", "template", loaded.Mode);
                CheckEqual("LoadConfig WorkMode", "native", loaded.WorkMode);
                CheckEqual("LoadConfig TemplateName", "方案甲", loaded.TemplateName);
                CheckEqual("LoadConfig NativeTemplate", "原生模板1", loaded.NativeTemplate);
                CheckEqual("LoadConfig Hotkey", "Ctrl+Alt+F9", loaded.Hotkey);
                Check("LoadConfig ClickStartpointEnabled false", !loaded.ClickStartpointEnabled, "expected false");
                CheckEqual("LoadConfig ClickStartpointKey", "Shift", loaded.ClickStartpointKey);
                Check("LoadConfig FloatingBarX", loaded.FloatingBarX == 120, "x=" + loaded.FloatingBarX);
                Check("LoadConfig FloatingBarY", loaded.FloatingBarY == 340, "y=" + loaded.FloatingBarY);
                Check("LoadConfig Updated non-empty", !string.IsNullOrEmpty(loaded.Updated), "updated empty");

                // Second save creates .bak
                cfg.TemplateName = "方案乙";
                PathTemplate.SaveConfig(cfg, cfgPath);
                Check("SaveConfig created .bak", File.Exists(cfgPath + ".bak"), "missing .bak");

                // Corrupt primary -> falls back to .bak ("方案甲")
                File.WriteAllText(cfgPath, "{corrupt json", Encoding.UTF8);
                TemplateConfig fromBak = PathTemplate.LoadConfig(cfgPath);
                CheckEqual("LoadConfig falls back to .bak", "方案甲", fromBak.TemplateName);

                // Unsupported version -> returns default
                Dictionary<string, object> badVer = new Dictionary<string, object>();
                badVer["version"] = 99;
                badVer["template_name"] = "不应加载";
                TemplateConfig defCfg = TemplateConfig.FromDict(badVer);
                CheckEqual("FromDict bad version -> default", "顺", defCfg.TemplateName);

                // Version 1 still accepted
                Dictionary<string, object> v1 = new Dictionary<string, object>();
                v1["version"] = 1;
                v1["mode"] = "template";
                v1["template_name"] = "旧模板";
                TemplateConfig v1Cfg = TemplateConfig.FromDict(v1);
                CheckEqual("FromDict v1 accepted", "旧模板", v1Cfg.TemplateName);

                Check("OptionalInt int", TemplateConfig.OptionalInt(42) == 42, "42");
                Check("OptionalInt string", TemplateConfig.OptionalInt(" 15 ") == 15, "15");
                Check("OptionalInt null", !TemplateConfig.OptionalInt(null).HasValue, "null");
                Check("OptionalInt invalid", !TemplateConfig.OptionalInt("abc").HasValue, "abc");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("Cleanup warning: " + ex.Message);
                    }
                }
            }
        }

        private static void TestSharedRemoteMemoryLifecycle()
        {
            WindowInfo win = new WindowInfo(IntPtr.Zero, IntPtr.Zero, "Fake", 0);
            RemoteMemory shared = new RemoteMemory(0);

            TemplateDialog ctorDialog = new TemplateDialog(win, IntPtr.Zero, IntPtr.Zero, shared);
            Check("TemplateDialog(shared) OwnsMemory=false", !ctorDialog.OwnsMemory, "expected false");
            ctorDialog.Close();
            ctorDialog.Dispose();
            CheckEqual("TemplateDialog(shared) Close/Dispose skips shared.Close", 0, shared.CloseCallCount);

            TemplateDialog attachDialog = new TemplateDialog(win, IntPtr.Zero, IntPtr.Zero);
            Check("TemplateDialog() OwnsMemory=true", attachDialog.OwnsMemory, "expected true");
            attachDialog.AttachSharedMemory(shared);
            Check("AttachSharedMemory sets OwnsMemory=false", !attachDialog.OwnsMemory, "expected false");
            attachDialog.AttachSharedMemory(shared);
            Check("AttachSharedMemory idempotent OwnsMemory=false", !attachDialog.OwnsMemory, "expected false");
            attachDialog.Close();
            attachDialog.Dispose();
            CheckEqual("Attached shared memory not closed by dialog", 0, shared.CloseCallCount);

            shared.Dispose();
            CheckEqual("Owner Dispose closes shared memory once", 1, shared.CloseCallCount);
        }

        private static void TestPackTvItemWLayoutMatchesMarshal()
        {
            TVITEMW item = new TVITEMW();
            item.mask = 0x11223344U;
            item.hItem = 0x89ABCDEFU;
            item.state = 0x55667788U;
            item.stateMask = 0xF0E1D2C3U;
            item.pszText = 0x12345678U;
            item.cchTextMax = 512;
            item.iImage = -1;
            item.iSelectedImage = -123456;
            item.cChildren = 7;
            item.lParam = 0xDEADBEEFU;

            int size = Marshal.SizeOf(typeof(TVITEMW));
            CheckEqual("TVITEMW Marshal.SizeOf == 40", 40, size);

            byte[] expected = new byte[size];
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(item, ptr, false);
                Marshal.Copy(ptr, expected, 0, size);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }

            byte[] actual = TemplateDialog.PackTvItemW(item);
            CheckEqual("PackTvItemW length == 40", 40, actual.Length);
            bool same = true;
            for (int i = 0; i < size; i++)
            {
                if (expected[i] != actual[i])
                {
                    same = false;
                    break;
                }
            }
            Check("PackTvItemW matches Marshal.StructureToPtr byte-for-byte", same, "byte mismatch");

            byte[] reused = new byte[40];
            TemplateDialog.PackTvItemWInto(item, reused);
            TVITEMW zeroItem = new TVITEMW();
            zeroItem.mask = PathTemplateConsts.TVIF_TEXT;
            zeroItem.hItem = 99U;
            TemplateDialog.PackTvItemWInto(zeroItem, reused);
            CheckEqual("PackTvItemWInto overwrites stale lParam", 0, (int)BitConverter.ToUInt32(reused, 36));
            CheckEqual("PackTvItemWInto writes hItem", 99, (int)BitConverter.ToUInt32(reused, 4));
        }

        private static byte[] BuildMinimalMthBytes(string groupName, string methodName)
        {
            Encoding gbk = Encoding.GetEncoding(936);
            int total = MethodLibrary.MTH_DATA_START + MethodLibrary.MTH_GROUP_SIZE + MethodLibrary.MTH_METHOD_SIZE;
            byte[] data = new byte[total];
            Array.Copy(MethodLibrary.MAGIC, 0, data, 0, MethodLibrary.MAGIC.Length);
            Array.Copy(BitConverter.GetBytes(1), 0, data, 188, 4);

            int gOff = MethodLibrary.MTH_DATA_START;
            byte[] gBytes = gbk.GetBytes(groupName);
            Array.Copy(gBytes, 0, data, gOff, Math.Min(59, gBytes.Length));
            Array.Copy(BitConverter.GetBytes(1), 0, data, gOff + 160, 4);

            int mOff = gOff + MethodLibrary.MTH_GROUP_SIZE;
            byte[] mBytes = gbk.GetBytes(methodName);
            Array.Copy(mBytes, 0, data, mOff, Math.Min(59, mBytes.Length));
            return data;
        }

        private static void TestMethodLibraryCachesAndCalibrationShortCircuit()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "purecs_ml_cache_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string mthPath = Path.Combine(tempDir, "Method.mth");
            SettingsFolderProvider prevOverride = ToolLibraryReader.SettingsFolderOverride;
            ToolLibraryReader.SettingsFolderOverride = delegate { return tempDir; };
            try
            {
                File.WriteAllBytes(mthPath, BuildMinimalMthBytes("测试组", "测试方法"));
                MethodLibrary.ClearMthCache();
                MethodLibrary.ClearCalibrationCache();
                MethodLibrary.MthParseCallCount = 0;
                MethodLibrary.CalStoreDiskReadCount = 0;

                List<MthMethodRecord> r1 = MethodLibrary.ReadMthMethodsCached(mthPath);
                CheckEqual("ReadMthMethodsCached count", 1, r1.Count);
                CheckEqual("ReadMthMethodsCached group", "测试组", r1[0].GroupName);
                CheckEqual("ReadMthMethodsCached method", "测试方法", r1[0].MethodName);
                CheckEqual("First ReadMthMethodsCached parses once", 1, MethodLibrary.MthParseCallCount);

                r1.Clear();
                List<MthMethodRecord> r2 = MethodLibrary.ReadMthMethodsCached(mthPath);
                CheckEqual("Mutating returned list does not pollute cache", 1, r2.Count);
                CheckEqual("Second ReadMthMethodsCached hits parsed cache", 1, MethodLibrary.MthParseCallCount);

                List<TemplateDetailGroup> calGroups = new List<TemplateDetailGroup>();
                calGroups.Add(new TemplateDetailGroup("1 校准概要", new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("模板名称", "测试组"),
                    new KeyValuePair<string, string>("值", "v1")
                }, 2));
                Check("SaveCalibratedTemplateDetails v1", MethodLibrary.SaveCalibratedTemplateDetails("测试组", calGroups, mthPath), "save failed");

                MethodLibrary.CalStoreDiskReadCount = 0;
                CalibratedDetailsResult c1 = MethodLibrary.LoadCalibratedTemplateDetails("测试组", mthPath);
                Check("LoadCalibratedTemplateDetails v1 hit", c1.Groups != null && c1.Groups.Count == 1, "missing groups");
                CheckEqual("First calibration load reads disk once", 1, MethodLibrary.CalStoreDiskReadCount);

                CalibratedDetailsResult c2 = MethodLibrary.LoadCalibratedTemplateDetails("测试组", mthPath);
                Check("LoadCalibratedTemplateDetails v1 cached", c2.Groups != null && c2.Groups.Count == 1, "missing groups");
                CheckEqual("Second calibration load hits cache", 1, MethodLibrary.CalStoreDiskReadCount);

                Dictionary<string, object> storeCopy = MethodLibrary.ReadCalibrationStore();
                storeCopy["POLLUTE"] = "X";
                Dictionary<string, object> storeCheck = MethodLibrary.ReadCalibrationStore();
                Check("ReadCalibrationStore returns copy", !storeCheck.ContainsKey("POLLUTE"), "cache polluted");
                CheckEqual("ReadCalibrationStore uses cache", 1, MethodLibrary.CalStoreDiskReadCount);

                // Short-circuit: clear mth cache, preferCalibrated=true must not parse .mth
                MethodLibrary.ClearMthCache();
                MethodLibrary.MthParseCallCount = 0;
                TemplateDetailResult sc = MethodLibrary.ParseNativeTemplateDetailsWithSource(
                    "测试组", new string[] { mthPath }, null, null, null, true);
                CheckEqual("Short-circuit SourceKind == calibrated", "calibrated", sc.SourceKind);
                CheckEqual("Short-circuit skipped .mth parse", 0, MethodLibrary.MthParseCallCount);

                // Save invalidates calibration cache
                List<TemplateDetailGroup> calGroups2 = new List<TemplateDetailGroup>();
                calGroups2.Add(new TemplateDetailGroup("1 校准概要", new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("模板名称", "测试组"),
                    new KeyValuePair<string, string>("值", "v2")
                }, 2));
                Check("SaveCalibratedTemplateDetails v2", MethodLibrary.SaveCalibratedTemplateDetails("测试组", calGroups2, mthPath), "save v2 failed");
                CalibratedDetailsResult c3 = MethodLibrary.LoadCalibratedTemplateDetails("测试组", mthPath);
                CheckEqual("Save invalidates calibration cache", "v2", c3.Groups[0].Rows[1].Value);
                CheckEqual("Reload after save reads disk once more", 2, MethodLibrary.CalStoreDiskReadCount);

                // preferCalibrated=false parses .mth
                TemplateDetailResult mthRes = MethodLibrary.ParseNativeTemplateDetailsWithSource(
                    "测试组", new string[] { mthPath }, null, null, null, false);
                CheckEqual("preferCalibrated=false SourceKind == mth", "mth", mthRes.SourceKind);
                CheckEqual("preferCalibrated=false parses .mth once", 1, MethodLibrary.MthParseCallCount);
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = prevOverride;
                MethodLibrary.ClearMthCache();
                MethodLibrary.ClearCalibrationCache();
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("Cleanup warning: " + ex.Message);
                    }
                }
            }
        }

        private static void TestJdpaintWaitOps()
        {
            JdpaintCancelState.Clear();
            try
            {
                // 1. Immediate success
                int immCalls = 0;
                JdpaintWaitOptions immOpts = new JdpaintWaitOptions();
                immOpts.ActionName = "立即测试";
                immOpts.TimeoutSeconds = 0.5;
                immOpts.PollSeconds = 0.01;
                bool immOk = JdpaintWaitOps.WaitUntil(delegate
                {
                    immCalls++;
                    return true;
                }, immOpts);
                Check("WaitOps immediate success", immOk && immCalls == 1, "ok=" + immOk + " calls=" + immCalls);

                // 2. Multi-round success with progress log
                int multiCalls = 0;
                List<string> logs = new List<string>();
                JdpaintWaitOptions multiOpts = new JdpaintWaitOptions();
                multiOpts.ActionName = "多轮等待";
                multiOpts.TimeoutSeconds = 0.5;
                multiOpts.PollSeconds = 0.01;
                multiOpts.ProgressIntervalSeconds = 0.015;
                multiOpts.ProgressLog = delegate(string msg) { logs.Add(msg); };
                bool multiOk = JdpaintWaitOps.WaitUntil(delegate
                {
                    multiCalls++;
                    return multiCalls >= 4;
                }, multiOpts);
                Check("WaitOps multi-round success", multiOk && multiCalls == 4, "ok=" + multiOk + " calls=" + multiCalls);
                Check("WaitOps progress log emitted", logs.Count >= 1 && logs[0].IndexOf("多轮等待", StringComparison.Ordinal) >= 0, "logs=" + logs.Count);

                // 3. Timeout returns false + Chinese diagnostic format
                int timeoutCalls = 0;
                JdpaintWaitOptions timeoutOpts = new JdpaintWaitOptions();
                timeoutOpts.ActionName = "超时测试";
                timeoutOpts.TimeoutSeconds = 0.05;
                timeoutOpts.PollSeconds = 0.01;
                bool timeoutOk = JdpaintWaitOps.WaitUntil(delegate
                {
                    timeoutCalls++;
                    return false;
                }, timeoutOpts);
                Check("WaitOps timeout returns false", !timeoutOk && timeoutCalls >= 2, "ok=" + timeoutOk + " calls=" + timeoutCalls);

                string timeoutMsg = JdpaintWaitOps.BuildTimeoutMessage("等待模板更新", 3.25, IntPtr.Zero);
                Check(
                    "BuildTimeoutMessage Chinese format",
                    timeoutMsg.IndexOf("等待模板更新超时", StringComparison.Ordinal) >= 0 &&
                    timeoutMsg.IndexOf("3.3 秒", StringComparison.Ordinal) >= 0 &&
                    timeoutMsg.IndexOf("主窗=无", StringComparison.Ordinal) >= 0 &&
                    (timeoutMsg.IndexOf("前台窗句柄=", StringComparison.Ordinal) >= 0 ||
                        timeoutMsg.IndexOf("前台窗=无", StringComparison.Ordinal) >= 0 ||
                        timeoutMsg.IndexOf("前台窗=读取失败", StringComparison.Ordinal) >= 0),
                    "msg=" + timeoutMsg);

                // 4. Cancel request throws JdpaintCancelledException
                JdpaintCancelState.Request();
                bool cancelThrew = false;
                try
                {
                    JdpaintWaitOptions cancelOpts = new JdpaintWaitOptions();
                    cancelOpts.ActionName = "取消测试";
                    cancelOpts.TimeoutSeconds = 0.5;
                    cancelOpts.PollSeconds = 0.01;
                    JdpaintWaitOps.WaitUntil(delegate { return false; }, cancelOpts);
                }
                catch (JdpaintCancelledException)
                {
                    cancelThrew = true;
                }
                finally
                {
                    JdpaintCancelState.Clear();
                }
                Check("WaitOps cancel throws JdpaintCancelledException", cancelThrew, "expected JdpaintCancelledException");

                // 5. CaptureWindowDiagnostics(IntPtr.Zero) does not throw
                string diag = JdpaintWaitOps.CaptureWindowDiagnostics(IntPtr.Zero);
                Check(
                    "CaptureWindowDiagnostics zero safe",
                    !string.IsNullOrEmpty(diag) &&
                    diag.IndexOf("主窗=无", StringComparison.Ordinal) >= 0 &&
                    (diag.IndexOf("前台窗句柄=", StringComparison.Ordinal) >= 0 ||
                        diag.IndexOf("前台窗=无", StringComparison.Ordinal) >= 0 ||
                        diag.IndexOf("前台窗=读取失败", StringComparison.Ordinal) >= 0),
                    "diag=" + diag);

                // 6. SafeCancelIfAlive(IntPtr.Zero) is a safe no-op
                bool safeCancelNoThrow = true;
                try
                {
                    JdpaintWaitOps.SafeCancelIfAlive(IntPtr.Zero);
                }
                catch (Exception ex)
                {
                    safeCancelNoThrow = false;
                    Console.WriteLine("SafeCancelIfAlive threw: " + ex.Message);
                }
                Check("SafeCancelIfAlive zero no-op", safeCancelNoThrow, "unexpected exception");

                // 7. Closed GuardHwnd throws WindowError
                bool guardThrew = false;
                try
                {
                    JdpaintWaitOptions guardOpts = new JdpaintWaitOptions();
                    guardOpts.ActionName = "守卫测试";
                    guardOpts.GuardHwnd = new IntPtr(0x00DEAD01);
                    guardOpts.TimeoutSeconds = 0.2;
                    JdpaintWaitOps.WaitUntil(delegate { return false; }, guardOpts);
                }
                catch (WindowError)
                {
                    guardThrew = true;
                }
                Check("WaitOps closed GuardHwnd throws WindowError", guardThrew, "expected WindowError");

                // 8. TitleIsJdpaint521 case-insensitive
                Check("TitleIsJdpaint521 mixed case", Win32Input.TitleIsJdpaint521("jdpaint 5.21 ultimate - test.jd"), "expected true");
                Check("TitleIsJdpaint521 empty false", !Win32Input.TitleIsJdpaint521(""), "expected false");
            }
            finally
            {
                JdpaintCancelState.Clear();
            }
        }

        private static int Main()
        {
            _passed = 0;
            _failed = 0;

            TestStructSizes();
            TestHotkeyParsing();
            TestStartpointStateMachine();
            TestNodeEditButtonsWait();
            TestPathTemplateConstsAndDialogs();
            TestPathTemplateTreeLogic();
            TestSelectionProgressAndValidation();
            TestConfigPersistence();
            TestSharedRemoteMemoryLifecycle();
            TestPackTvItemWLayoutMatchesMarshal();
            TestMethodLibraryCachesAndCalibrationShortCircuit();
            TestJdpaintWaitOps();

            Console.WriteLine(string.Format("TOTAL: passed={0} failed={1}", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }
    }
}
