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
    /// Public Sample A: Generic Equipment runnable VR Builder process with MockAiAssistantProvider,
    /// InMemoryKnowledgeProvider, SemanticSceneObject, EvaluationProfile, and success/failure transitions.
    /// </summary>
    public class GenericEquipmentSampleSetup : MonoBehaviour
    {
        [SerializeField] private bool autoRunOnStart = false;

        public IProcess BuiltProcess { get; private set; }
        public SemanticSceneObject EquipmentObject { get; private set; }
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
                    proc.Data.FirstChapter.Data.Current?.Data?.Name == "Verify Observed Power State")
                {
                    EquipmentObject.SetObservedValue("power", "on");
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
            AiToolkitRuntimeRegistry.ContextProvider = new ContextManager { ApplicationId = "generic_equipment_sample", ScopeKey = "equip_scope" };
            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence
                {
                    DocumentId = "equip-manual",
                    ChunkId = "equip-1",
                    SourceTitle = "Generic Equipment Guide",
                    PageLabel = "1",
                    Content = "Close the access panel before toggling main power.",
                    Provenance = "kb-equipment"
                }
            });
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "equip-sample",
                Domain = "generic_equipment",
                AllowedActions = new List<string> { "toggle_power", "close_panel" },
                AllowedTargetObjects = new List<string> { "equip_panel" },
                RequiredPreconditions = new Dictionary<string, string> { { "observed:equip_panel.panel_closed", "true" } }
            };

            EquipmentObject = gameObject.GetComponent<SemanticSceneObject>() ?? gameObject.AddComponent<SemanticSceneObject>();
            EquipmentObject.SetScopeKey("equip_scope");
            EquipmentObject.SemanticId = "equip_panel";
            EquipmentObject.SetObservedValue("panel_closed", "true");
            EquipmentObject.SetObservedValue("power", "off");
            EquipmentObject.SetTargetValue("power", "on");

            IProcess proc = EntityFactory.CreateProcess("Generic Equipment Sample");
            IStep askStep = EntityFactory.CreateStep("Ask Equipment Guidance");
            IStep clarStep = EntityFactory.CreateStep("Supply Clarification Context");
            IStep verifyStep = EntityFactory.CreateStep("Verify Observed Power State");
            IStep failStep = EntityFactory.CreateStep("Handle Failure");

            askStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior("sess-equip-sample", "generic_equipment", "ask"));
            askStep.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior("How do I power on the unit?", "sess-equip-sample", "kb-equipment"));

            askStep.Data.Transitions.Data.Transitions.Clear();
            ITransition okTrans = EntityFactory.CreateTransition();
            okTrans.Data.Conditions.Add(new AiResponseSucceededCondition("sess-equip-sample"));
            okTrans.Data.TargetStep = verifyStep;
            askStep.Data.Transitions.Data.Transitions.Add(okTrans);

            ITransition clarTrans = EntityFactory.CreateTransition();
            clarTrans.Data.Conditions.Add(new AiClarificationRequiredCondition("sess-equip-sample"));
            clarTrans.Data.TargetStep = clarStep;
            askStep.Data.Transitions.Data.Transitions.Add(clarTrans);

            ITransition failTrans = EntityFactory.CreateTransition();
            failTrans.Data.Conditions.Add(new AiResponseFailedCondition("sess-equip-sample"));
            failTrans.Data.TargetStep = failStep;
            askStep.Data.Transitions.Data.Transitions.Add(failTrans);

            clarStep.Data.Behaviors.Data.Behaviors.Add(new UpdateSessionContextBehavior("sess-equip-sample", "equip_panel", "select_target_after_clarification"));
            clarStep.Data.Transitions.Data.Transitions.Clear();
            ITransition retryTrans = EntityFactory.CreateTransition();
            retryTrans.Data.TargetStep = askStep;
            clarStep.Data.Transitions.Data.Transitions.Add(retryTrans);

            verifyStep.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior("sess-equip-sample", "toggle_power", "equip_panel"));
            verifyStep.Data.Transitions.Data.Transitions.Clear();
            ITransition doneTrans = EntityFactory.CreateTransition();
            doneTrans.Data.Conditions.Add(new ApprovedActionCondition("sess-equip-sample"));
            doneTrans.Data.Conditions.Add(new ObservedStateValidationCondition("equip_panel", "power", "on"));
            doneTrans.Data.TargetStep = null;
            verifyStep.Data.Transitions.Data.Transitions.Add(doneTrans);

            proc.Data.FirstChapter.Data.FirstStep = askStep;
            proc.Data.FirstChapter.Data.Steps.Add(askStep);
            proc.Data.FirstChapter.Data.Steps.Add(clarStep);
            proc.Data.FirstChapter.Data.Steps.Add(verifyStep);
            proc.Data.FirstChapter.Data.Steps.Add(failStep);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);
            BuiltProcess = proc;
            return proc;
        }
    }
}
