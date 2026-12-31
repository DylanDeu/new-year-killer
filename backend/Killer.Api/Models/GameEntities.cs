namespace Killer.Api.Models;

public sealed class GameState
{
    public int Id { get; set; } = 1;
    public bool Started { get; set; }
    public bool Finished { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Player
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public bool Active { get; set; } = true;
    public int? TargetPlayerId { get; set; }
    public string? Challenge { get; set; }
}

public sealed class Elimination
{
    public int Id { get; set; }
    public int KillerPlayerId { get; set; }
    public int EliminatedPlayerId { get; set; }
    public int? PreviousTargetPlayerId { get; set; }
    public string? PreviousChallenge { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
