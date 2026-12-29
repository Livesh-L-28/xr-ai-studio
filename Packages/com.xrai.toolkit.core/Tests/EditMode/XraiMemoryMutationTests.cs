using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiMemoryMutationTests
    {
        [Test]
        public async Task ConcurrentPersistentSessionsAreNotLostOrPartiallyWritten()
        {
            string folder=Path.Combine(Path.GetTempPath(),"memory-atomic-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(folder,"store.json");
            try
            {
                await Task.WhenAll(Enumerable.Range(0,24).Select(index=>Task.Run(()=>PersistentMemoryStore.SaveSession("session-"+index,
                    new[]{new ConversationTurn("user","turn-"+index,DateTime.UtcNow)},enablePersistence:true,overridePath:path))));
                var records=JsonConvert.DeserializeObject<Dictionary<string,PersistentSessionRecord>>(File.ReadAllText(path));
                Assert.AreEqual(24,records.Count);
                for(int index=0;index<24;index++) Assert.AreEqual("turn-"+index,PersistentMemoryStore.LoadSession("session-"+index,path).Turns[0].Content);
                Assert.AreEqual(1,Directory.GetFiles(folder).Length);
            }
            finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }
        [Test]
        public void CorruptStoreCannotBeOverwrittenBySaveOrDelete()
        {
            string path=Path.GetTempFileName();
            try
            {
                const string original="{broken-persistent-store";
                File.WriteAllText(path,original);
                Assert.Catch(()=>PersistentMemoryStore.SaveSession("selected",Array.Empty<ConversationTurn>(),enablePersistence:true,overridePath:path));
                Assert.AreEqual(original,File.ReadAllText(path));
                Assert.Catch(()=>PersistentMemoryStore.DeleteSession("selected",path));
                Assert.AreEqual(original,File.ReadAllText(path));
            }
            finally{File.Delete(path);}
        }
        [Test]
        public void ManagerEditsOnlySelectedTurnAndPreservesOtherSessions()
        {
            string session="edit-"+Guid.NewGuid().ToString("N");
            string other=session+"-other";
            try
            {
                SessionMemoryStore.AppendTurn(session,"user","before");
                SessionMemoryStore.AppendTurn(other,"user","unchanged");
                var turn=SessionMemoryStore.GetTurns(session)[0];
                Assert.IsFalse(XraiManagementOperations.EditMemoryTurn(session,false,0,turn.TimestampUtc.AddTicks(1),"wrong"));
                Assert.IsTrue(XraiManagementOperations.EditMemoryTurn(session,false,0,turn.TimestampUtc,"after"));
                Assert.AreEqual("after",SessionMemoryStore.GetTurns(session)[0].Content);
                Assert.AreEqual("user",SessionMemoryStore.GetTurns(session)[0].Role);
                Assert.AreEqual("unchanged",SessionMemoryStore.GetTurns(other)[0].Content);
            }
            finally{SessionMemoryStore.ClearSession(session);SessionMemoryStore.ClearSession(other);}
        }
        [Test]
        public void PersistentManagerEditSurvivesReloadAndRedactsReplacement()
        {
            string path=Path.GetTempFileName();
            File.Delete(path);
            try
            {
                PersistentMemoryStore.SaveSession("selected",new[]{new ConversationTurn("user","before",DateTime.UtcNow)},enablePersistence:true,overridePath:path);
                PersistentMemoryStore.SaveSession("other",new[]{new ConversationTurn("assistant","keep",DateTime.UtcNow)},enablePersistence:true,overridePath:path);
                var loaded=PersistentMemoryStore.LoadSession("selected",path);
                Assert.IsTrue(XraiManagementOperations.EditMemoryTurn("selected",true,0,loaded.Turns[0].TimestampUtc,"Use api_key=private-value safely",path));
                var reloaded=PersistentMemoryStore.LoadSession("selected",path);
                StringAssert.DoesNotContain("private-value",reloaded.Turns[0].Content);
                StringAssert.Contains("[REDACTED]",reloaded.Turns[0].Content);
                Assert.AreEqual("keep",PersistentMemoryStore.LoadSession("other",path).Turns[0].Content);
            }
            finally{File.Delete(path);}
        }
    }
}
