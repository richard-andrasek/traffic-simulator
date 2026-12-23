using Godot;
using Traffic.Core;

/// <summary>The Stop sign and Yield sign tools (MILESTONE_6 section 6.1): click a road near an end to sign that
/// approach, a Node to sign every approach; clicking a sign that is already there removes it. The tool stays active;
/// Esc returns to Select. Also draws the approach highlighted from Node Properties.</summary>
public partial class JunctionSignTool : Node2D
{
    static readonly Color GhostTint = new(1, 1, 1, 0.6f);
    static readonly Color RefusedTint = new(1, 0.2f, 0.2f, 0.7f);
    static readonly Color HighlightColor = new(0.55f, 0.8f, 1f, 0.45f);
    const float HighlightLength = 30; // meters of the approach shown

    Main main = null!;
    int? targetNode;
    bool wholeNode;
    List<(int Road, int Node)> targets = [];

    public void Init(Main main) => this.main = main;

    RoadNetwork Network => main.Simulation.Network;
    JunctionSign? ToolSign => main.State.Tool switch { EditorTool.PlaceStop => JunctionSign.Stop, EditorTool.PlaceYield => JunctionSign.Yield, _ => null };

    public override void _Process(double delta)
    {
        (targetNode, targets, wholeNode) = (null, [], false);
        if (ToolSign is not null)
        {
            Pick pick = Picker.At(Network, null, GetGlobalMousePosition(), GetCanvasTransform().X.Length());
            if (pick.Kind == PickKind.Node)
                (targetNode, targets, wholeNode) = (pick.Id, [.. Network.ApproachesTo(pick.Id).Select(r => (r.Id, pick.Id))], true);
            else if (pick.Kind == PickKind.Road && Network.Roads[pick.Id] is Road road)
            {
                int end = pick.T < 0.5f ? road.NodeA : road.NodeB;
                (targetNode, targets) = (end, road.DrivesInto(end) ? [(road.Id, end)] : []);
            }
        }
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (ToolSign is not JunctionSign sign)
            return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                GetViewport().GuiReleaseFocus();
                if (targetNode is int node && targets.Count > 0 && Network.TakesJunctionSigns(node))
                {
                    // Toggle: if every targeted approach already has this sign, take it away.
                    JunctionSign put = targets.All(t => Network.Roads[t.Road].SignInto(node) == sign) ? JunctionSign.None : sign;
                    if (wholeNode)
                        NetworkEditor.SetAllApproaches(Network, node, put);
                    else
                        NetworkEditor.SetJunctionSign(Network, targets[0].Road, node, put);
                }
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                main.State.SetTool(EditorTool.Select);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _Draw()
    {
        foreach (var (road, node) in main.State.HighlightedApproaches)
        {
            if (!Network.Roads.ContainsKey(road) || !Network.Nodes.ContainsKey(node))
                continue;
            RoadCurve curve = Network.CurveOf(road);
            bool intoB = Network.Roads[road].NodeB == node;
            var (first, second) = curve.SplitAt(curve.TAt(intoB ? curve.Length - HighlightLength : HighlightLength));
            DrawPolyline((intoB ? second : first).Flatten().ToGodot(), HighlightColor, Network.Roads[road].Width);
        }
        if (ToolSign is not JunctionSign sign || targetNode is not int at)
            return;
        bool allowed = Network.TakesJunctionSigns(at) && targets.Count > 0;
        if (targets.Count == 0)
            DrawCircle(Network.Nodes[at].Position.ToGodot(), RoadsView.SignSize, RefusedTint);
        foreach (var (r, n) in targets)
            RoadsView.DrawJunctionSign(this, Picker.JunctionSignPosition(Network, r, n).ToGodot(), sign, allowed ? GhostTint : RefusedTint);
    }
}
