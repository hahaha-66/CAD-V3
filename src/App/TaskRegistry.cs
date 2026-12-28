using System;
using System.Collections.Generic;
using PureCS.Contracts;

namespace PureCS.App
{
    /// <summary>
    /// Immutable task descriptor tuple for Page 1 task cards.
    /// Mirrors V2 TaskRegistry.cad_page1_tuples() entries:
    /// (task_id, str(number), title, description).
    /// </summary>
    public sealed class TaskPage1Tuple
    {
        public readonly string TaskId;
        public readonly string Number;
        public readonly string Title;
        public readonly string Description;

        public TaskPage1Tuple(string taskId, string number, string title, string description)
        {
            TaskId = taskId ?? "";
            Number = number ?? "";
            Title = title ?? "";
            Description = description ?? "";
        }
    }

    /// <summary>
    /// Explicit static task plugin registry (L4).
    /// Zero UI, zero AutoCAD, zero Infra.Cad dependencies.
    /// Mirrored 1:1 from V2 src/app/registry.py and src/tasks/*/plugin.py.
    /// </summary>
    public sealed class TaskRegistry
    {
        private readonly Dictionary<string, TaskSpec> _specs;
        private readonly List<string> _registrationOrder;

        public static readonly TaskRegistry DEFAULT_REGISTRY;
        public static readonly TaskSpec[] CAD_TASK_SPECS;
        public static readonly TaskSpec[] JDPAINT_TASK_SPECS;
        public static readonly TaskSpec[] ALL_TASK_SPECS;

        static TaskRegistry()
        {
            // V2 Source: src/tasks/t1_bh/plugin.py:12-28
            TaskSpec bhSpec = new TaskSpec(
                "bh",
                1,
                "闭合多段线",
                "cad",
                "",
                new string[0],
                "2.1",
                null,
                null,
                true,
                1,
                "闭合多段线",
                "对未闭合多段线自动合并规整（模糊距离 8 mm）；先点选颜色基准并回车/空格确认，再框选目标区域并回车/空格执行。");

            // V2 Source: src/tasks/t2_inset/plugin.py:13-29
            TaskSpec insetSpec = new TaskSpec(
                "inset",
                2,
                "图形内缩",
                "cad",
                "",
                new string[] { Defaults.INSET_DEFAULT_LAYER },
                "2.2",
                null,
                null,
                true,
                2,
                "图形内缩",
                "先点选基准图形取颜色，再框选目标区域仅内缩区域内同色闭合图形（细笔画自动预跳过，每步选图均须回车/空格确认）。");

            // V2 Source: src/tasks/t3_cut/plugin.py:13-29
            TaskSpec cutSpec = new TaskSpec(
                "cut",
                3,
                "手动选图切割",
                "cad",
                "",
                new string[] { Defaults.CUT_DEFAULT_LAYER },
                "2.3",
                null,
                null,
                true,
                3,
                "手动切割",
                "先点选颜色基准，再点选参考切割线，最后框选目标区域；按参考线颜色匹配区域内相交线切割，按当前设置的切割留量处理。");

            // V2 Source: src/tasks/t4_align/plugin.py:13-29
            TaskSpec alignSpec = new TaskSpec(
                "align",
                4,
                "水平对齐",
                "cad",
                "",
                new string[] { Defaults.ALIGN_DEFAULT_LAYER },
                "2.4",
                null,
                null,
                true,
                4,
                "水平对齐",
                "点选基准图形与参考编号，再框选目标区域，生成白色水平对齐副本（自动补号仅写入水平对齐图层），原件保留。");

            // V2 Source: src/tasks/t5_layout/plugin.py:13-32
            TaskSpec layoutSpec = new TaskSpec(
                "layout",
                5,
                "排版对齐",
                "cad",
                "",
                new string[] { Defaults.LAYOUT_DEFAULT_LAYER, Defaults.FRAME_DEFAULT_LAYER },
                "2.5",
                null,
                null,
                true,
                5,
                "排版对齐",
                "点选/框选本次要排版的闭合图形，只排框选对象；旧排版结果层自动忽略，按设置参数铺满板框；图形编号在图形内部下方，板框下方居中显示材质/数量/客户；原件保留。");

            // V2 Source: src/tasks/t6_dimension/plugin.py:13-29
            TaskSpec dimensionSpec = new TaskSpec(
                "dimension",
                6,
                "一键标注尺寸",
                "cad",
                "",
                new string[] { Defaults.DIMENSION_DEFAULT_LAYER },
                "2.6",
                null,
                null,
                true,
                6,
                "标注尺寸",
                "先点选一个闭合图形作为颜色基准；匹配框选区域内同色闭合图形，自动标注长、宽或圆直径；原图保留。");

            // V2 Source: src/tasks/t7_overlap/plugin.py:12-28
            TaskSpec overlapSpec = new TaskSpec(
                "overlap",
                7,
                "删除重叠线/图形",
                "cad",
                "",
                new string[0],
                "2.7",
                null,
                null,
                true,
                7,
                "删除重叠",
                "处理框选区域内 LINE、CIRCLE、ARC、多段线；几何、图层、颜色完全相同的只保留一个，其余删除；原图不自动保存。");

            // V2 Source: src/tasks/t8_clean_impurity/plugin.py:13-32
            TaskSpec cleanImpuritySpec = new TaskSpec(
                "clean_impurity",
                8,
                "一键净图隔离",
                "cad",
                Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY,
                new string[] { Defaults.CLEAN_DEFAULT_LAYER, Defaults.CLEAN_OUTPUT_DEFAULT_LAYER },
                "2.8",
                null,
                null,
                true,
                8,
                "净图隔离",
                "选特征样本框选自动选图，左键点击自由增减选，回车原图层保留已选与标注/标题文字，其余杂质变灰置底锁定隔离，并可按提示一键删除。");

            // V2 Source: src/tasks/jdpaint_batch/plugin.py:13-26
            TaskSpec jdpaintSpec = new TaskSpec(
                "jdpaint_samecolor",
                9,
                "精雕同色刀路",
                "jdpaint",
                "Alt",
                new string[0],
                "",
                null,
                null,
                true,
                9,
                "同色刀路",
                "精雕 5.21 同色刀路批量生成与设置起点辅助。");

            // V2 Source: src/app/registry.py:86-102
            DEFAULT_REGISTRY = new TaskRegistry(new TaskSpec[]
            {
                bhSpec,
                insetSpec,
                cutSpec,
                alignSpec,
                layoutSpec,
                dimensionSpec,
                overlapSpec,
                cleanImpuritySpec,
                jdpaintSpec,
            });

            CAD_TASK_SPECS = DEFAULT_REGISTRY.ListSpecs("cad", SettingsSchema.DEFAULT_TASK_CARD_ORDER).ToArray();
            JDPAINT_TASK_SPECS = DEFAULT_REGISTRY.ListSpecs("jdpaint", null).ToArray();
            ALL_TASK_SPECS = DEFAULT_REGISTRY.ListSpecs(null, null).ToArray();
        }

