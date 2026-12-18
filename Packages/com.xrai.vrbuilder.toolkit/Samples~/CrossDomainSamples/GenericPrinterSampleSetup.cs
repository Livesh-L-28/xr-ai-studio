using System.Collections.Generic;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Samples
{
    /// <summary>
    /// Public Sample B: Generic Printer Maintenance runnable VR Builder process with MockAiAssistantProvider,
    /// InMemoryKnowledgeProvider, SemanticSceneObject, EvaluationProfile, and success/failure transitions.
    /// </summary>
    public class GenericPrinterSampleSetup : MonoBehaviour
    {
        [SerializeField] private bool autoRunOnStart = false;

        public IProcess BuiltProcess { get; private set; }
        public SemanticSceneObject PrinterTrayObject { get; private set; }
        public bool ProcessCompleted { get; private set; }

        private void Start()
        {
            if (autoRunOnStart)
            {
                StartCoroutine(RunSampleProcessCoroutine());
            }
        }

        public System.Collections.IEnumerator RunSampleProcessCoroutine(bool simulateObservedCompletion = true)
        {
            ProcessCompleted = false;
            IProcess proc = BuildSampleProcess();
            proc.LifeCycle.Activate();
            bool stateUpdated = false;
            bool chapterActivated = false;
            int frames = 0;
            while (proc.LifeCycle.Stage != Stage.Inactive && frames < 300)
            {
                proc.Update();
                if (proc.Data.FirstChapter.LifeCycle.Stage != Stage.Inactive)
                {
                    chapterActivated = true;
                }
                if (simulateObservedCompletion && !stateUpdated &&
                    proc.Data.FirstChapter.Data.Current == proc.Data.FirstChapter.Data.Steps[1])
                {
                    PrinterTrayObject.SetObservedValue("paper_loaded", "true");
                    stateUpdated = true;
                }
                if (chapterActivated && proc.Data.FirstChapter.LifeCycle.Stage == Stage.Inactive)
                {
                    break;
                }
                frames++;
                yield return null;
            }
            ProcessCompleted = proc.LifeCycle.Stage == Stage.Inactive || (chapterActivated && proc.Data.FirstChapter.LifeCycle.Stage == Stage.Inactive);
        }

        public IProcess BuildSampleProcess()
        {
            if (!RuntimeConfigurator.Exists)
            {
                gameObject.AddComponent<RuntimeConfigurator>();
            }
            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider();
            AiToolkitRuntimeRegistry.ContextProvider = new ContextManager { ApplicationId = "generic_printer_sample", ScopeKey = "printer_scope" };
            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence
                {
                    DocumentId = "printer-manual",
                    ChunkId = "printer-1",
                    SourceTitle = "Generic Printer Guide",
                    PageLabel = "3",
                    Content = "Open Tray 1 and load A4 paper before closing the tray.",
                    Provenance = "kb-printer"
                }
            });
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "printer-sample",
                Domain = "generic_printer",
                AllowedActions = new List<string> { "open_tray", "load_paper", "close_tray" },
                AllowedTargetObjects = new List<string> { "tray_1" }
            };

            PrinterTrayObject = gameObject.GetComponent<SemanticSceneObject>() ?? gameObject.AddComponent<SemanticSceneObject>();
            PrinterTrayObject.SetScopeKey("printer_scope");
            PrinterTrayObject.SemanticId = "tray_1";
            PrinterTrayObject.SetObservedValue("tray_closed", "true");
            PrinterTrayObject.SetObservedValue("paper_loaded", "false");
            PrinterTrayObject.SetTargetValue("paper_loaded", "true");

            IProcess proc = EntityFactory.CreateProcess("Generic Printer Sample");
            IStep askStep = EntityFactory.CreateStep("Ask Printer Guidance");
            IStep verifyStep = EntityFactory.CreateStep("Verify Paper Loaded");
            IStep failStep = EntityFactory.CreateStep("Handle Failure");

            askStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior("sess-printer-sample", "generic_printer", "ask"));
            askStep.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior("How do I load A4 paper?", "sess-printer-sample", "kb-printer"));

            askStep.Data.Transitions.Data.Transitions.Clear();
            ITransition okTrans = EntityFactory.CreateTransition();
            okTrans.Data.Conditions.Add(new AiResponseSucceededCondition("sess-printer-sample"));
            okTrans.Data.TargetStep = verifyStep;
            askStep.Data.Transitions.Data.Transitions.Add(okTrans);

            ITransition failTrans = EntityFactory.CreateTransition();
            failTrans.Data.Conditions.Add(new AiResponseFailedCondition("sess-printer-sample"));
            failTrans.Data.TargetStep = failStep;
            askStep.Data.Transitions.Data.Transitions.Add(failTrans);

            verifyStep.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior("sess-printer-sample", "load_paper", "tray_1"));
            verifyStep.Data.Transitions.Data.Transitions.Clear();
            ITransition doneTrans = EntityFactory.CreateTransition();
            doneTrans.Data.Conditions.Add(new ApprovedActionCondition("sess-printer-sample"));
            doneTrans.Data.Conditions.Add(new ObservedStateValidationCondition("tray_1", "paper_loaded", "true"));
            doneTrans.Data.TargetStep = null;
            verifyStep.Data.Transitions.Data.Transitions.Add(doneTrans);

            proc.Data.FirstChapter.Data.FirstStep = askStep;
            proc.Data.FirstChapter.Data.Steps.Add(askStep);
            proc.Data.FirstChapter.Data.Steps.Add(verifyStep);
            proc.Data.FirstChapter.Data.Steps.Add(failStep);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);
            BuiltProcess = proc;
            return proc;
        }
    }
}
