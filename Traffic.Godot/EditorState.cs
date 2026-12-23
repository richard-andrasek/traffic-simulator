using Traffic.Core;

public enum EditorTool { Select, DrawRoad, PlaceSign, PlaceStop, PlaceYield, PlaceLight }

/// <summary>What the editor is doing: active tool, selection (at most one road, Node, sign or car), snapping.</summary>
public sealed class EditorState
{
    public EditorTool Tool { get; private set; }
    public PickKind SelectedKind { get; private set; }
    public int SelectedId { get; private set; }
    public bool SnapEnabled { get; set; } = true;

    /// <summary>The approaches (road into Node) to highlight on the map: Node Properties' row under the mouse.</summary>
    public IReadOnlyList<(int Road, int Node)> HighlightedApproaches { get; set; } = [];

    /// <summary>The camera follows the selected car; any new selection ends it.</summary>
    public bool Following { get; set; }

    /// <summary>The road type DrawRoad draws; null draws a divided road (two one-way roads).</summary>
    public RoadType? DrawType { get; private set; } = RoadType.SingleLane;

    public int? SelectedRoad => Selected(PickKind.Road);
    public int? SelectedNode => Selected(PickKind.Node);
    public int? SelectedSign => Selected(PickKind.Sign);
    public int? SelectedCar => Selected(PickKind.Car);

    public event Action? Changed;

    public void SetTool(EditorTool tool) => Set(tool, PickKind.None, 0);

    public void SetDrawTool(RoadType? type)
    {
        bool changed = DrawType != type;
        DrawType = type;
        Set(EditorTool.DrawRoad, PickKind.None, 0);
        if (changed)
            Changed?.Invoke();
    }

    /// <summary>Road, Node, Sign or Car.</summary>
    public void Select(PickKind kind, int id) => Set(Tool, kind, id);

    public void ClearSelection() => Set(Tool, PickKind.None, 0);

    /// <summary>Drops a selection that no longer exists (deleted, or the car left the map).</summary>
    public void Prune(Simulation simulation)
    {
        RoadNetwork network = simulation.Network;
        bool exists = SelectedKind switch
        {
            PickKind.Road => network.Roads.ContainsKey(SelectedId),
            PickKind.Node => network.Nodes.ContainsKey(SelectedId),
            PickKind.Sign => network.Signs.ContainsKey(SelectedId),
            PickKind.Car => simulation.Cars.Any(c => c.Id == SelectedId),
            _ => true,
        };
        if (!exists)
            ClearSelection();
    }

    int? Selected(PickKind kind) => SelectedKind == kind ? SelectedId : null;

    void Set(EditorTool tool, PickKind kind, int id)
    {
        if ((Tool, SelectedKind, SelectedId) == (tool, kind, id))
            return;
        (Tool, SelectedKind, SelectedId, Following) = (tool, kind, id, false);
        Changed?.Invoke();
    }
}
