using System;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class AudioOutputAcceptanceTests
    {
        [Test]
        public void AudioOutput_PortCompatibility_Serialization_And_DoctorQuickFix()
        {
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("text_to_speech", "audio_out", "audio_output", "audio_in"));
            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("text_input", "text_out", "audio_output", "audio_in"));

            var g = new WorkflowGraph { WorkflowName = "Audio Persistence" };
            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text", SampleInputText = "Hello" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            var tts = new WorkflowNode { NodeType = "text_to_speech", Title = "TTS", TtsEndpointUrl = "http://127.0.0.1:18990/tts" };
            g.Nodes.AddRange(new[] { txt, llm, tts });
            g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tts.NodeId, ToPortId = "text_in" });

            WorkflowDoctorReport doc = WorkflowDoctorService.Diagnose(g);
            Assert.IsTrue(doc.Items.Any(i => i.QuickFixId == "insert_audio_output"));
            Assert.IsTrue(WorkflowDoctorService.ApplyQuickFix(g, "insert_audio_output"));

            WorkflowNode ao = g.Nodes.First(n => n.NodeType == "audio_output");
            ao.AudioSourceObjectName = "Speaker_Main";
            ao.AudioVolume = 0.75f;
            ao.AudioSpatialBlend = 1.0f;
            ao.AudioPlaybackSpeed = 1.25f;

            WorkflowGraph reloaded = WorkflowGraph.FromJson(g.ToJson());
            WorkflowNode aoReloaded = reloaded.Nodes.First(n => n.NodeType == "audio_output");
            Assert.AreEqual("Speaker_Main", aoReloaded.AudioSourceObjectName);
            Assert.AreEqual(0.75f, aoReloaded.AudioVolume, 0.001f);
            Assert.AreEqual(1.0f, aoReloaded.AudioSpatialBlend, 0.001f);
            Assert.AreEqual(1.25f, aoReloaded.AudioPlaybackSpeed, 0.001f);
        }

        [Test]
        public void EndToEnd_VoiceAndText_To_TtsAndAudioOutput_And_FailedTtsPreservesText()
        {
            byte[] wav = WavUtility.EncodePcm16Wav(new[] { 0.2f, -0.2f, 0.3f, -0.3f }, 1, 16000);
            bool failTts = false;

            using (var listener = new HttpListener())
            {
                int port = 18988;
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();

                var cts = new CancellationTokenSource();
                Task loop = Task.Run(async () =>
                {
                    while (!cts.IsCancellationRequested)
                    {
                        try
                        {
                            HttpListenerContext ctx = await listener.GetContextAsync();
                            if (ctx.Request.Url.AbsolutePath == "/stt")
                            {
                                byte[] buf = Encoding.UTF8.GetBytes("{\"text\":\"Check econo power\"}");
                                ctx.Response.ContentType = "application/json";
                                await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length);
                            }
                            else if (ctx.Request.Url.AbsolutePath == "/tts")
                            {
                                if (failTts)
                                {
                                    ctx.Response.StatusCode = 500;
                                }
                                else
                                {
                                    ctx.Response.ContentType = "audio/wav";
                                    await ctx.Response.OutputStream.WriteAsync(wav, 0, wav.Length);
                                }
                            }
                            ctx.Response.Close();
                        }
                        catch { break; }
                    }
                });

                try
                {
                    var g = new WorkflowGraph { WorkflowName = "Voice + Chat + Audio" };
                    var stt = new WorkflowNode { NodeType = "speech_to_text", Title = "STT", SttEndpointUrl = $"http://127.0.0.1:{port}/stt" };
                    var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
                    var chat = new WorkflowNode { NodeType = "chat_output", Title = "Chat Output" };
                    var tts = new WorkflowNode { NodeType = "text_to_speech", Title = "TTS", TtsEndpointUrl = $"http://127.0.0.1:{port}/tts", TtsOptional = true };
                    var ao = new WorkflowNode { NodeType = "audio_output", Title = "Audio Output", AudioSourceObjectName = "SpeakerA" };

                    g.Nodes.AddRange(new[] { stt, llm, chat, tts, ao });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = stt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = chat.NodeId, ToPortId = "text_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tts.NodeId, ToPortId = "text_in" });
                    g.Edges.Add(new WorkflowEdge { FromNodeId = tts.NodeId, FromPortId = "audio_out", ToNodeId = ao.NodeId, ToPortId = "audio_in" });

                    // 1. Success: simultaneous text + audio output
                    WorkflowExecutionResult res = Task.Run(() => WorkflowRunner.ExecuteAsync(g, audioOverrideWav: wav)).GetAwaiter().GetResult();
                    Assert.IsTrue(res.Succeeded, res.ErrorMessage);
                    Assert.AreEqual("Check econo power", res.SubmittedQuestion);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(res.Answer));
                    Assert.AreEqual(wav.Length, res.SynthesizedAudioWav?.Length ?? 0);
                    Assert.IsTrue(res.Traces.Any(t => t.NodeTitle == "Chat Output" && t.Status == "Succeeded"));
                    Assert.IsTrue(res.Traces.Any(t => t.NodeTitle == "Audio Output" && t.Status == "Ready"), "Audio bytes are ready for a host player; no speaker playback is claimed.");

                    // 2. TTS failure preserves text answer
                    failTts = true;
                    WorkflowExecutionResult resFailTts = Task.Run(() => WorkflowRunner.ExecuteAsync(g, audioOverrideWav: wav)).GetAwaiter().GetResult();
                    Assert.IsTrue(resFailTts.Succeeded);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(resFailTts.Answer));
                    Assert.IsTrue(resFailTts.Traces.Any(t => t.NodeTitle == "TTS" && t.Status == "Failed"));
                    Assert.IsTrue(resFailTts.Traces.Any(t => t.NodeTitle == "Audio Output" && t.Status == "Skipped"));
                }
                finally
                {
                    cts.Cancel();
                    listener.Stop();
                }
            }
        }
    }
}
