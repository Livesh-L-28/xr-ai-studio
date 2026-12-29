using System;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Reusable profile bar for WorkflowNode Inspectors: Assign, Create, Duplicate,
    /// Save Node Config as Profile, Edit, Override, Reset Overrides, and Preview Effective Config.
    /// </summary>
    public static class XraiProfileInspectorHelper
    {
        private const string ProfilesRoot = "Assets/XRAI/Profiles";

        public static Type GetProfileTypeForNode(string nodeType)
        {
            switch (nodeType)
            {
                case "llm": return typeof(LlmProviderProfileAsset);
                case "rag": return typeof(KnowledgeBaseProfileAsset);
                case "system_prompt": return typeof(SystemPromptTemplateAsset);
                case "scene_context": return typeof(SceneContextProfileAsset);
                case "memory": return typeof(MemoryProfileAsset);
                case "approved_action": return typeof(ActionConfigurationProfileAsset);
                case "speech_to_text": return typeof(SttProviderProfileAsset);
                case "text_to_speech": return typeof(TtsProviderProfileAsset);
                default: return null;
            }
        }

        public static T ResolveProfileAsset<T>(WorkflowNode node) where T : XraiVersionedProfileAsset
        {
            return ResolveProfileAsset(node, typeof(T)) as T;
        }

        public static XraiVersionedProfileAsset ResolveProfileAsset(WorkflowNode node, Type profileType)
        {
            if (node == null || profileType == null) return null;

            if (!string.IsNullOrWhiteSpace(node.AssignedProfileGuid))
            {
                string path = AssetDatabase.GUIDToAssetPath(node.AssignedProfileGuid);
                if (!string.IsNullOrWhiteSpace(path))
                {
                    var byGuid = AssetDatabase.LoadAssetAtPath(path, profileType) as XraiVersionedProfileAsset;
                    if (byGuid != null)
                    {
                        node.AssignedProfileName = byGuid.name;
                        return byGuid;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(node.AssignedProfileName))
            {
                string[] guids = AssetDatabase.FindAssets($"t:{profileType.Name}");
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    var asset = AssetDatabase.LoadAssetAtPath(path, profileType) as XraiVersionedProfileAsset;
                    if (asset != null &&
                        string.Equals(asset.name, node.AssignedProfileName, StringComparison.OrdinalIgnoreCase))
                    {
                        node.AssignedProfileGuid = guids[i];
                        return asset;
                    }
                }
            }

            return null;
        }

        public static void RenderProfileSection(
            VisualElement parent,
            WorkflowNode node,
            Action<WorkflowNode> onNodeChanged,
            Action rerender)
        {
            Type profileType = GetProfileTypeForNode(node?.NodeType);
            if (profileType == null) return;

            var box = new VisualElement();
            box.AddToClassList("xrai-section-box");
            box.style.marginTop = 8;

            var header = new Label("Reusable Profile");
            header.style.fontSize = 11;
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.style.color = XraiEditorTheme.Current.PrimaryText;
            box.Add(header);

            XraiVersionedProfileAsset assigned = ResolveProfileAsset(node, profileType);

            var field = new ObjectField("Assigned Profile")
            {
                objectType = profileType,
                value = assigned,
                allowSceneObjects = false
            };
            field.style.marginTop = 4;
            field.RegisterValueChangedCallback(e =>
            {
                var chosen = e.newValue as XraiVersionedProfileAsset;
                AssignProfileToNode(node, chosen, applyValues: !node.OverrideProfileSettings);
                onNodeChanged?.Invoke(node);
                rerender?.Invoke();
            });
            box.Add(field);

            var btnRow = new VisualElement
            {
                style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginTop = 4 }
            };

            var createBtn = MakeSmallBtn("New", () =>
            {
                var created = CreateProfileAsset(profileType, $"{node.NodeType}_Profile");
                CopyNodeToProfile(node, created);
                EditorUtility.SetDirty(created);
                AssetDatabase.SaveAssets();
                AssignProfileToNode(node, created, applyValues: false);
                onNodeChanged?.Invoke(node);
                rerender?.Invoke();
            });
            btnRow.Add(createBtn);

            var saveAsBtn = MakeSmallBtn("Save Node as Profile", () =>
            {
                var created = CreateProfileAsset(profileType, string.IsNullOrWhiteSpace(node.Title) ? node.NodeType : node.Title.Replace(" ", "_"));
                CopyNodeToProfile(node, created);
                EditorUtility.SetDirty(created);
                AssetDatabase.SaveAssets();
                AssignProfileToNode(node, created, applyValues: false);
                onNodeChanged?.Invoke(node);
                rerender?.Invoke();
            });
            btnRow.Add(saveAsBtn);

            if (assigned != null)
            {
                var dupBtn = MakeSmallBtn("Duplicate", () =>
                {
                    string srcPath = AssetDatabase.GetAssetPath(assigned);
                    string dir = Path.GetDirectoryName(srcPath) ?? ProfilesRoot;
                    string dstPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(dir, $"{assigned.name}_Copy.asset"));
                    if (AssetDatabase.CopyAsset(srcPath, dstPath))
                    {
                        AssetDatabase.SaveAssets();
                        var copy = AssetDatabase.LoadAssetAtPath(dstPath, profileType) as XraiVersionedProfileAsset;
                        if (copy != null)
                        {
                            EditorUtility.SetDirty(copy);
                            AssetDatabase.SaveAssets();
                            AssignProfileToNode(node, copy, applyValues: false);
                            onNodeChanged?.Invoke(node);
                            rerender?.Invoke();
                        }
                    }
                });
                btnRow.Add(dupBtn);

                var editBtn = MakeSmallBtn("Edit Asset", () =>
                {
                    Selection.activeObject = assigned;
                    EditorGUIUtility.PingObject(assigned);
                });
                btnRow.Add(editBtn);

                var pushBtn = MakeSmallBtn("Update Profile", () =>
                {
                    Undo.RecordObject(assigned, "Update Profile from Node");
                    CopyNodeToProfile(node, assigned);
                    EditorUtility.SetDirty(assigned);
                    AssetDatabase.SaveAssets();
                    rerender?.Invoke();
                });
                btnRow.Add(pushBtn);
            }
            box.Add(btnRow);

            if (assigned != null)
            {
                var overrideRow = new VisualElement
                {
                    style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, alignItems = Align.Center, marginTop = 6 }
                };
                bool isOverridden = node.OverrideProfileSettings || node.OverrideEndpointUrl || node.OverrideModel || node.OverrideGenerationParams;
                var ovToggle = new Toggle("Override Profile") { value = isOverridden };
                ovToggle.RegisterValueChangedCallback(e =>
                {
                    node.OverrideProfileSettings = e.newValue;
                    node.OverrideEndpointUrl = e.newValue;
                    node.OverrideModel = e.newValue;
                    node.OverrideGenerationParams = e.newValue;
                    if (!e.newValue) ApplyProfileToNode(assigned, node);
                    onNodeChanged?.Invoke(node);
                    rerender?.Invoke();
                });
                overrideRow.Add(ovToggle);

                var resetBtn = MakeSmallBtn("Reset Overrides", () =>
                {
                    node.OverrideProfileSettings = false;
                    node.OverrideEndpointUrl = false;
                    node.OverrideModel = false;
                    node.OverrideGenerationParams = false;
                    ApplyProfileToNode(assigned, node);
                    onNodeChanged?.Invoke(node);
                    rerender?.Invoke();
                });
                overrideRow.Add(resetBtn);
                box.Add(overrideRow);
            }

            var previewFoldout = new Foldout { text = "Preview Effective Config", value = false, style = { marginTop = 4 } };
            var previewLbl = new Label(BuildEffectivePreview(node, assigned))
            {
                style = { fontSize = 10, color = new Color(0.70f, 0.76f, 0.84f), whiteSpace = WhiteSpace.Normal }
            };
            previewFoldout.Add(previewLbl);
            box.Add(previewFoldout);

            parent.Add(box);
        }

        private static Button MakeSmallBtn(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.AddToClassList("xrai-tb-btn");
            btn.style.marginLeft = 0;
            btn.style.marginRight = 4;
            btn.style.marginTop = 2;
            btn.style.fontSize = 10;
            return btn;
        }

        public static XraiVersionedProfileAsset CreateProfileAsset(Type profileType, string baseName)
        {
            EnsureFolder(ProfilesRoot);
            var asset = ScriptableObject.CreateInstance(profileType) as XraiVersionedProfileAsset;
            string safeName = string.IsNullOrWhiteSpace(baseName) ? profileType.Name : baseName;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{ProfilesRoot}/{safeName}.asset");
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            return asset;
        }

        public static void AssignProfileToNode(WorkflowNode node, XraiVersionedProfileAsset profile, bool applyValues)
        {
            if (node == null) return;
            if (profile == null)
            {
                node.AssignedProfileGuid = string.Empty;
                node.AssignedProfileName = string.Empty;
                return;
            }
            string path = AssetDatabase.GetAssetPath(profile);
            node.AssignedProfileGuid = string.IsNullOrWhiteSpace(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path);
            node.AssignedProfileName = profile.name;
            if (applyValues) ApplyProfileToNode(profile, node);
        }

        public static void ApplyProfileToNode(XraiVersionedProfileAsset profile, WorkflowNode node)
        {
            if (profile == null || node == null) return;
            switch (profile)
            {
                case LlmProviderProfileAsset llm:
                    node.ProviderMode = llm.providerKind == LlmProviderKind.Gemini ? "gemini"
                        : llm.providerKind == LlmProviderKind.Claude ? "claude"
                        : llm.providerKind == LlmProviderKind.AzureOpenAi ? "azure_openai"
                        : llm.providerKind == LlmProviderKind.OpenAiCompatible ? "openai_compatible"
                        : llm.providerKind == LlmProviderKind.GenericRest ? "rest"
                        : llm.providerKind == LlmProviderKind.Mock ? "mock" : "ollama";
                    node.EndpointUrl = llm.endpointUrl;
                    node.Model = llm.model;
                    node.BearerEnvVarName = llm.bearerEnvVarName;
                    node.AzureApiVersion = llm.azureApiVersion;
                    node.Temperature = llm.temperature;
                    node.TopP = llm.topP;
                    node.MaxTokens = llm.maxOutputTokens;
                    node.ContextWindowTokens = llm.contextWindowTokens;
                    node.TimeoutSeconds = llm.timeoutSeconds;
                    node.StructuredJsonOutput = llm.structuredJsonOutput;
                    node.DisableReasoning = llm.disableReasoning;
                    break;
                case KnowledgeBaseProfileAsset kb:
                    node.KnowledgeBaseId = kb.knowledgeBaseId;
                    node.DocumentPath = kb.documentPath;
                    node.DocumentParserEndpoint = kb.documentParserEndpoint;
                    node.DocumentParserTokenEnvVar = kb.documentParserTokenEnvVar;
                    node.OcrProviderId = kb.ocrProviderId;
                    node.ChunkingMode = kb.chunkingMode;
                    node.RetrievalMode = kb.retrievalMode;
                    node.ChunkSize = kb.chunkSizeChars;
                    node.ChunkOverlap = kb.chunkOverlapChars;
                    node.TopK = kb.topK;
                    node.RetrievalThreshold = kb.minScoreThreshold;
                    node.VectorBackend = kb.vectorBackend;
                    node.VectorServiceUrl = kb.vectorServiceUrl;
                    node.VectorTokenEnvVarName = kb.vectorTokenEnvVarName;
                    if (kb.embeddingProfile != null)
                    {
                        node.EmbeddingModel = kb.embeddingProfile.model;
                        node.EmbeddingEndpointUrl = kb.embeddingProfile.endpointUrl;
                    }
                    break;
                case SystemPromptTemplateAsset sp:
                    node.SystemRole = sp.assistantRole;
                    node.SystemPrompt = sp.instructions;
                    node.PromptTemplate = sp.template;
                    break;
                case SceneContextProfileAsset sc:
                    node.SceneScopeFilter = sc.sceneScopeFilter;
                    break;
                case MemoryProfileAsset mem:
                    node.MemoryEnabled = mem.enabled;
                    node.MaxRetainedTurns = mem.maxTurns;
                    node.HistoryTokenBudget = mem.historyTokenBudget;
                    node.PersistToDisk = mem.persistToDisk;
                    break;
                case ActionConfigurationProfileAsset act:
                    node.HumanConfirmationGranted = !act.requireConfirmation;
                    break;
                case SttProviderProfileAsset stt:
                    node.SttEndpointUrl = stt.endpointUrl;
                    node.Language = stt.language;
                    node.SttModel = stt.model;
                    node.SttTimeoutSeconds = stt.timeoutSeconds;
                    break;
                case TtsProviderProfileAsset tts:
                    node.TtsEndpointUrl = tts.endpointUrl;
                    node.VoiceId = tts.voiceId;
                    node.Language = tts.language;
                    node.SpeechRate = tts.speechRate;
                    break;
            }
        }

        public static void CopyNodeToProfile(WorkflowNode node, XraiVersionedProfileAsset profile)
        {
            if (node == null || profile == null) return;
            switch (profile)
            {
                case LlmProviderProfileAsset llm:
                    llm.providerKind = node.ProviderMode == "gemini" ? LlmProviderKind.Gemini
                        : node.ProviderMode == "claude" ? LlmProviderKind.Claude
                        : node.ProviderMode == "azure_openai" ? LlmProviderKind.AzureOpenAi
                        : node.ProviderMode == "openai_compatible" ? LlmProviderKind.OpenAiCompatible
                        : node.ProviderMode == "rest" ? LlmProviderKind.GenericRest
                        : node.ProviderMode == "mock" ? LlmProviderKind.Mock : LlmProviderKind.Ollama;
                    llm.endpointUrl = node.EndpointUrl;
                    llm.model = node.Model;
                    llm.bearerEnvVarName = node.BearerEnvVarName;
                    llm.azureApiVersion = node.AzureApiVersion;
                    llm.temperature = node.Temperature;
                    llm.topP = node.TopP;
                    llm.maxOutputTokens = node.MaxTokens;
                    llm.contextWindowTokens = node.ContextWindowTokens;
                    llm.timeoutSeconds = node.TimeoutSeconds;
                    llm.structuredJsonOutput = node.StructuredJsonOutput;
                    llm.disableReasoning = node.DisableReasoning;
                    break;
                case KnowledgeBaseProfileAsset kb:
                    kb.knowledgeBaseId = node.KnowledgeBaseId;
                    kb.documentPath = node.DocumentPath;
                    kb.documentParserEndpoint = node.DocumentParserEndpoint;
                    kb.documentParserTokenEnvVar = node.DocumentParserTokenEnvVar;
                    kb.ocrProviderId = node.OcrProviderId;
                    kb.chunkingMode = node.ChunkingMode;
                    kb.retrievalMode = node.RetrievalMode;
                    kb.chunkSizeChars = node.ChunkSize;
                    kb.chunkOverlapChars = node.ChunkOverlap;
                    kb.topK = node.TopK;
                    kb.minScoreThreshold = node.RetrievalThreshold;
                    kb.vectorBackend = node.VectorBackend;
                    kb.vectorServiceUrl = node.VectorServiceUrl;
                    kb.vectorTokenEnvVarName = node.VectorTokenEnvVarName;
                    break;
                case SystemPromptTemplateAsset sp:
                    sp.assistantRole = node.SystemRole;
                    sp.instructions = node.SystemPrompt;
                    sp.template = node.PromptTemplate;
                    break;
                case SceneContextProfileAsset sc:
                    sc.sceneScopeFilter = node.SceneScopeFilter;
                    break;
                case MemoryProfileAsset mem:
                    mem.enabled = node.MemoryEnabled;
                    mem.maxTurns = node.MaxRetainedTurns;
                    mem.historyTokenBudget = node.HistoryTokenBudget;
                    mem.persistToDisk = node.PersistToDisk;
                    break;
                case ActionConfigurationProfileAsset act:
                    act.requireConfirmation = !node.HumanConfirmationGranted;
                    break;
                case SttProviderProfileAsset stt:
                    stt.endpointUrl = node.SttEndpointUrl;
                    stt.language = node.Language;
                    stt.model = node.SttModel;
                    stt.timeoutSeconds = node.SttTimeoutSeconds;
                    break;
                case TtsProviderProfileAsset tts:
                    tts.endpointUrl = node.TtsEndpointUrl;
                    tts.voiceId = node.VoiceId;
                    tts.language = node.Language;
                    tts.speechRate = node.SpeechRate;
                    break;
            }
        }

        private static string BuildEffectivePreview(WorkflowNode node, XraiVersionedProfileAsset assigned)
        {
            string src = assigned == null ? "ComponentDefault / Node"
                : (node.OverrideProfileSettings ? $"NodeOverride > {assigned.name}" : $"Profile: {assigned.name}");
            if (XraiConfigResolver.ActiveDeploymentProfile != null && !string.IsNullOrWhiteSpace(XraiConfigResolver.ActiveDeploymentProfile.overrideBaseEndpoint))
            {
                src += $" | Deployment: {XraiConfigResolver.ActiveDeploymentProfile.name}";
            }

            switch (node.NodeType)
            {
                case "llm":
                    var llmOpts = XraiConfigResolver.ResolveLlmOptions(node, assigned as LlmProviderProfileAsset, XraiConfigResolver.ActiveDeploymentProfile);
                    return $"Source: {src}\nProvider={llmOpts.ProviderKind}, Model={llmOpts.Model}, Endpoint={llmOpts.EndpointUrl}\nTemp={llmOpts.Temperature:F2}, TopP={llmOpts.TopP:F2}, MaxTokens={llmOpts.MaxTokens}, Ctx={llmOpts.ContextWindowTokens}, Think={!llmOpts.DisableReasoning}, Json={llmOpts.StructuredJsonOutput}";
                case "rag":
                    var rag = XraiConfigResolver.ResolveKnowledgeSettings(node, assigned as KnowledgeBaseProfileAsset);
                    return $"Source: {src}\nKB={rag.kbId}, Mode={rag.mode}, Chunk={rag.chunking} ({rag.chunkSize}/{rag.chunkOverlap}), TopK={rag.topK}";
                case "system_prompt":
                    var sp = XraiConfigResolver.ResolveSystemPrompt(node, assigned as SystemPromptTemplateAsset);
                    return $"Source: {src}\nRole={sp.role}\nInstructions={sp.instructions}";
                case "memory":
                    var mem = XraiConfigResolver.ResolveMemorySettings(node, assigned as MemoryProfileAsset);
                    return $"Source: {src}\nEnabled={mem.enabled}, MaxTurns={mem.maxTurns}, TokenBudget={mem.tokenBudget}, Persist={mem.persist}";
                case "speech_to_text":
                    var stt = XraiConfigResolver.ResolveSttSettings(node, assigned as SttProviderProfileAsset);
                    return $"Source: {src}\nEndpoint={stt.endpoint}, Lang={stt.language}, Model={stt.model}, Timeout={stt.timeout:F0}s";
                case "text_to_speech":
                    var tts = XraiConfigResolver.ResolveTtsSettings(node, assigned as TtsProviderProfileAsset);
                    return $"Source: {src}\nEndpoint={tts.endpoint}, Voice={tts.voiceId}, Lang={tts.language}, Speed={tts.speed:F2}, Split={tts.splitSentences}";
                default:
                    return $"Source: {src}";
            }
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{cur}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
