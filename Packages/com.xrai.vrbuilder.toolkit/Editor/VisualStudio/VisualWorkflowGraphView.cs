using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    public sealed class VisualWorkflowNodeView : Node
    {
        public WorkflowNode Model { get; }
        public Dictionary<string, Port> InputPorts { get; } = new Dictionary<string, Port>(StringComparer.Ordinal);
        public Dictionary<string, Port> OutputPorts { get; } = new Dictionary<string, Port>(StringComparer.Ordinal);
        private readonly Label _statusLabel;

        public VisualWorkflowNodeView(WorkflowNode model, NodeDefinition def, WorkflowGraph graph)
        {
            Model = model;
            viewDataKey = model.NodeId;
            string icon = def != null ? WorkflowStudioUxHelpers.GetCategoryIcon(def.Category) : "[NODE]";
            string baseTitle = string.IsNullOrWhiteSpace(model.Title) ? (def?.DisplayName ?? model.NodeType) : model.Title;
            title = $"{icon} {baseTitle}";
            tooltip = def?.Description ?? string.Empty;
            SetPosition(new Rect(model.PositionX, model.PositionY, WorkflowStudioUxHelpers.DefaultNodeWidth, WorkflowStudioUxHelpers.DefaultNodeHeight));

            if (def != null)
            {
                titleContainer.style.backgroundColor = WorkflowStudioUxHelpers.GetCategoryColor(def.Category);
                foreach (PortDefinition p in def.Ports)
                {
                    Orientation ori = Orientation.Horizontal;
                    Direction dir = p.Direction == PortDirection.Input ? Direction.Input : Direction.Output;
                    Port.Capacity cap = p.AllowMultiple ? Port.Capacity.Multi : Port.Capacity.Single;
                    Port port = InstantiatePort(ori, dir, cap, typeof(float));
                    port.portName = p.DisplayName;
                    port.viewDataKey = p.PortId;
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

            NodeStatusInfo status = WorkflowStudioUxHelpers.GetNodeStatus(model, graph);
            _statusLabel = new Label(status.BadgeText);
            _statusLabel.style.fontSize = 10;
            _statusLabel.style.paddingLeft = 6;
            _statusLabel.style.paddingBottom = 4;
            _statusLabel.style.color = status.IsConfigured ? new Color(0.75f, 0.95f, 0.75f) : new Color(1f, 0.75f, 0.45f);
            extensionContainer.Add(_statusLabel);

            RefreshExpandedState();
            RefreshPorts();
        }

        public void SetRuntimeHighlight(Color? borderColor)
        {
            style.borderTopWidth = borderColor.HasValue ? 2f : 0f;
            style.borderBottomWidth = borderColor.HasValue ? 2f : 0f;
            style.borderLeftWidth = borderColor.HasValue ? 2f : 0f;
            style.borderRightWidth = borderColor.HasValue ? 2f : 0f;
            if (borderColor.HasValue)
            {
                style.borderTopColor = borderColor.Value;
                style.borderBottomColor = borderColor.Value;
                style.borderLeftColor = borderColor.Value;
                style.borderRightColor = borderColor.Value;
            }
        }
    }

    /// <summary>
    /// GraphView canvas for XR AI Visual Workflow Studio supporting collision-free placement,
    /// category styling, status badges, fit-to-view, pan/zoom, multi-selection, and auto-arrange.
    /// </summary>
    public sealed class VisualWorkflowGraphView : GraphView
    {
        private WorkflowGraph _graph;
        private readonly Dictionary<string, VisualWorkflowNodeView> _nodeViews = new Dictionary<string, VisualWorkflowNodeView>(StringComparer.Ordinal);
        private bool _suppressCallbacks;

        public event Action<WorkflowNode> NodeSelected;
        public event Action GraphMutated;

        public VisualWorkflowGraphView()
        {
            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());

            var grid = new GridBackground();
            Insert(0, grid);
            grid.StretchToParentSize();

            graphViewChanged += OnGraphViewChanged;
            RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
            RegisterCallback<DragPerformEvent>(OnDragPerform);
        }

        public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter)
        {
            var compatible = new List<Port>();
            ports.ForEach(port =>
            {
                if (startPort != port && startPort.node != port.node && startPort.direction != port.direction)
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
                    if (_nodeViews.TryGetValue(e.FromNodeId, out VisualWorkflowNodeView fromView) &&
                        _nodeViews.TryGetValue(e.ToNodeId, out VisualWorkflowNodeView toView) &&
                        fromView.OutputPorts.TryGetValue(e.FromPortId, out Port outPort) &&
                        toView.InputPorts.TryGetValue(e.ToPortId, out Port inPort))
                    {
                        Edge edge = outPort.ConnectTo(inPort);
                        edge.viewDataKey = e.EdgeId;
                        AddElement(edge);
                    }
                }
            }
            _suppressCallbacks = false;
        }

        public WorkflowNode CreateNodeAt(string nodeType, Vector2 desiredGraphPos)
        {
            if (_graph == null) return null;
            NodeDefinition def = NodeRegistry.GetByType(nodeType);
            if (def == null) return null;

            Vector2 safePos = WorkflowStudioUxHelpers.FindNonOverlappingPosition(_graph, desiredGraphPos);
            var node = new WorkflowNode
            {
                NodeType = def.TypeId,
                Title = def.DisplayName,
                PositionX = safePos.x,
                PositionY = safePos.y
            };
            _graph.Nodes.Add(node);
            AddNodeView(node);
            GraphMutated?.Invoke();
            return node;
        }

        public void FitToView() => FrameAll();

        public void AutoArrange()
        {
            if (_graph == null || _graph.Nodes.Count == 0) return;
            var depth = new Dictionary<string, int>(StringComparer.Ordinal);
            var q = new Queue<string>();
            foreach (WorkflowNode n in _graph.Nodes.Where(x => x.NodeType == "user_question" || x.NodeType == "scene_event"))
            {
                depth[n.NodeId] = 0;
                q.Enqueue(n.NodeId);
            }
            while (q.Count > 0)
            {
                string cur = q.Dequeue();
                int d = depth[cur];
                foreach (WorkflowEdge e in _graph.Edges.Where(x => x.FromNodeId == cur))
                {
                    if (!depth.ContainsKey(e.ToNodeId))
                    {
                        depth[e.ToNodeId] = d + 1;
                        q.Enqueue(e.ToNodeId);
                    }
                }
            }
            int maxD = depth.Count > 0 ? depth.Values.Max() : 0;
            foreach (WorkflowNode n in _graph.Nodes)
            {
                if (!depth.ContainsKey(n.NodeId)) depth[n.NodeId] = maxD + 1;
            }
            var rowByDepth = new Dictionary<int, int>();
            foreach (WorkflowNode n in _graph.Nodes)
            {
                int d = depth[n.NodeId];
                rowByDepth.TryGetValue(d, out int row);
                rowByDepth[d] = row + 1;
                n.PositionX = 40f + d * 360f;
                n.PositionY = 60f + row * 220f;
            }
            LoadGraph(_graph);
            GraphMutated?.Invoke();
        }

        public void HighlightNodes(string activeNodeId, HashSet<string> completedIds, HashSet<string> failedIds)
        {
            foreach (KeyValuePair<string, VisualWorkflowNodeView> kv in _nodeViews)
            {
                if (kv.Key == activeNodeId) kv.Value.SetRuntimeHighlight(Color.yellow);
                else if (failedIds != null && failedIds.Contains(kv.Key)) kv.Value.SetRuntimeHighlight(Color.red);
                else if (completedIds != null && completedIds.Contains(kv.Key)) kv.Value.SetRuntimeHighlight(Color.green);
                else kv.Value.SetRuntimeHighlight(null);
            }
        }

        private void AddNodeView(WorkflowNode model)
        {
            NodeDefinition def = NodeRegistry.GetByType(model.NodeType);
            var view = new VisualWorkflowNodeView(model, def, _graph);
            view.RegisterCallback<MouseDownEvent>(_ => NodeSelected?.Invoke(model));
            _nodeViews[model.NodeId] = view;
            AddElement(view);
        }

        private GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (_suppressCallbacks || _graph == null) return change;

            bool mutated = false;
            if (change.elementsToRemove != null)
            {
                foreach (GraphElement el in change.elementsToRemove)
                {
                    if (el is VisualWorkflowNodeView nv)
                    {
                        _graph.Nodes.RemoveAll(n => n.NodeId == nv.Model.NodeId);
                        _graph.Edges.RemoveAll(e => e.FromNodeId == nv.Model.NodeId || e.ToNodeId == nv.Model.NodeId);
                        _nodeViews.Remove(nv.Model.NodeId);
                        mutated = true;
                    }
                    else if (el is Edge edge)
                    {
                        _graph.Edges.RemoveAll(e => e.EdgeId == edge.viewDataKey);
                        mutated = true;
                    }
                }
            }

            if (change.edgesToCreate != null)
            {
                foreach (Edge edge in change.edgesToCreate)
                {
                    if (edge.output?.node is VisualWorkflowNodeView fromNv && edge.input?.node is VisualWorkflowNodeView toNv)
                    {
                        var modelEdge = new WorkflowEdge
                        {
                            FromNodeId = fromNv.Model.NodeId,
                            FromPortId = edge.output.viewDataKey,
                            ToNodeId = toNv.Model.NodeId,
                            ToPortId = edge.input.viewDataKey
                        };
                        edge.viewDataKey = modelEdge.EdgeId;
                        _graph.Edges.Add(modelEdge);
                        mutated = true;
                    }
                }
            }

            if (change.movedElements != null)
            {
                foreach (GraphElement el in change.movedElements)
                {
                    if (el is VisualWorkflowNodeView nv)
                    {
                        Rect pos = nv.GetPosition();
                        nv.Model.PositionX = pos.x;
                        nv.Model.PositionY = pos.y;
                        mutated = true;
                    }
                }
            }

            if (mutated) GraphMutated?.Invoke();
            return change;
        }

        private void OnDragUpdated(DragUpdatedEvent evt)
        {
            if (DragAndDrop.GetGenericData("XRAI_NODE_TYPE") is string)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.StopPropagation();
            }
        }

        private void OnDragPerform(DragPerformEvent evt)
        {
            if (DragAndDrop.GetGenericData("XRAI_NODE_TYPE") is string nodeType)
            {
                DragAndDrop.AcceptDrag();
                Vector2 localPos = contentViewContainer.WorldToLocal(evt.localMousePosition);
                CreateNodeAt(nodeType, localPos);
                evt.StopPropagation();
            }
        }
    }
}
