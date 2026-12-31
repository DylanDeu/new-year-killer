namespace Killer.Api.Contracts;

public sealed record PlayerStatus(int Id, string Name, bool Active);
public sealed record GameStatus(bool Started, bool Finished, int ActiveCount, int EliminatedCount, IReadOnlyList<PlayerStatus> Players);
public sealed record SecretMission(int PlayerId, string PlayerName, string TargetName, string Challenge);
public sealed record ApiMessage(string Message);
public sealed record AdminUnlockRequest(string Pin);
public sealed record AdminTokenResponse(string Token, DateTime ExpiresAtUtc);
public sealed record EliminationRequest(int KillerPlayerId, int EliminatedPlayerId);
