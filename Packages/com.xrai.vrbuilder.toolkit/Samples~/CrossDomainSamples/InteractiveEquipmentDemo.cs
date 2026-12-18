using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Samples
{
    /// <summary>
    /// Interactive 3D + Mouse HUD Equipment Demonstration (Mock Provider).
    /// Demonstrates: Question -> Context Capture -> Grounded Guidance + Citations ->
    /// Action Guardrails (including Invalid Action rejection) -> User Interaction ->
    /// Observed-State Verification -> VR Builder Process Completion -> Evaluation Output.
    /// </summary>
    public class InteractiveEquipmentDemo : MonoBehaviour
    {
        private const string SessionId = "sess-interactive-equip";

        private SemanticSceneObject _equipObj;
        private Renderer _panelRenderer;
        private Renderer _indicatorRenderer;
        private Transform _panelTransform;
        private IProcess _process;
        private bool _panelClosed = false;
        private bool _powerOn = false;
        private bool _processStarted = false;
        private bool _processCompleted = false;
        private string _questionInput = "How do I safely power on the equipment?";
        private string _lastActionFeedback = "No action attempted yet.";
        private EvaluationResult _lastEvalResult;
        private readonly List<EvaluationResult> _evalHistory = new List<EvaluationResult>();

        public bool ProcessCompleted => _processCompleted;
        public string LastActionFeedback => _lastActionFeedback;

        private void Start()
        {
            BuildEnvironment();
            ResetAndStartProcess();
        }

        private void BuildEnvironment()
        {
            if (Camera.main != null)
            {
                Camera.main.transform.position = new Vector3(0f, 1.4f, -3.5f);
                Camera.main.transform.LookAt(new Vector3(0f, 1.0f, 0f));
            }

            GameObject cabinet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabinet.name = "EquipmentCabinet";
            cabinet.transform.SetParent(transform, false);
            cabinet.transform.position = new Vector3(0f, 1f, 0f);
            cabinet.transform.localScale = new Vector3(1.4f, 1.8f, 0.9f);
            cabinet.GetComponent<Renderer>().material.color = new Color(0.25f, 0.28f, 0.32f);

            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "AccessPanel";
            panel.transform.SetParent(transform, false);
            panel.transform.position = new Vector3(-0.45f, 1f, -0.52f);
            panel.transform.localScale = new Vector3(0.7f, 1.2f, 0.08f);
            _panelTransform = panel.transform;
            _panelRenderer = panel.GetComponent<Renderer>();
            _panelRenderer.material.color = new Color(0.85f, 0.55f, 0.15f);

            GameObject btn = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            btn.name = "PowerButton";
            btn.transform.SetParent(transform, false);
            btn.transform.position = new Vector3(0.45f, 1.2f, -0.48f);
            btn.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            btn.transform.localScale = new Vector3(0.18f, 0.06f, 0.18f);
            btn.GetComponent<Renderer>().material.color = Color.red;

            GameObject indicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            indicator.name = "PowerStatusIndicator";
            indicator.transform.SetParent(transform, false);
            indicator.transform.position = new Vector3(0.45f, 1.48f, -0.48f);
            indicator.transform.localScale = Vector3.one * 0.16f;
            _indicatorRenderer = indicator.GetComponent<Renderer>();
            _indicatorRenderer.material.color = Color.gray;

            _equipObj = gameObject.GetComponent<SemanticSceneObject>() ?? gameObject.AddComponent<SemanticSceneObject>();
            _equipObj.SetScopeKey("interactive_equip_scope");
            _equipObj.SemanticId = "equip_panel";
        }

        public void ResetAndStartProcess()
        {
            StopAllCoroutines();
            AiSessionManager.ResetSession(SessionId);
            _panelClosed = false;
            _powerOn = false;
            _processCompleted = false;
            _lastActionFeedback = "Process reset. Ask AI for guidance or perform interactions.";
            _lastEvalResult = null;
            SyncVisualsAndObservedState();

            if (!RuntimeConfigurator.Exists)
            {
                gameObject.AddComponent<RuntimeConfigurator>();
            }

            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider();
            AiToolkitRuntimeRegistry.ContextProvider = new ContextManager
            {
                ApplicationId = "interactive_equipment_demo",
                ScopeKey = "interactive_equip_scope"
            };
            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence
                {
                    DocumentId = "equip-manual",
                    ChunkId = "MOCK_CHUNK_01",
                    SourceTitle = "Generic Equipment Operating Guide",
                    PageLabel = "4",
                    Content = "Close the access panel before pressing the main power button.",
                    Provenance = "kb-equipment"
                }
            });
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "interactive-equip-profile",
                Domain = "generic_equipment",
                AllowedActions = new List<string> { "close_panel", "toggle_power" },
                AllowedTargetObjects = new List<string> { "equip_panel" },
                RequiredPreconditions = new Dictionary<string, string> { { "observed:equip_panel.panel_closed", "true" } },
                ExpectedStateConditions = new Dictionary<string, string> { { "observed:equip_panel.power", "on" } }
            };

            _process = BuildProcess(_questionInput);
            StartCoroutine(RunProcessLoop());
        }

        private IProcess BuildProcess(string question)
        {
            IProcess proc = EntityFactory.CreateProcess("Interactive Equipment Demo");
            IStep askStep = EntityFactory.CreateStep("Ask Equipment Guidance");
            IStep verifyStep = EntityFactory.CreateStep("Verify Observed Power State");
            IStep failStep = EntityFactory.CreateStep("Handle Failure");

            askStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior(SessionId, "generic_equipment", "ask"));
            askStep.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior(question, SessionId, "kb-equipment"));

            askStep.Data.Transitions.Data.Transitions.Clear();
            ITransition okTrans = EntityFactory.CreateTransition();
            okTrans.Data.Conditions.Add(new AiResponseSucceededCondition(SessionId));
            okTrans.Data.TargetStep = verifyStep;
            askStep.Data.Transitions.Data.Transitions.Add(okTrans);

            ITransition failTrans = EntityFactory.CreateTransition();
            failTrans.Data.Conditions.Add(new AiResponseFailedCondition(SessionId));
            failTrans.Data.TargetStep = failStep;
            askStep.Data.Transitions.Data.Transitions.Add(failTrans);

            verifyStep.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior(SessionId, "toggle_power", "equip_panel"));
            verifyStep.Data.Transitions.Data.Transitions.Clear();
            ITransition doneTrans = EntityFactory.CreateTransition();
            doneTrans.Data.Conditions.Add(new ObservedStateValidationCondition("equip_panel", "power", "on"));
            doneTrans.Data.TargetStep = null;
            verifyStep.Data.Transitions.Data.Transitions.Add(doneTrans);

            proc.Data.FirstChapter.Data.FirstStep = askStep;
            proc.Data.FirstChapter.Data.Steps.Add(askStep);
            proc.Data.FirstChapter.Data.Steps.Add(verifyStep);
            proc.Data.FirstChapter.Data.Steps.Add(failStep);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);
            return proc;
        }

        private IEnumerator RunProcessLoop()
        {
            _processStarted = true;
            _process.LifeCycle.Activate();
            bool chapterActive = false;
            while (_process.LifeCycle.Stage != Stage.Inactive)
            {
                _process.Update();
                if (_process.Data.FirstChapter.LifeCycle.Stage != Stage.Inactive) chapterActive = true;
                if (chapterActive && _process.Data.FirstChapter.LifeCycle.Stage == Stage.Inactive) break;
                yield return null;
            }
            _processCompleted = true;
            EvaluateCurrentState("toggle_power", "Succeeded");
        }

        public void TogglePanel()
        {
            _panelClosed = !_panelClosed;
            SyncVisualsAndObservedState();
            _lastActionFeedback = _panelClosed ? "Access panel closed." : "Access panel opened.";
        }

        public void AttemptPowerToggle()
        {
            var action = new ProposedAction { ActionId = "toggle_power", TargetObjectId = "equip_panel" };
            ActionValidationResult actVal = ActionGuardrailValidator.ValidateAction(action, AiToolkitRuntimeRegistry.ActiveEvaluationProfile);
            Dictionary<string, string> obs = CaptureObservedDict();
            SopPreconditionResult precond = ActionGuardrailValidator.EvaluatePreconditions("equip-sop", AiToolkitRuntimeRegistry.ActiveEvaluationProfile, obs);

            if (!actVal.IsPermitted)
            {
                _lastActionFeedback = $"REJECTED: {actVal.Reason}";
                return;
            }
            if (!precond.Satisfied)
            {
                _lastActionFeedback = $"BLOCKED (Precondition): Close access panel first ({string.Join(", ", precond.UnmetPreconditions)}).";
                return;
            }

            _powerOn = !_powerOn;
            SyncVisualsAndObservedState();
            _lastActionFeedback = _powerOn ? "Power turned ON (Verified)." : "Power turned OFF.";
        }

        public void AttemptInvalidAction()
        {
            var badAction = new ProposedAction { ActionId = "disassemble_unit", TargetObjectId = "equip_panel" };
            ActionValidationResult res = ActionGuardrailValidator.ValidateAction(badAction, AiToolkitRuntimeRegistry.ActiveEvaluationProfile);
            _lastActionFeedback = $"INVALID ACTION REJECTED: {res.Reason}";
            EvaluateCurrentState("disassemble_unit", "ValidationFailed", badAction);
        }

        private void EvaluateCurrentState(string actionId, string expected, ProposedAction overrideAction = null)
        {
            if (!AiSessionManager.TryGetSession(SessionId, out AiSessionContext sess)) return;
            var tc = new EvaluationTestCase
            {
                TestCaseId = $"equip-{_evalHistory.Count + 1}",
                Domain = "generic_equipment",
                EvaluationMode = "mock",
                ExpectedResult = expected,
                ProposedAction = overrideAction ?? new ProposedAction { ActionId = actionId, TargetObjectId = "equip_panel" },
                ObservedState = CaptureObservedDict()
            };
            _lastEvalResult = new EvaluationRunner().EvaluateSingle(tc, AiToolkitRuntimeRegistry.ActiveEvaluationProfile, "MockAiAssistantProvider",
                new AiQueryRequest { RequestId = sess.ActiveRequestId ?? "r1", SessionId = SessionId, Context = sess.LastContextSnapshot },
                expected == "ValidationFailed"
                    ? new AiQueryResponse { RequestId = sess.ActiveRequestId ?? "r1", SessionId = SessionId, Status = AiRequestStatus.ValidationFailed, Error = new AiError { Code = "ACTION_REJECTED", Message = _lastActionFeedback } }
                    : sess.LastResponse);
            _evalHistory.Add(_lastEvalResult);
        }

        private Dictionary<string, string> CaptureObservedDict() => new Dictionary<string, string>
        {
            { "observed:equip_panel.panel_closed", _panelClosed ? "true" : "false" },
            { "observed:equip_panel.power", _powerOn ? "on" : "off" }
        };

        private void SyncVisualsAndObservedState()
        {
            if (_equipObj != null)
            {
                _equipObj.SetObservedValue("panel_closed", _panelClosed ? "true" : "false");
                _equipObj.SetObservedValue("power", _powerOn ? "on" : "off");
            }
            if (_panelTransform != null)
            {
                _panelTransform.position = _panelClosed ? new Vector3(0f, 1f, -0.46f) : new Vector3(-0.45f, 1f, -0.52f);
                _panelRenderer.material.color = _panelClosed ? new Color(0.2f, 0.65f, 0.35f) : new Color(0.85f, 0.55f, 0.15f);
            }
            if (_indicatorRenderer != null)
            {
                _indicatorRenderer.material.color = _powerOn ? Color.green : Color.gray;
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12, 12, 460, 560), "XR AI Toolkit — Equipment Demo (Mock Provider)", GUI.skin.window);
            GUILayout.Label($"Current Step: {_process?.Data?.FirstChapter?.Data?.Current?.Data?.Name ?? (_processCompleted ? "Completed" : "Initializing")}");
            GUILayout.Label($"Context: panel_closed={_panelClosed} | power={(_powerOn ? "on" : "off")}");

            GUILayout.BeginHorizontal();
            _questionInput = GUILayout.TextField(_questionInput, GUILayout.Width(320));
            if (GUILayout.Button("Ask AI")) ResetAndStartProcess();
            GUILayout.EndHorizontal();

            if (AiSessionManager.TryGetSession(SessionId, out AiSessionContext sess) && sess.LastResponse != null)
            {
                GUILayout.Label($"AI Response ({sess.LastResponse.ResponseOrigin}): {sess.LastResponse.Answer}");
                GUILayout.Label($"Citations: {sess.LastResponse.Citations?.Count ?? 0} | Verified(Backend): {sess.LastValidation?.BackendReportedVerified ?? false} | Independent: {sess.LastValidation?.IndependentlyVerified ?? false}");
            }

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_panelClosed ? "Open Access Panel" : "Close Access Panel")) TogglePanel();
            if (GUILayout.Button("Toggle Power Button")) AttemptPowerToggle();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Test Invalid Action (disassemble_unit)")) AttemptInvalidAction();
            if (GUILayout.Button("Reset Demo")) ResetAndStartProcess();
            GUILayout.EndHorizontal();

            GUILayout.Label($"Action Status: {_lastActionFeedback}");
            if (_lastEvalResult != null)
            {
                GUILayout.Label($"Latest Eval: {_lastEvalResult.TestCaseId} Passed={_lastEvalResult.Passed} Action={_lastEvalResult.ActionValidationStatus} State={_lastEvalResult.StateVerificationStatus}");
            }
            GUILayout.Label($"Procedure Completed: {_processCompleted} | Recorded Evals: {_evalHistory.Count}");
            GUILayout.EndArea();
        }
    }
}
