using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.Runtime.Workflow
{
    public sealed class WorkflowGenerationProposal
    {
        public string NaturalLanguagePrompt = string.Empty;
        public string GenerationMode = "deterministic_template_match"; // "llm_structured" or "deterministic_template_match"
        public string SelectedTemplateId = string.Empty;
        public WorkflowGraph ProposedGraph;
        public SchemaValidationReport ValidationReport;
        public bool IsApprovedForApply => ValidationReport != null && ValidationReport.IsValid;
        public bool RequiresHumanApproval;
        public List<string> ApprovalReasons = new List<string>();
        public List<string> Rationale = new List<string>();
    }

    /// <summary>
    /// Generates structured, schema-validated WorkflowGenerationProposals.
    /// Supports real LLM-based JSON generation via ProposeWithLlmAsync, and an explicit
    /// offline deterministic_template_match fallback via ProposeFromPrompt.
    /// Rejects unknown nodes, invalid connections, unavailable nodes, and unconfirmed sensitive actions.
    /// Never executes arbitrary generated C# code.
    /// </summary>
    public static class NaturalLanguageWorkflowGenerator
    {
        public static async Task<WorkflowGenerationProposal> ProposeWithLlmAsync(
            string prompt,
            IAiAssistantProvider llmProvider,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                throw new ArgumentException("A natural-language description is required.");
            if (llmProvider == null)
                throw new ArgumentNullException(nameof(llmProvider));

            cancellationToken.ThrowIfCancellationRequested();
            var availableNodes = new List<string>();
            var portContracts = new List<string>();
            foreach (var def in WorkflowComponentRegistry.All)
            {
                if (def.IsAvailable && !def.IsUiPrefab)
                {
                    availableNodes.Add(def.TypeId);
                    var ports = new List<string>();
                    foreach (var port in def.Ports)
                        ports.Add(port.Direction + ":" + port.PortId + ":" + port.DataType);
                    portContracts.Add(def.TypeId + "=" + string.Join(",", ports));
                }
            }

            string systemInstruction =
                "You are an XR AI Studio workflow architect. Return ONLY valid JSON matching WorkflowGraph " +
                "(WorkflowName, Nodes, Edges). Allowed NodeType values: " + string.Join(", ", availableNodes) +
                ". Every node needs a unique NodeId and NodeType. Every edge needs FromNodeId, FromPortId, ToNodeId, ToPortId. " +
                "Use exact registry port IDs with compatible data types and output-to-input direction. Port contracts: " + string.Join("; ", portContracts) +
                ". A minimal chat graph has text_input.text_out -> llm.query_in and llm.text_out -> chat_output.text_in. " +
                "Do NOT emit code, shell commands, raw credentials, or unconfirmed approved_action nodes. " +
                "Return one JSON object, not a JSON string or Markdown. Generated configuration remains a proposal for developer review.";

            var request = new AiQueryRequest
            {
                Question = $"System: {systemInstruction}\nUser request: {prompt}"
            };

            AiQueryResponse response = await llmProvider.QueryAsync(request, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (response == null || response.Status != AiRequestStatus.Succeeded || string.IsNullOrWhiteSpace(response.Answer))
            {
                var failed = new WorkflowGenerationProposal
                {
                    NaturalLanguagePrompt = prompt,
                    GenerationMode = "llm_structured",
                    ValidationReport = new SchemaValidationReport()
                };
                failed.ValidationReport.Issues.Add(new SchemaValidationIssue
                {
                    Severity = "Error",
                    Code = "LLM_GENERATION_FAILED",
                    Message = response?.Error?.Message ?? "LLM returned an empty or failed response."
                });
                return failed;
            }

            try
            {
                var extracted = StructuredJsonExtractor.ExtractSingleObject(response.Answer);
                if (!extracted.Succeeded)
                    throw new FormatException($"[{extracted.ErrorCode}] {extracted.ErrorMessage}");
                var graph = WorkflowGraph.FromJson(extracted.ExtractedJson);
                return BuildValidatedProposal(prompt, "llm_structured", "custom_llm", graph,
                    new List<string> { "Generated by configured LLM provider and validated against WorkflowComponentRegistry." });
            }
            catch (Exception ex)
            {
                var invalid = new WorkflowGenerationProposal
                {
                    NaturalLanguagePrompt = prompt,
                    GenerationMode = "llm_structured",
                    ValidationReport = new SchemaValidationReport()
                };
                invalid.ValidationReport.Issues.Add(new SchemaValidationIssue
                {
                    Severity = "Error",
                    Code = "INVALID_LLM_JSON",
                    Message = $"LLM output could not be parsed as a WorkflowGraph: {ex.Message}"
                });
                return invalid;
            }
        }

        public static WorkflowGenerationProposal ProposeFromPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                throw new ArgumentException("A natural-language description is required.");

            string lower = prompt.ToLowerInvariant();
            string templateId = SelectTemplateId(lower);
            var graph = ApplicationTemplateRegistry.Build(templateId);
            graph.WorkflowName = BuildTitle(prompt, templateId);

            return BuildValidatedProposal(
                prompt,
                "deterministic_template_match",
                templateId,
                graph,
                new List<string>
                {
                    $"Deterministic match to registered available template '{templateId}'.",
                    "All nodes and connections were constructed from WorkflowComponentRegistry.",
                    "No arbitrary C# code or unconfirmed sensitive actions were generated."
                });
        }

        private static WorkflowGenerationProposal BuildValidatedProposal(
            string prompt,
            string mode,
            string templateId,
            WorkflowGraph graph,
            List<string> rationale)
        {
            var report = WorkflowNodeSchemaRegistry.ValidateGraph(graph, requireHumanConfirmationForActions: true);
            var approvalReasons = new List<string>();
            foreach (var issue in report.Issues)
            {
                if (string.Equals(issue.Code, "UNCONFIRMED_SENSITIVE_ACTION", StringComparison.Ordinal))
                    approvalReasons.Add(issue.Message);
            }

            return new WorkflowGenerationProposal
            {
                NaturalLanguagePrompt = prompt,
                GenerationMode = mode,
                SelectedTemplateId = templateId,
                ProposedGraph = graph,
                ValidationReport = report,
                RequiresHumanApproval = approvalReasons.Count > 0,
                ApprovalReasons = approvalReasons,
                Rationale = rationale
            };
        }

        private static string SelectTemplateId(string lower)
        {
            if (lower.Contains("voice") || lower.Contains("speech") || lower.Contains("microphone")) return "voice_assistant";
            if (lower.Contains("troubleshoot") || lower.Contains("diagnos") || lower.Contains("fault")) return "equipment_troubleshooting";
            if (lower.Contains("training") || lower.Contains("procedure") || lower.Contains("safety")) return "industrial_training";
            if (lower.Contains("tutor") || lower.Contains("teach") || lower.Contains("curriculum") || lower.Contains("learn")) return "ai_tutor";
            if (lower.Contains("ar ") || lower.Contains("augmented") || lower.Contains("pointed object")) return "ar_object_assistant";
            if (lower.Contains("event") || lower.Contains("trigger") || lower.Contains("automat")) return "event_driven_automation";
            if (lower.Contains("npc") || lower.Contains("character") || lower.Contains("guide")) return "intelligent_npc";
            if (lower.Contains("document") || lower.Contains("pdf") || lower.Contains("manual") || lower.Contains("rag") || lower.Contains("knowledge")) return "document_assistant";
            return "ai_chatbot";
        }

        private static string BuildTitle(string prompt, string templateId)
        {
            string trimmed = prompt.Trim();
            if (trimmed.Length > 48) trimmed = trimmed.Substring(0, 48).Trim() + "...";
            return $"Generated ({templateId}): {trimmed}";
        }

        private static string ExtractJsonObject(string raw)
        {
            int start = raw.IndexOf('{');
            int end = raw.LastIndexOf('}');
            if (start < 0 || end <= start)
                throw new FormatException("No JSON object found in LLM response.");
            return raw.Substring(start, end - start + 1);
        }
    }
}
