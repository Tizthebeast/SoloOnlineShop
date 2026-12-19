namespace ShopSite.Models;

public static class OrderStatus
{
    public const string Placed = "Placed";
    public const string Confirmed = "Confirmed";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";

    public static readonly string[] All = [Placed, Confirmed, Delivered, Cancelled];
}

/// <summary>
/// The ONLY place that decides which order status changes are allowed.
/// Customer: Placed -> Cancelled.
/// Manager:  Placed -> Confirmed | Cancelled,  Confirmed -> Delivered | Cancelled.
/// </summary>
public static class OrderWorkflow
{
    private static readonly Dictionary<string, string[]> ManagerMoves = new()
    {
        [OrderStatus.Placed] = [OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Confirmed] = [OrderStatus.Delivered, OrderStatus.Cancelled]
    };

    private static readonly Dictionary<string, string[]> CustomerMoves = new()
    {
        [OrderStatus.Placed] = [OrderStatus.Cancelled]
    };

    private static readonly Dictionary<string, string> Decisions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["confirm"] = OrderStatus.Confirmed,
        ["deliver"] = OrderStatus.Delivered,
        ["cancel"] = OrderStatus.Cancelled
    };

    public static bool CanMove(string from, string to, bool byManager)
    {
        var moves = byManager ? ManagerMoves : CustomerMoves;
        return moves.TryGetValue(from, out var allowed) && allowed.Contains(to);
    }

    /// <summary>Statuses a manager may move an order to from its current status.</summary>
    public static IReadOnlyList<string> ManagerOptions(string from) =>
        ManagerMoves.TryGetValue(from, out var allowed) ? allowed : Array.Empty<string>();

    /// <summary>Maps a form value ("confirm", "deliver", "cancel") to a status, or null.</summary>
    public static string? StatusForDecision(string? decision) =>
        decision is not null && Decisions.TryGetValue(decision, out var status) ? status : null;

    public static string DecisionFor(string status) =>
        Decisions.First(pair => pair.Value == status).Key;

    public static string ButtonLabel(string status) => status switch
    {
        OrderStatus.Confirmed => "Confirm order",
        OrderStatus.Delivered => "Mark delivered",
        OrderStatus.Cancelled => "Cancel order",
        _ => status
    };
}