        // V2 Source: src/app/registry.py:24-28 (__init__)
        public TaskRegistry()
            : this(null)
        {
        }

        // V2 Source: src/app/registry.py:24-28 (__init__)
        public TaskRegistry(IEnumerable<TaskSpec> specs)
        {
            _specs = new Dictionary<string, TaskSpec>(StringComparer.Ordinal);
            _registrationOrder = new List<string>();
            if (specs != null)
            {
                foreach (TaskSpec spec in specs)
                {
                    Register(spec);
                }
            }
        }

        // V2 Source: src/app/registry.py:30-38 (register)
        public TaskSpec Register(TaskSpec spec)
        {
            if (spec == null)
            {
                throw new ArgumentException("TaskSpec.task_id is required");
            }
            string taskId = spec.TaskId ?? "";
            if (taskId.Length == 0)
            {
                throw new ArgumentException("TaskSpec.task_id is required");
            }
            if (_specs.ContainsKey(taskId))
            {
                throw new ArgumentException("Duplicate task_id: " + taskId);
            }
            _specs[taskId] = spec;
            _registrationOrder.Add(taskId);
            return spec;
        }

        // V2 Source: src/app/registry.py:40-41 (has)
        public bool Has(string taskId)
        {
            return _specs.ContainsKey(taskId ?? "");
        }

        // V2 Source: src/app/registry.py:43-44 (get)
        public TaskSpec Get(string taskId)
        {
            return Get(taskId, null);
        }

        // V2 Source: src/app/registry.py:43-44 (get)
        public TaskSpec Get(string taskId, TaskSpec defaultValue)
        {
            TaskSpec spec;
            if (_specs.TryGetValue(taskId ?? "", out spec))
            {
                return spec;
            }
            return defaultValue;
        }

        private static int CompareByOrderThenId(TaskSpec a, TaskSpec b)
        {
            int cmp = a.Order.CompareTo(b.Order);
            if (cmp != 0)
            {
                return cmp;
            }
            return StringComparer.Ordinal.Compare(a.TaskId, b.TaskId);
        }

        // V2 Source: src/app/registry.py:46-66 (list_specs)
        public List<TaskSpec> ListSpecs()
        {
            return ListSpecs(null, null);
        }

        // V2 Source: src/app/registry.py:46-66 (list_specs)
        public List<TaskSpec> ListSpecs(string group)
        {
            return ListSpecs(group, null);
        }

