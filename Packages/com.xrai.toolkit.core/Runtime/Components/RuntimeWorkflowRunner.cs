using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Vision;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Components
{
    /// <summary>Executes a saved workflow and can bind named host events to its trigger nodes.</summary>
    [AddComponentMenu("XR AI Toolkit/Runtime Workflow Runner")]
    public class RuntimeWorkflowRunner : MonoBehaviour
    {
        [SerializeField] private WorkflowAsset workflowAsset;
        [SerializeField] private AiObjectHighlighter highlighter;
        [SerializeField] private AiVoiceOutputComponent voiceOutput;
        [SerializeField] private Camera visionCamera;
        [SerializeField] private XraiVisionManagerProfileAsset visionProfile;
        [SerializeField, Range(64, 1920)] private int visionCaptureWidth = 640;
        [SerializeField, Range(64, 1080)] private int visionCaptureHeight = 480;

        public UnityEvent<string> OnAnswer = new UnityEvent<string>();
        public UnityEvent<string> OnError = new UnityEvent<string>();

        private CancellationTokenSource _cts;
        private readonly List<IDisposable> _eventSubscriptions = new List<IDisposable>();
        private EventTriggerRouter _eventRouter;
        private SynchronizationContext _unityContext;
        private int _runGeneration;
        public WorkflowExecutionResult LastResult { get; private set; }
        public bool IsRunning { get; private set; }

        private void Awake() => _unityContext = SynchronizationContext.Current;

        public void SetWorkflowAsset(WorkflowAsset asset)
        {
            workflowAsset = asset;
            BindEventTriggerRouter(_eventRouter);
        }

        public void SetVisionConfiguration(Camera sourceCamera, XraiVisionManagerProfileAsset profile)
        {
            visionCamera = sourceCamera;
            visionProfile = profile;
        }

        public void BindEventTriggerRouter(EventTriggerRouter router)
        {
            for (int i = 0; i < _eventSubscriptions.Count; i++) _eventSubscriptions[i]?.Dispose();
            _eventSubscriptions.Clear();
            _eventRouter = router;
            if (_eventRouter == null || workflowAsset == null) return;
            if (_unityContext == null) _unityContext = SynchronizationContext.Current;
            WorkflowGraph graph = workflowAsset.LoadGraph();
            if (graph?.Nodes == null) return;
            foreach (WorkflowNode trigger in graph.Nodes)
            {
                if (trigger == null || !string.Equals(trigger.NodeType, "trigger", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(trigger.TriggerEventName)) continue;
                _eventSubscriptions.Add(_eventRouter.SubscribeDisposable(trigger.TriggerEventName, payload =>
                {
                    var context = _unityContext;
                    if (context == null) return;
                    context.Post(_ => { if (this != null && isActiveAndEnabled) _ = RunAsync(payload); }, null);
                }));
            }
        }

        public void RunWithPrompt(string prompt) => _ = RunAsync(prompt);

        public void Stop()
        {
            if (_cts != null && !_cts.IsCancellationRequested) _cts.Cancel();
        }

        public async Task<WorkflowExecutionResult> RunAsync(string promptOverride = null, byte[] audioWav = null)
        {
            if (workflowAsset == null)
            {
                var missing = new WorkflowExecutionResult { Succeeded = false, ErrorMessage = "No WorkflowAsset assigned." };
                OnError?.Invoke(missing.ErrorMessage);
                return missing;
            }

            Stop();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            CancellationToken runToken = _cts.Token;
            int generation = Interlocked.Increment(ref _runGeneration);
            IsRunning = true;
            WorkflowGraph graph = null;
            try
            {
                graph = workflowAsset.LoadGraph();
                WorkflowExecutionResult res = await WorkflowRunner.ExecuteAsync(graph, promptOverride, null, null, runToken, audioWav,
                    CreateVisionHandler());
                if (this == null || generation != Volatile.Read(ref _runGeneration)) return res;
                LastResult = res;
                if (res.Succeeded)
                {
                    OnAnswer?.Invoke(res.Answer);
                    if (highlighter != null && res.StructuredPayload != null && !string.IsNullOrWhiteSpace(res.StructuredPayload.TargetObjectId))
                        highlighter.Highlight(res.StructuredPayload.TargetObjectId);

                    WorkflowNode audioOutNode = graph.Nodes?.Find(n => n.NodeType == "audio_output");
                    if (res.SynthesizedAudioWav != null && res.SynthesizedAudioWav.Length > 44)
                    {
                        if (audioOutNode != null)
                        {
                            AudioSource targetSrc = !string.IsNullOrWhiteSpace(audioOutNode.AudioSourceObjectName)
                                ? GameObject.Find(audioOutNode.AudioSourceObjectName)?.GetComponent<AudioSource>() : null;
                            if (targetSrc == null) targetSrc = GetComponent<AudioSource>();
                            if (voiceOutput == null) voiceOutput = GetComponent<AiVoiceOutputComponent>() ?? gameObject.AddComponent<AiVoiceOutputComponent>();
                            if (targetSrc != null) voiceOutput.Bind(targetSrc);
                            voiceOutput.ApplyAudioSettings(audioOutNode.AudioVolume, audioOutNode.AudioMute, audioOutNode.AudioSpatialBlend, audioOutNode.AudioPlaybackSpeed, audioOutNode.AudioInterruptPrevious);
                            if (audioOutNode.AudioAutoPlay) voiceOutput.PlayWavBytes(res.SynthesizedAudioWav);
                        }
                        else if (voiceOutput != null) voiceOutput.PlayWavBytes(res.SynthesizedAudioWav);
                    }
                    else if (voiceOutput != null && !string.IsNullOrWhiteSpace(res.Answer)) voiceOutput.Speak(res.Answer);
                }
                else
                {
                    if (highlighter != null) highlighter.ClearHighlight();
                    OnError?.Invoke(res.ErrorMessage);
                }
                return res;
            }
            catch (OperationCanceledException)
            {
                var cancelled = new WorkflowExecutionResult { Succeeded = false, LifecycleState = WorkflowLifecycleState.Cancelled, ErrorMessage = "Workflow execution was cancelled." };
                if (this != null && generation == Volatile.Read(ref _runGeneration)) { LastResult = cancelled; OnError?.Invoke(cancelled.ErrorMessage); }
                return cancelled;
            }
            catch (Exception)
            {
                var failed = new WorkflowExecutionResult { Succeeded = false, LifecycleState = WorkflowLifecycleState.Failed, ErrorMessage = "Workflow execution failed; inspect the workflow trace and diagnostics." };
                if (this != null && generation == Volatile.Read(ref _runGeneration)) { LastResult = failed; OnError?.Invoke(failed.ErrorMessage); }
                return failed;
            }
            finally
            {
                if (this != null && generation == Volatile.Read(ref _runGeneration)) IsRunning = false;
            }
        }

        private Func<WorkflowNode, string, CancellationToken, Task<string>> CreateVisionHandler()
        {
            if (visionProfile == null) return null;
            return async (node, prompt, token) =>
            {
                if (visionCamera == null) throw new InvalidOperationException("Assign a Unity Camera to the Runtime Workflow Runner for vision capture.");
                byte[] image = UnityCameraVisionCapture.CapturePng(visionCamera, visionCaptureWidth, visionCaptureHeight);
                VisionTaskKind task = visionProfile.task;
                if (!string.IsNullOrWhiteSpace(node?.VisionTask) && Enum.TryParse(node.VisionTask, true, out VisionTaskKind configuredTask))
                    task = configuredTask;
                var request = new VisionFrameRequest
                {
                    ImageBytes = image,
                    MimeType = "image/png",
                    Prompt = prompt ?? string.Empty,
                    Task = task,
                    ConfidenceThreshold = visionProfile.confidenceThreshold
                };
                using (var provider = new HttpVisionProviderClient(visionProfile.providerId, visionProfile.endpointUrl,
                    timeout: TimeSpan.FromSeconds(Math.Max(1, visionProfile.timeoutSeconds)), tokenEnvVar: visionProfile.bearerTokenEnvVarName))
                {
                    VisionAnalysisResult result = await provider.AnalyzeAsync(request, token).ConfigureAwait(false);
                    if (result == null || !result.Succeeded)
                        throw new InvalidOperationException(result?.ErrorMessage ?? "Vision provider returned no successful analysis.");
                    if (!string.IsNullOrWhiteSpace(result.SummaryText)) return result.SummaryText;
                    if (!string.IsNullOrWhiteSpace(result.ExtractedOcrText)) return result.ExtractedOcrText;
                    if (result.Detections != null && result.Detections.Count > 0)
                        return string.Join("; ", result.Detections.FindAll(item => item != null).ConvertAll(item =>
                            item.Label + " (" + item.Confidence.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")" +
                            (string.IsNullOrWhiteSpace(item.MappedSceneEntityId) ? string.Empty : " [" + item.MappedSceneEntityId + "]")));
                    throw new InvalidOperationException("Vision provider returned no scene-grounding information.");
                }
            };
        }

        private void OnDestroy()
        {
            Stop();
            _cts?.Dispose();
            for (int i = 0; i < _eventSubscriptions.Count; i++) _eventSubscriptions[i]?.Dispose();
            _eventSubscriptions.Clear();
        }
    }
}
