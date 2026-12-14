using Traffic.Core;

public enum EditorTool { Select, DrawRoad }

/// <summary>What the editor is doing: active tool, selection (at most one road or Node), snapping.</summary>
public sealed class EditorState
{
    public EditorTool Tool { get; private set; }
    public int? SelectedRoad { get; private set; }
    public int? SelectedNode { get; private set; }
    public bool SnapEnabled { get; set; } = true;

    public event Action? Changed;

    public void SetTool(EditorTool tool) => Set(tool, null, null);

    public void SelectRoad(int roadId) => Set(Tool, roadId, null);

    public void SelectNode(int nodeId) => Set(Tool, null, nodeId);

    public void ClearSelection() => Set(Tool, null, null);

    /// <summary>Drops a selection whose road or Node no longer exists.</summary>
    public void Prune(RoadNetwork network)
    {
        if (SelectedRoad is int road && !network.Roads.ContainsKey(road) || SelectedNode is int node && !network.Nodes.ContainsKey(node))
            ClearSelection();
    }

    void Set(EditorTool tool, int? road, int? node)
    {
        if ((Tool, SelectedRoad, SelectedNode) == (tool, road, node))
            return;
        (Tool, SelectedRoad, SelectedNode) = (tool, road, node);
        Changed?.Invoke();
    }
}