        // V2 Source: src/app/registry.py:46-66 (list_specs)
        public List<TaskSpec> ListSpecs(string group, IList<string> order)
        {
            List<TaskSpec> items = new List<TaskSpec>();
            for (int i = 0; i < _registrationOrder.Count; i++)
            {
                TaskSpec spec = _specs[_registrationOrder[i]];
                if (group != null && spec.Group != group)
                {
                    continue;
                }
                items.Add(spec);
            }

            if (order != null)
            {
                Dictionary<string, TaskSpec> byId = new Dictionary<string, TaskSpec>(StringComparer.Ordinal);
                for (int i = 0; i < items.Count; i++)
                {
                    byId[items[i].TaskId] = items[i];
                }
                List<TaskSpec> ordered = new List<TaskSpec>(items.Count);
                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
                for (int i = 0; i < order.Count; i++)
                {
                    string key = order[i] ?? "";
                    TaskSpec matched;
                    if (byId.TryGetValue(key, out matched) && !seen.ContainsKey(key))
                    {
                        seen[key] = true;
                        ordered.Add(matched);
                    }
                }
                List<TaskSpec> remaining = new List<TaskSpec>();
                for (int i = 0; i < items.Count; i++)
                {
                    if (!seen.ContainsKey(items[i].TaskId))
                    {
                        remaining.Add(items[i]);
                    }
                }
                remaining.Sort(CompareByOrderThenId);
                ordered.AddRange(remaining);
                return ordered;
            }

            items.Sort(CompareByOrderThenId);
            return items;
        }

        // V2 Source: src/app/registry.py:68-71 (cad_task_ids)
        public string[] CadTaskIds()
        {
            return CadTaskIds(null);
        }

        // V2 Source: src/app/registry.py:68-71 (cad_task_ids)
        public string[] CadTaskIds(IList<string> order)
        {
            List<TaskSpec> specs = ListSpecs("cad", order);
            string[] ids = new string[specs.Count];
            for (int i = 0; i < specs.Count; i++)
            {
                ids[i] = specs[i].TaskId;
            }
            return ids;
        }

        // V2 Source: src/app/registry.py:73-77 (cad_page1_tuples)
        public TaskPage1Tuple[] CadPage1Tuples()
        {
            return CadPage1Tuples(null);
        }

        // V2 Source: src/app/registry.py:73-77 (cad_page1_tuples)
        public TaskPage1Tuple[] CadPage1Tuples(IList<string> order)
        {
            List<TaskSpec> specs = ListSpecs("cad", order);
            TaskPage1Tuple[] tuples = new TaskPage1Tuple[specs.Count];
            for (int i = 0; i < specs.Count; i++)
            {
                TaskSpec spec = specs[i];
                tuples[i] = new TaskPage1Tuple(
                    spec.TaskId,
                    spec.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    spec.Title,
                    spec.Description);
            }
            return tuples;
        }

        // V2 Source: src/app/registry.py:79-83 (cad_short_titles)
        public Dictionary<string, string> CadShortTitles()
        {
            List<TaskSpec> specs = ListSpecs("cad", null);
            Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < specs.Count; i++)
            {
                TaskSpec spec = specs[i];
                titles[spec.TaskId] = spec.ShortTitle.Length > 0 ? spec.ShortTitle : spec.Title;
            }
            return titles;
        }

        // V2 Source: src/app/registry.py:105-106 (get_task_spec)
        public static TaskSpec GetTaskSpec(string taskId)
        {
            return DEFAULT_REGISTRY.Get(taskId, null);
        }

        // V2 Source: src/app/registry.py:105-106 (get_task_spec)
        public static TaskSpec GetTaskSpec(string taskId, TaskSpec defaultValue)
        {
            return DEFAULT_REGISTRY.Get(taskId, defaultValue);
        }

        // V2 Source: src/app/registry.py:109-111 (list_cad_task_specs)
        public static List<TaskSpec> ListCadTaskSpecs()
        {
            return ListCadTaskSpecs(null);
        }

        // V2 Source: src/app/registry.py:109-111 (list_cad_task_specs)
        public static List<TaskSpec> ListCadTaskSpecs(IList<string> order)
        {
            IList<string> effOrder = order != null ? order : SettingsSchema.DEFAULT_TASK_CARD_ORDER;
            return DEFAULT_REGISTRY.ListSpecs("cad", effOrder);
        }

        // V2 Source: src/app/registry.py:114-115 (default_cad_task_order)
        public static string[] DefaultCadTaskOrder()
        {
            return DEFAULT_REGISTRY.CadTaskIds(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
        }

        // V2 Source: src/app/registry.py:118-120 (cad_page1_task_tuples)
        public static TaskPage1Tuple[] CadPage1TaskTuples()
        {
            return CadPage1TaskTuples(null);
        }

        // V2 Source: src/app/registry.py:118-120 (cad_page1_task_tuples)
        public static TaskPage1Tuple[] CadPage1TaskTuples(IList<string> order)
        {
            IList<string> effOrder = order != null ? order : SettingsSchema.DEFAULT_TASK_CARD_ORDER;
            return DEFAULT_REGISTRY.CadPage1Tuples(effOrder);
        }

        // V2 Source: src/app/registry.py:123-124 (cad_settings_tab_titles)
        public static Dictionary<string, string> CadSettingsTabTitles()
        {
            return DEFAULT_REGISTRY.CadShortTitles();
        }
    }
}
