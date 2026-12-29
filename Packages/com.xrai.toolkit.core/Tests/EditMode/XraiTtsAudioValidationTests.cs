using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiTtsAudioValidationTests
    {
        private sealed class Handler : HttpMessageHandler
        {
            public byte[] Bytes;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) });
        }
        private static byte[] Pcm()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(40);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(24000); writer.Write(48000);
                writer.Write((short)2); writer.Write((short)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(4);
                writer.Write((short)200); writer.Write((short)-200);
                return stream.ToArray();
            }
        }

        [TestCase("valid", true)]
        [TestCase("html", false)]
        [TestCase("truncated", false)]
        [TestCase("length", false)]
        [TestCase("float", false)]
        [TestCase("rate", false)]
        [TestCase("alignment", false)]
        public async Task RestTts_ValidatesActualPcmAudioBeforeReportingSuccess(string corruption, bool succeeds)
        {
            byte[] bytes = Pcm();
            if (corruption == "html") bytes = Encoding.UTF8.GetBytes("<html>" + new string('x', 100) + "</html>");
            if (corruption == "truncated") Array.Resize(ref bytes, bytes.Length - 1);
            if (corruption == "length") bytes[40] = 200;
            if (corruption == "float") bytes[20] = 3;
            if (corruption == "rate") Array.Clear(bytes, 24, 4);
            if (corruption == "alignment") bytes[32] = 4;
            using (var client = new HttpClient(new Handler { Bytes = bytes }))
            {
                var provider = new RestTextToSpeechProvider("http://127.0.0.1:9000/tts", httpClient: client);
                var result = await provider.SynthesizeAsync(new VoiceRequest { Text = "Read the scene" }, CancellationToken.None);
                Assert.AreEqual(succeeds, result.Succeeded);
                if (succeeds) CollectionAssert.AreEqual(bytes, result.SynthesizedAudioWav);
                else Assert.AreEqual("INVALID_TTS_AUDIO", result.Error.Code);
            }
        }
    }
}
