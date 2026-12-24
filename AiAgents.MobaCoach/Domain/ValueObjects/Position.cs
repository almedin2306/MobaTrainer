namespace AiAgents.MobaCoach.Domain.ValueObjects;

/// <summary>
/// Represents a position on the 10x5 game grid.
/// Immutable value object.
/// </summary>
public readonly record struct Position
{
    /// <summary>
    /// X coordinate (0-9 for a 10-wide grid)
    /// </summary>
    public int X { get; init; }

    /// <summary>
    /// Y coordinate (0-4 for a 5-tall grid)
    /// </summary>
    public int Y { get; init; }

    /// <summary>
    /// Grid width constant
    /// </summary>
    public const int GridWidth = 10;

    /// <summary>
    /// Grid height constant
    /// </summary>
    public const int GridHeight = 5;

    public Position(int x, int y)
    {
        X = Math.Clamp(x, 0, GridWidth - 1);
        Y = Math.Clamp(y, 0, GridHeight - 1);
    }

    /// <summary>
    /// Calculate Manhattan distance to another position
    /// </summary>
    public int ManhattanDistanceTo(Position other)
    {
        return Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
    }

    /// <summary>
    /// Calculate Euclidean distance to another position
    /// </summary>
    public double EuclideanDistanceTo(Position other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Check if position is within the grid bounds
    /// </summary>
    public bool IsValid => X >= 0 && X < GridWidth && Y >= 0 && Y < GridHeight;

    /// <summary>
    /// Check if this position is in the "safe zone" (near tower/base)
    /// Safe zone is defined as X < 2 (left side of grid)
    /// </summary>
    public bool IsInSafeZone => X < 2;

    /// <summary>
    /// Check if this position is in the "danger zone" (enemy territory)
    /// Danger zone is defined as X > 7 (right side of grid)
    /// </summary>
    public bool IsInDangerZone => X > 7;

    /// <summary>
    /// Get all adjacent positions (orthogonal only)
    /// </summary>
    public IEnumerable<Position> GetAdjacentPositions()
    {
        if (X > 0) yield return new Position(X - 1, Y);
        if (X < GridWidth - 1) yield return new Position(X + 1, Y);
        if (Y > 0) yield return new Position(X, Y - 1);
        if (Y < GridHeight - 1) yield return new Position(X, Y + 1);
    }

    /// <summary>
    /// Move towards a target position by one step
    /// </summary>
    public Position MoveTowards(Position target)
    {
        var dx = Math.Sign(target.X - X);
        var dy = Math.Sign(target.Y - Y);

        // Prefer horizontal movement
        if (dx != 0) return new Position(X + dx, Y);
        if (dy != 0) return new Position(X, Y + dy);
        return this;
    }

    public override string ToString() => $"({X}, {Y})";

    /// <summary>
    /// Create a position from grid cell index (0-49 for 10x5 grid)
    /// </summary>
    public static Position FromIndex(int index)
    {
        return new Position(index % GridWidth, index / GridWidth);
    }

    /// <summary>
    /// Convert to grid cell index
    /// </summary>
    public int ToIndex() => Y * GridWidth + X;
}