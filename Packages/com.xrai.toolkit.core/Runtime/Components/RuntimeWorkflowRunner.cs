using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Components
{
    /// <summary>
    /// Executes a saved WorkflowAsset at runtime in Unity Play Mode, bridging optional
    /// AiObjectHighlighter, AiActionControllerComponent, and AiVoiceOutputComponent.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/Runtime Workflow Runner")]
    public class RuntimeWorkflowRunner : MonoBehaviour
    {
        [SerializeField] private WorkflowAsset workflowAsset;
        [SerializeField] private AiObjectHighlighter highlighter;
        [SerializeField] private AiVoiceOutputComponent voiceOutput;

        public UnityEvent<string> OnAnswer = new UnityEvent<string>();
        public UnityEvent<string> OnError = new UnityEvent<string>();

        private CancellationTokenSource _cts;
        public WorkflowExecutionResult LastResult { get; private set; }
        public bool IsRunning { get; private set; }

        public void SetWorkflowAsset(WorkflowAsset asset) => workflowAsset = asset;

        public void RunWithPrompt(string prompt) => _ = RunAsync(prompt);

        public void Stop()
        {
            if (_cts != null && !_cts.IsCancellationRequested) _cts.Cancel();
        }

        public async Task<WorkflowExecutionResult> RunAsync(string promptOverride = null, byte[] audioWav = null)
        {
            if (workflowAsset == null)
            {
                var err = new WorkflowExecutionResult { Succeeded = false, ErrorMessage = "No WorkflowAsset assigned." };
                OnError?.Invoke(err.ErrorMessage);
                return err;
            }

            Stop();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            IsRunning = true;

            WorkflowGraph graph = workflowAsset.LoadGraph();
            WorkflowExecutionResult res = await WorkflowRunner.ExecuteAsync(
                graph,
                promptOverride,
                null,
                null,
                _cts.Token,
                audioWav);

            IsRunning = false;
            if (this == null) return res;
            LastResult = res;

            if (res.Succeeded)
            {
                OnAnswer?.Invoke(res.Answer);
                if (highlighter != null && res.StructuredPayload != null && !string.IsNullOrWhiteSpace(res.StructuredPayload.TargetObjectId))
                {
                    highlighter.Highlight(res.StructuredPayload.TargetObjectId);
                }

                WorkflowNode audioOutNode = graph.Nodes?.Find(n => n.NodeType == "audio_output");
                if (res.SynthesizedAudioWav != null && res.SynthesizedAudioWav.Length > 44)
                {
                    if (audioOutNode != null)
                    {
                        AudioSource targetSrc = !string.IsNullOrWhiteSpace(audioOutNode.AudioSourceObjectName)
                            ? GameObject.Find(audioOutNode.AudioSourceObjectName)?.GetComponent<AudioSource>()
                            : null;
                        if (targetSrc == null) targetSrc = GetComponent<AudioSource>();

                        if (voiceOutput == null) voiceOutput = GetComponent<AiVoiceOutputComponent>() ?? gameObject.AddComponent<AiVoiceOutputComponent>();
                        if (targetSrc != null) voiceOutput.Bind(targetSrc);
                        voiceOutput.ApplyAudioSettings(audioOutNode.AudioVolume, audioOutNode.AudioMute, audioOutNode.AudioSpatialBlend, audioOutNode.AudioPlaybackSpeed, audioOutNode.AudioInterruptPrevious);
                        if (audioOutNode.AudioAutoPlay) voiceOutput.PlayWavBytes(res.SynthesizedAudioWav);
                    }
                    else if (voiceOutput != null)
                    {
                        voiceOutput.PlayWavBytes(res.SynthesizedAudioWav);
                    }
                }
                else if (voiceOutput != null && !string.IsNullOrWhiteSpace(res.Answer))
                {
                    voiceOutput.Speak(res.Answer);
                }
            }
            else
            {
                if (highlighter != null) highlighter.ClearHighlight();
                OnError?.Invoke(res.ErrorMessage);
            }
            return res;
        }

        private void OnDestroy()
        {
            Stop();
            _cts?.Dispose();
        }
    }
}
