using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor;
using VRBuilder.Core.Editor.ProcessAssets;

namespace XRAI.Toolkit.VRBuilder.Editor.Workflows
{
    /// <summary>
    /// Deterministic, non-overlapping graph layout for VR Builder chapters and processes.
    /// Uses official StepMetadata.Position and ChapterMetadata.EntryNodePosition.
    /// </summary>
    public static class ProcessGraphAutoLayout
    {
        public const float DefaultHorizontalSpacing = 360f;
        public const float DefaultVerticalSpacing = 190f;

        public static void ArrangeProcess(IProcess process, float horizontalSpacing = DefaultHorizontalSpacing, float verticalSpacing = DefaultVerticalSpacing)
        {
            if (process?.Data == null) return;

            var visited = new HashSet<IChapter>();
            if (process.Data.FirstChapter != null && visited.Add(process.Data.FirstChapter))
            {
                ArrangeChapter(process.Data.FirstChapter, horizontalSpacing, verticalSpacing);
            }

            if (process.Data.Chapters != null)
            {
                foreach (IChapter ch in process.Data.Chapters)
                {
                    if (ch != null && visited.Add(ch))
                    {
                        ArrangeChapter(ch, horizontalSpacing, verticalSpacing);
                    }
                }
            }
        }

        public static void ArrangeChapter(IChapter chapter, float horizontalSpacing = DefaultHorizontalSpacing, float verticalSpacing = DefaultVerticalSpacing)
        {
            if (chapter?.Data == null) return;

            if (chapter.ChapterMetadata != null)
            {
                chapter.ChapterMetadata.EntryNodePosition = new Vector2(0f, verticalSpacing * 0.8f);
            }

            IList<IStep> steps = chapter.Data.Steps;
            if (steps == null || steps.Count == 0) return;

            var stepDepth = new Dictionary<IStep, int>();
            var queue = new Queue<IStep>();

            IStep root = chapter.Data.FirstStep ?? steps[0];
            if (root != null)
            {
                stepDepth[root] = 0;
                queue.Enqueue(root);
            }

            while (queue.Count > 0)
            {
                IStep current = queue.Dequeue();
                int depth = stepDepth[current];
                IList<ITransition> transitions = current.Data?.Transitions?.Data?.Transitions;
                if (transitions == null) continue;

                foreach (ITransition t in transitions)
                {
                    IStep target = t?.Data?.TargetStep;
                    if (target != null && !stepDepth.ContainsKey(target))
                    {
                        stepDepth[target] = depth + 1;
                        queue.Enqueue(target);
                    }
                }
            }

            int maxDepth = 0;
            foreach (int d in stepDepth.Values)
            {
                if (d > maxDepth) maxDepth = d;
            }

            foreach (IStep s in steps)
            {
                if (s != null && !stepDepth.ContainsKey(s))
                {
                    stepDepth[s] = maxDepth + 1;
                }
            }

            var rowCountByDepth = new Dictionary<int, int>();
            foreach (IStep s in steps)
            {
                if (s == null) continue;
                int depth = stepDepth[s];
                rowCountByDepth.TryGetValue(depth, out int row);
                rowCountByDepth[depth] = row + 1;

                if (s.StepMetadata != null)
                {
                    s.StepMetadata.Position = new Vector2((depth + 1) * horizontalSpacing, row * verticalSpacing);
                }
            }
        }

        [MenuItem("Tools/XR AI Toolkit/Arrange Active Process Layout")]
        public static void ArrangeActiveProcessLayout()
        {
            IProcess proc = GlobalEditorHandler.GetCurrentProcess();
            if (proc == null && RuntimeConfigurator.Exists)
            {
                string selected = RuntimeConfigurator.Instance.GetSelectedProcess();
                if (!string.IsNullOrEmpty(selected))
                {
                    proc = ProcessAssetManager.Load(ProcessAssetUtils.GetProcessNameFromPath(selected));
                }
            }

            if (proc == null)
            {
                Debug.LogWarning("[XRAI] No active or selected VR Builder process found to arrange.");
                return;
            }

            ArrangeProcess(proc);
            ProcessAssetManager.Save(proc);
            AssetDatabase.Refresh();
            Debug.Log($"[XRAI] Arranged layout for process '{proc.Data.Name}' and saved.");
        }
    }
}
