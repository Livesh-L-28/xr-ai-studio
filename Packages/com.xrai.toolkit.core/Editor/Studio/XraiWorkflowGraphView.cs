using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    public sealed class XraiNodeView : Node
    {
        public WorkflowNode Model { get; }
        public ComponentNodeDefinition Definition { get; }
        public Dictionary<string, Port> InputPorts { get; } = new Dictionary<string, Port>(StringComparer.Ordinal);
        public Dictionary<string, Port> OutputPorts { get; } = new Dictionary<string, Port>(StringComparer.Ordinal);

        private readonly Label _summaryLabel;
        private readonly Label _statusLabel;

        public XraiNodeView(WorkflowNode model, ComponentNodeDefinition def)
        {
            Model = model;
            Definition = def;
            viewDataKey = model.NodeId;
            AddToClassList("xrai-graph-node");
            style.width = 256;
            style.minWidth = 256;

            Color accent = XraiEditorTheme.GetCategoryAccent(model.NodeType, def?.Category ?? ComponentCategory.Intelligence);
            EditorThemePalette pal = XraiEditorTheme.Current;

            string baseTitle = string.IsNullOrWhiteSpace(model.Title) ? (def?.DisplayName ?? model.NodeType) : model.Title;
            title = baseTitle;
            tooltip = def?.Description ?? string.Empty;

            var titleIcon = XraiVectorIcons.CreateComponentIcon(model.NodeType, accent, 14f);
            titleIcon.style.marginLeft = 8;
            titleIcon.style.marginRight = 2;
            titleIcon.style.alignSelf = Align.Center;
            titleContainer.Insert(0, titleIcon);

            SetPosition(new Rect(model.PositionX, model.PositionY, 256f, 130f));

            // Neutral header with thin 3px category accent strip
            titleContainer.style.backgroundColor = pal.ElevatedSurface;
            titleContainer.style.borderTopWidth = 3f;
            titleContainer.style.borderTopColor = accent;
            titleContainer.style.borderBottomWidth = 1f;
            titleContainer.style.borderBottomColor = pal.SubtleDivider;

            if (def != null)
            {
                foreach (PortDefinition p in def.Ports)
                {
                    Direction dir = p.Direction == PortDirection.Input ? Direction.Input : Direction.Output;
                    Port.Capacity cap = p.AllowMultiple ? Port.Capacity.Multi : Port.Capacity.Single;
                    Port port = InstantiatePort(Orientation.Horizontal, dir, cap, typeof(float));
                    port.portName = p.DisplayName;
                    port.tooltip = $"{p.DisplayName} ({p.DataType})";
                    port.viewDataKey = p.PortId;
                    port.portColor = XraiEditorTheme.GetPortColor(p.DataType);
                    port.userData = p;

                    if (dir == Direction.Input)
                    {
                        InputPorts[p.PortId] = port;
                        inputContainer.Add(port);
                    }
                    else
                    {
                        OutputPorts[p.PortId] = port;
                        outputContainer.Add(port);
                    }
                }
            }

            _summaryLabel = new Label();
            _summaryLabel.AddToClassList("xrai-node-summary");
            extensionContainer.Add(_summaryLabel);

            _statusLabel = new Label();
            _statusLabel.AddToClassList("xrai-node-status");
            extensionContainer.Add(_statusLabel);

            RefreshVisualState();
            RefreshExpandedState();
            RefreshPorts();
        }

        public void RefreshVisualState()
        {
            string baseTitle = string.IsNullOrWhiteSpace(Model.Title) ? (Definition?.DisplayName ?? Model.NodeType) : Model.Title;
            title = baseTitle;
            _summaryLabel.text = BuildSummary();

            EditorThemePalette pal = XraiEditorTheme.Current;
            if (Definition != null && !Definition.IsAvailable)
            {
                _statusLabel.text = "Unavailable";
                _statusLabel.style.color = pal.Warning;
                return;
            }

            bool configured = IsNodeConfigured();
            _statusLabel.text = configured ? "Configured" : "Needs Setup";
            _statusLabel.style.color = configured ? pal.Success : pal.Warning;
        }

        private string BuildSummary()
        {
            switch (Model.NodeType)
            {
                case "llm": return $"{Model.ProviderMode} | {Model.Model} | T={Model.Temperature:F2}";
                case "system_prompt": return string.IsNullOrWhiteSpace(Model.SystemPrompt) ? "(empty prompt)" : TrimSummary(Model.SystemPrompt, 42);
                case "rag": return string.IsNullOrWhiteSpace(Model.DocumentPath) ? $"KB: {Model.KnowledgeBaseId}" : System.IO.Path.GetFileName(Model.DocumentPath);
                case "scene_context": return string.IsNullOrWhiteSpace(Model.TargetObjectId) ? "Scope: Active Scene" : $"Target: {Model.TargetObjectId}";
                case "memory": return $"Session: {Model.SessionId} (max {Model.MaxRetainedTurns})";
                case "text_input": return TrimSummary(Model.SampleInputText, 42);
                case "input_router": return $"Routing: {Model.InputRoutingMode}";
                case "speech_to_text": return string.IsNullOrWhiteSpace(Model.SttEndpointUrl) ? "STT URL not set" : Model.SttEndpointUrl;
                case "text_to_speech": return string.IsNullOrWhiteSpace(Model.TtsEndpointUrl) ? "TTS URL not set" : $"{Model.VoiceId} ({Model.Language})";
                case "audio_output": return string.IsNullOrWhiteSpace(Model.AudioSourceObjectName) ? "No AudioSource" : $"{Model.AudioSourceObjectName} ({(Model.AudioSpatialBlend >= 0.5f ? "3D" : "2D")})";
                case "approved_action": return string.IsNullOrWhiteSpace(Model.ApprovedActionId) ? "No ActionId" : Model.ApprovedActionId;
                default: return Definition?.UnavailableReason ?? string.Empty;
            }
        }

        private bool IsNodeConfigured()
        {
            switch (Model.NodeType)
            {
                case "llm":
                    if (string.Equals(Model.ProviderMode, "mock", StringComparison.OrdinalIgnoreCase)) return true;
                    return !string.IsNullOrWhiteSpace(Model.Model) && !string.IsNullOrWhiteSpace(Model.EndpointUrl);
                case "system_prompt": return !string.IsNullOrWhiteSpace(Model.SystemPrompt);
                case "text_input": return !string.IsNullOrWhiteSpace(Model.SampleInputText);
                case "speech_to_text": return !string.IsNullOrWhiteSpace(Model.SttEndpointUrl);
                case "text_to_speech": return !string.IsNullOrWhiteSpace(Model.TtsEndpointUrl);
                case "audio_output": return !string.IsNullOrWhiteSpace(Model.AudioSourceObjectName);
                case "rag":
                    if (Model.RetrievalMode == "external_rag")
                        return !string.IsNullOrWhiteSpace(Model.VectorServiceUrl) || XRAI.Toolkit.Runtime.XraiToolkitServices.KnowledgeProvider != null;
                    return !string.IsNullOrWhiteSpace(Model.DocumentPath) || XRAI.Toolkit.Runtime.XraiToolkitServices.KnowledgeProvider != null;
                case "approved_action": return !string.IsNullOrWhiteSpace(Model.ApprovedActionId);
                default: return true;
            }
        }

        private static string TrimSummary(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string s = text.Replace("\n", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max - 3) + "...";
        }
    }

    public sealed class XraiWorkflowGraphView : GraphView
    {
        private WorkflowGraph _graph;
        private readonly Dictionary<string, XraiNodeView> _nodeViews = new Dictionary<string, XraiNodeView>(StringComparer.Ordinal);
        private readonly MiniMap _miniMap;
        private bool _suppressCallbacks;

        public event Action<WorkflowNode> NodeSelected;
        public event Action<string> ConnectionRejected;
        public event Action GraphMutated;

        public XraiWorkflowGraphView()
        {
            style.backgroundColor = XraiEditorTheme.Current.MainCanvas;
            SetupZoom(0.25f, 2.0f);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());

            var dots = new VisualElement { pickingMode = PickingMode.Ignore };
            dots.StretchToParentSize();
            dots.generateVisualContent += ctx =>
            {
                Rect r = dots.contentRect;
                if (r.width <= 0 || r.height <= 0) return;
                Painter2D p = ctx.painter2D;
                p.fillColor = XraiEditorTheme.Current.GridDot;
                const float spacing = 22f;
                for (float x = 11f; x < r.width; x += spacing)
                {
                    for (float y = 11f; y < r.height; y += spacing)
                    {
                        p.BeginPath();
                        p.Arc(new Vector2(x, y), 1.15f, 0f, 360f);
                        p.Fill();
                    }
                }
            };
            Insert(0, dots);

            _miniMap = new MiniMap { anchored = true };
            _miniMap.AddToClassList("xrai-minimap");
            _miniMap.style.backgroundColor = XraiEditorTheme.Current.PanelBackground;
            _miniMap.style.borderTopColor = XraiEditorTheme.Current.StandardBorder;
            _miniMap.style.borderBottomColor = XraiEditorTheme.Current.StandardBorder;
            _miniMap.style.borderLeftColor = XraiEditorTheme.Current.StandardBorder;
            _miniMap.style.borderRightColor = XraiEditorTheme.Current.StandardBorder;
            _miniMap.SetPosition(new Rect(12, 12, 180, 110));
            Add(_miniMap);

            graphViewChanged += OnGraphViewChanged;
            viewTransformChanged += OnViewTransformChanged;
            RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
            RegisterCallback<DragPerformEvent>(OnDragPerform);
            RegisterCallback<MouseUpEvent>(_ => NotifySelection());
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace)
                {
                    DeleteSelection();
                }
            });
        }

        public void RefreshTheme()
        {
            style.backgroundColor = XraiEditorTheme.Current.MainCanvas;
            if (_miniMap != null)
            {
                _miniMap.style.backgroundColor = XraiEditorTheme.Current.PanelBackground;
                _miniMap.style.borderTopColor = XraiEditorTheme.Current.StandardBorder;
                _miniMap.style.borderBottomColor = XraiEditorTheme.Current.StandardBorder;
                _miniMap.style.borderLeftColor = XraiEditorTheme.Current.StandardBorder;
                _miniMap.style.borderRightColor = XraiEditorTheme.Current.StandardBorder;
            }
            MarkDirtyRepaint();
            if (_graph != null) LoadGraph(_graph);
        }

        public void LayoutMiniMap(float canvasWidth, float canvasHeight)
        {
            float w = 180f;
            float h = 110f;
            _miniMap.SetPosition(new Rect(Mathf.Max(12f, canvasWidth - w - 14f), Mathf.Max(12f, canvasHeight - h - 14f), w, h));
        }

        public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter)
        {
            var compatible = new List<Port>();
            var startDef = startPort.userData as PortDefinition;
            ports.ForEach(port =>
            {
                if (startPort == port || startPort.node == port.node || startPort.direction == port.direction)
                    return;
                var targetDef = port.userData as PortDefinition;
                if (startDef != null && targetDef != null && startDef.DataType == targetDef.DataType)
                {
                    compatible.Add(port);
                }
            });
            return compatible;
        }

        public void LoadGraph(WorkflowGraph graph)
        {
            _suppressCallbacks = true;
            _graph = graph;
            DeleteElements(graphElements.ToList());
            _nodeViews.Clear();

            if (_graph != null)
            {
                foreach (WorkflowNode n in _graph.Nodes)
                {
                    AddNodeView(n);
                }
                foreach (WorkflowEdge e in _graph.Edges)
                {
                    if (_nodeViews.TryGetValue(e.FromNodeId, out XraiNodeView fromView) &&
                        _nodeViews.TryGetValue(e.ToNodeId, out XraiNodeView toView) &&
                        fromView.OutputPorts.TryGetValue(e.FromPortId, out Port outPort) &&
                        toView.InputPorts.TryGetValue(e.ToPortId, out Port inPort))
                    {
                        Edge edge = outPort.ConnectTo(inPort);
                        edge.userData = e.EdgeId;
                        AddElement(edge);
                    }
                }
                float zoom = _graph.ViewportZoom > 0.1f ? _graph.ViewportZoom : 1.0f;
                UpdateViewTransform(new Vector3(_graph.ViewportPanX, _graph.ViewportPanY, 0f), new Vector3(zoom, zoom, 1f));
            }
            _suppressCallbacks = false;
        }

        public XraiNodeView AddNodeAt(string nodeType, Vector2 canvasPosition)
        {
            if (_graph == null) return null;
            ComponentNodeDefinition def = WorkflowComponentRegistry.Find(nodeType);
            if (def == null) return null;

            Vector2 safePos = FindNonOverlappingPosition(canvasPosition);
            var model = new WorkflowNode
            {
                NodeType = nodeType,
                Title = def.DisplayName,
                PositionX = safePos.x,
                PositionY = safePos.y
            };
            _graph.Nodes.Add(model);
            XraiNodeView view = AddNodeView(model);
            ClearSelection();
            AddToSelection(view);
            NodeSelected?.Invoke(model);
            GraphMutated?.Invoke();
            return view;
        }

        public void RefreshNode(string nodeId)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return;
            if (_nodeViews.TryGetValue(nodeId, out XraiNodeView view))
            {
                view.RefreshVisualState();
            }
        }

        public void FitToView()
        {
            if (_nodeViews.Count > 0) FrameAll();
        }

        private XraiNodeView AddNodeView(WorkflowNode model)
        {
            ComponentNodeDefinition def = WorkflowComponentRegistry.Find(model.NodeType);
            var view = new XraiNodeView(model, def);
            AddElement(view);
            _nodeViews[model.NodeId] = view;
            return view;
        }

        private Vector2 FindNonOverlappingPosition(Vector2 desired)
        {
            Vector2 pos = desired;
            for (int i = 0; i < 16; i++)
            {
                bool overlaps = _graph.Nodes.Any(n => Mathf.Abs(n.PositionX - pos.x) < 250f && Mathf.Abs(n.PositionY - pos.y) < 120f);
                if (!overlaps) return pos;
                pos += new Vector2(32f, 32f);
            }
            return pos;
        }

        private void OnViewTransformChanged(GraphView gv)
        {
            if (_suppressCallbacks || _graph == null) return;
            _graph.ViewportPanX = viewTransform.position.x;
            _graph.ViewportPanY = viewTransform.position.y;
            _graph.ViewportZoom = viewTransform.scale.x;
        }

        private GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (_suppressCallbacks || _graph == null) return change;

            bool mutated = false;
            if (change.movedElements != null)
            {
                foreach (GraphElement el in change.movedElements)
                {
                    if (el is XraiNodeView nv)
                    {
                        Rect r = nv.GetPosition();
                        nv.Model.PositionX = r.x;
                        nv.Model.PositionY = r.y;
                        mutated = true;
                    }
                }
            }

            if (change.elementsToRemove != null)
            {
                foreach (GraphElement el in change.elementsToRemove)
                {
                    if (el is XraiNodeView nv)
                    {
                        _graph.Nodes.RemoveAll(n => n.NodeId == nv.Model.NodeId);
                        _graph.Edges.RemoveAll(e => e.FromNodeId == nv.Model.NodeId || e.ToNodeId == nv.Model.NodeId);
                        _nodeViews.Remove(nv.Model.NodeId);
                        mutated = true;
                    }
                    else if (el is Edge edge && edge.userData is string edgeId)
                    {
                        _graph.Edges.RemoveAll(e => e.EdgeId == edgeId);
                        mutated = true;
                    }
                }
            }

            if (change.edgesToCreate != null)
            {
                var rejected = new List<Edge>();
                foreach (Edge edge in change.edgesToCreate)
                {
                    if (edge.output?.node is XraiNodeView fromView && edge.input?.node is XraiNodeView toView)
                    {
                        string fromPort = edge.output.viewDataKey;
                        string toPort = edge.input.viewDataKey;
                        if (!WorkflowComponentRegistry.ArePortsCompatible(fromView.Model.NodeType, fromPort, toView.Model.NodeType, toPort))
                        {
                            rejected.Add(edge);
                            ConnectionRejected?.Invoke($"Incompatible port types: {fromView.Model.Title}.{fromPort} -> {toView.Model.Title}.{toPort}");
                            continue;
                        }
                        PortDefinition targetPortDef = WorkflowComponentRegistry.FindPort(toView.Model.NodeType, toPort);
                        if (targetPortDef != null && !targetPortDef.AllowMultiple &&
                            _graph.Edges.Any(ex => ex.ToNodeId == toView.Model.NodeId && ex.ToPortId == toPort))
                        {
                            rejected.Add(edge);
                            ConnectionRejected?.Invoke($"Port '{toView.Model.Title}.{targetPortDef.DisplayName}' accepts only one connection. Use Input Router.");
                            continue;
                        }
                        var modelEdge = new WorkflowEdge
                        {
                            FromNodeId = fromView.Model.NodeId,
                            FromPortId = fromPort,
                            ToNodeId = toView.Model.NodeId,
                            ToPortId = toPort
                        };
                        edge.userData = modelEdge.EdgeId;
                        _graph.Edges.Add(modelEdge);
                        mutated = true;
                    }
                }
                foreach (Edge r in rejected) change.edgesToCreate.Remove(r);
            }

            if (mutated) GraphMutated?.Invoke();
            return change;
        }

        private void NotifySelection()
        {
            XraiNodeView first = selection.OfType<XraiNodeView>().FirstOrDefault();
            NodeSelected?.Invoke(first?.Model);
        }

        private void OnDragUpdated(DragUpdatedEvent evt)
        {
            if (DragAndDrop.GetGenericData("XRAI_COMPONENT_TYPE") is string)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.StopPropagation();
            }
        }

        private void OnDragPerform(DragPerformEvent evt)
        {
            if (DragAndDrop.GetGenericData("XRAI_COMPONENT_TYPE") is string nodeType)
            {
                DragAndDrop.AcceptDrag();
                Vector2 localPos = contentViewContainer.WorldToLocal(evt.mousePosition);
                AddNodeAt(nodeType, localPos);
                evt.StopPropagation();
            }
        }
    }
}
