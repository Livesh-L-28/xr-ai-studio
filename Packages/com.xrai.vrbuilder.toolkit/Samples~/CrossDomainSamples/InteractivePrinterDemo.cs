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
    /// Interactive 3D + Mouse HUD Printer Demonstration (Mock Provider).
    /// Reuses the exact same core toolkit with printer-specific configuration and knowledge.
    /// </summary>
    public class InteractivePrinterDemo : MonoBehaviour
    {
        private const string SessionId = "sess-interactive-printer";

        private SemanticSceneObject _trayObj;
        private Transform _trayTransform;
        private GameObject _paperVisual;
        private IProcess _process;
        private bool _trayOpen = false;
        private bool _paperLoaded = false;
        private bool _trayClosedAfterLoad = false;
        private bool _processCompleted = false;
        private string _questionInput = "How do I load A4 paper into Tray 1?";
        private string _lastActionFeedback = "No action attempted yet.";
        private EvaluationResult _lastEvalResult;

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
                Camera.main.transform.position = new Vector3(0f, 1.5f, -3.2f);
                Camera.main.transform.LookAt(new Vector3(0f, 0.8f, 0f));
            }

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "PrinterBody";
            body.transform.SetParent(transform, false);
            body.transform.position = new Vector3(0f, 0.8f, 0f);
            body.transform.localScale = new Vector3(1.5f, 1.0f, 1.1f);
            body.GetComponent<Renderer>().material.color = new Color(0.88f, 0.88f, 0.9f);

            GameObject tray = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tray.name = "PaperTray1";
            tray.transform.SetParent(transform, false);
            tray.transform.localScale = new Vector3(1.1f, 0.14f, 0.8f);
            tray.GetComponent<Renderer>().material.color = new Color(0.3f, 0.35f, 0.4f);
            _trayTransform = tray.transform;

            _paperVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _paperVisual.name = "A4PaperStack";
            _paperVisual.transform.SetParent(_trayTransform, false);
            _paperVisual.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            _paperVisual.transform.localScale = new Vector3(0.85f, 0.4f, 0.85f);
            _paperVisual.GetComponent<Renderer>().material.color = Color.white;
            _paperVisual.SetActive(false);

            _trayObj = gameObject.GetComponent<SemanticSceneObject>() ?? gameObject.AddComponent<SemanticSceneObject>();
            _trayObj.SetScopeKey("interactive_printer_scope");
            _trayObj.SemanticId = "tray_1";
        }

        public void ResetAndStartProcess()
        {
            StopAllCoroutines();
            AiSessionManager.ResetSession(SessionId);
            _trayOpen = false;
            _paperLoaded = false;
            _trayClosedAfterLoad = false;
            _processCompleted = false;
            _lastActionFeedback = "Process reset. Open Tray 1, load A4 paper, then close Tray 1.";
            _lastEvalResult = null;
            SyncVisualsAndObservedState();

            if (!RuntimeConfigurator.Exists)
            {
                gameObject.AddComponent<RuntimeConfigurator>();
            }

            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider();
            AiToolkitRuntimeRegistry.ContextProvider = new ContextManager
            {
                ApplicationId = "interactive_printer_demo",
                ScopeKey = "interactive_printer_scope"
            };
            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence
                {
                    DocumentId = "printer-manual",
                    ChunkId = "MOCK_CHUNK_01",
                    SourceTitle = "Generic Printer Maintenance Guide",
                    PageLabel = "3",
                    Content = "Open Tray 1, load A4 paper, and push Tray 1 closed until it clicks.",
                    Provenance = "kb-printer"
                }
            });
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "interactive-printer-profile",
                Domain = "generic_printer",
                AllowedActions = new List<string> { "open_tray", "load_paper", "close_tray" },
                AllowedTargetObjects = new List<string> { "tray_1" },
                ExpectedStateConditions = new Dictionary<string, string>
                {
                    { "observed:tray_1.paper_loaded", "true" },
                    { "observed:tray_1.tray_closed", "true" }
                }
            };

            _process = BuildProcess(_questionInput);
            StartCoroutine(RunProcessLoop());
        }

        private IProcess BuildProcess(string question)
        {
            IProcess proc = EntityFactory.CreateProcess("Interactive Printer Demo");
            IStep askStep = EntityFactory.CreateStep("Ask Printer Guidance");
            IStep verifyStep = EntityFactory.CreateStep("Verify Paper Loaded & Tray Closed");

            askStep.Data.Behaviors.Data.Behaviors.Add(new CaptureXrContextBehavior(SessionId, "generic_printer", "ask"));
            askStep.Data.Behaviors.Data.Behaviors.Add(new RequestGroundedGuidanceBehavior(question, SessionId, "kb-printer"));

            askStep.Data.Transitions.Data.Transitions.Clear();
            ITransition okTrans = EntityFactory.CreateTransition();
            okTrans.Data.Conditions.Add(new AiResponseSucceededCondition(SessionId));
            okTrans.Data.TargetStep = verifyStep;
            askStep.Data.Transitions.Data.Transitions.Add(okTrans);

            verifyStep.Data.Behaviors.Data.Behaviors.Add(new EvaluateAiResponseBehavior(SessionId, "load_paper", "tray_1"));
            verifyStep.Data.Transitions.Data.Transitions.Clear();
            ITransition doneTrans = EntityFactory.CreateTransition();
            doneTrans.Data.Conditions.Add(new ObservedStateValidationCondition("tray_1", "paper_loaded", "true"));
            doneTrans.Data.Conditions.Add(new ObservedStateValidationCondition("tray_1", "tray_closed", "true"));
            doneTrans.Data.TargetStep = null;
            verifyStep.Data.Transitions.Data.Transitions.Add(doneTrans);

            proc.Data.FirstChapter.Data.FirstStep = askStep;
            proc.Data.FirstChapter.Data.Steps.Add(askStep);
            proc.Data.FirstChapter.Data.Steps.Add(verifyStep);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);
            return proc;
        }

        private IEnumerator RunProcessLoop()
        {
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
        }

        public void OpenTray()
        {
            _trayOpen = true;
            _trayClosedAfterLoad = false;
            SyncVisualsAndObservedState();
            _lastActionFeedback = "Tray 1 opened.";
        }

        public void LoadPaper()
        {
            if (!_trayOpen)
            {
                _lastActionFeedback = "BLOCKED: Open Tray 1 before loading A4 paper.";
                return;
            }
            _paperLoaded = true;
            SyncVisualsAndObservedState();
            _lastActionFeedback = "A4 paper loaded into Tray 1.";
        }

        public void CloseTray()
        {
            _trayOpen = false;
            _trayClosedAfterLoad = _paperLoaded;
            SyncVisualsAndObservedState();
            _lastActionFeedback = _trayClosedAfterLoad ? "Tray 1 closed with paper loaded (Verified)." : "Tray 1 closed (empty).";
        }

        public void AttemptInvalidAction()
        {
            var badAction = new ProposedAction { ActionId = "flash_firmware", TargetObjectId = "tray_1" };
            ActionValidationResult res = ActionGuardrailValidator.ValidateAction(badAction, AiToolkitRuntimeRegistry.ActiveEvaluationProfile);
            _lastActionFeedback = $"INVALID ACTION REJECTED: {res.Reason}";
        }

        private void SyncVisualsAndObservedState()
        {
            if (_trayObj != null)
            {
                _trayObj.SetObservedValue("tray_closed", _trayOpen ? "false" : "true");
                _trayObj.SetObservedValue("paper_loaded", _paperLoaded ? "true" : "false");
            }
            if (_trayTransform != null)
            {
                _trayTransform.position = _trayOpen ? new Vector3(0f, 0.5f, -0.6f) : new Vector3(0f, 0.5f, -0.1f);
            }
            if (_paperVisual != null)
            {
                _paperVisual.SetActive(_paperLoaded);
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12, 12, 460, 480), "XR AI Toolkit — Printer Demo (Mock Provider)", GUI.skin.window);
            GUILayout.Label($"Current Step: {_process?.Data?.FirstChapter?.Data?.Current?.Data?.Name ?? (_processCompleted ? "Completed" : "Initializing")}");
            GUILayout.Label($"Context: tray_open={_trayOpen} | paper_loaded={_paperLoaded}");

            if (AiSessionManager.TryGetSession(SessionId, out AiSessionContext sess) && sess.LastResponse != null)
            {
                GUILayout.Label($"AI Instruction ({sess.LastResponse.ResponseOrigin}): {sess.LastResponse.Answer}");
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("1. Open Tray")) OpenTray();
            if (GUILayout.Button("2. Load A4 Paper")) LoadPaper();
            if (GUILayout.Button("3. Close Tray")) CloseTray();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Test Invalid Action (flash_firmware)")) AttemptInvalidAction();
            if (GUILayout.Button("Reset Demo")) ResetAndStartProcess();
            GUILayout.EndHorizontal();

            GUILayout.Label($"Action Status: {_lastActionFeedback}");
            GUILayout.Label($"Procedure Completed: {_processCompleted}");
            GUILayout.EndArea();
        }
    }
}
