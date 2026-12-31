using Killer.Api.Contracts;
using Killer.Api.Data;
using Killer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Killer.Api.Services;

public sealed class GameService(GameDbContext db, OperationGate gate)
{
    public async Task<GameStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var game = await db.Games.AsNoTracking().SingleAsync(item => item.Id == 1, cancellationToken);
        var players = await db.Players.AsNoTracking().OrderBy(player => player.Id).ToListAsync(cancellationToken);
        return ToStatus(game, players);
    }

    public async Task<SecretMission?> GetMissionAsync(int playerId, CancellationToken cancellationToken = default)
    {
        var game = await db.Games.AsNoTracking().SingleAsync(item => item.Id == 1, cancellationToken);
        if (!game.Started || game.Finished) return null;
        var player = await db.Players.AsNoTracking().SingleOrDefaultAsync(item => item.Id == playerId && item.Active, cancellationToken);
        if (player?.TargetPlayerId is not int targetId || player.Challenge is null) return null;
        var target = await db.Players.AsNoTracking().SingleOrDefaultAsync(item => item.Id == targetId, cancellationToken);
        return target is null ? null : new SecretMission(player.Id, player.Name, target.Name, player.Challenge);
    }

    public async Task<GameStatus?> StartNewGameAsync(bool allowActiveRestart = false, CancellationToken cancellationToken = default)
    {
        using var operation = await gate.EnterAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var game = await db.Games.SingleAsync(item => item.Id == 1, cancellationToken);
        if (game.Started && !game.Finished && !allowActiveRestart)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }
        var players = await db.Players.OrderBy(player => player.Id).ToListAsync(cancellationToken);
        Shuffle(players);
        var challenges = ChallengeCatalog.All.ToList();
        Shuffle(challenges);

        for (var index = 0; index < players.Count; index++)
        {
            players[index].Active = true;
            players[index].TargetPlayerId = players[(index + 1) % players.Count].Id;
            players[index].Challenge = challenges[index];
        }
        db.Eliminations.RemoveRange(await db.Eliminations.ToListAsync(cancellationToken));
        game.Started = true;
        game.Finished = false;
        game.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToStatus(game, players);
    }

    public async Task<(bool Success, string Message, GameStatus? Status)> EliminateAsync(int killerId, int victimId, CancellationToken cancellationToken = default)
    {
        using var operation = await gate.EnterAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var game = await db.Games.SingleAsync(item => item.Id == 1, cancellationToken);
        if (!game.Started || game.Finished) return await Rollback(transaction, false, "Aucune partie en cours.", null);
        if (killerId == victimId) return await Rollback(transaction, false, "Un joueur ne peut pas s'éliminer lui-même.", null);

        var killer = await db.Players.SingleOrDefaultAsync(player => player.Id == killerId, cancellationToken);
        var victim = await db.Players.SingleOrDefaultAsync(player => player.Id == victimId, cancellationToken);
        if (killer is null || victim is null || !killer.Active || !victim.Active)
            return await Rollback(transaction, false, "Ce joueur est déjà éliminé ou inconnu.", null);
        if (killer.TargetPlayerId != victim.Id)
            return await Rollback(transaction, false, "Cette personne n'est pas ta cible actuelle.", null);

        db.Eliminations.Add(new Elimination
        {
            KillerPlayerId = killer.Id,
            EliminatedPlayerId = victim.Id,
            PreviousTargetPlayerId = killer.TargetPlayerId,
            PreviousChallenge = killer.Challenge
        });
        killer.TargetPlayerId = victim.TargetPlayerId;
        killer.Challenge = victim.Challenge;
        victim.Active = false;
        var activeCount = await db.Players.CountAsync(player => player.Active, cancellationToken) - 1;
        if (activeCount == 1)
        {
            game.Finished = true;
            killer.TargetPlayerId = null;
            killer.Challenge = null;
        }
        game.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var players = await db.Players.AsNoTracking().OrderBy(player => player.Id).ToListAsync(cancellationToken);
        return (true, "Élimination enregistrée.", ToStatus(game, players));
    }

    public async Task<(bool Success, string Message, GameStatus? Status)> UndoLastEliminationAsync(CancellationToken cancellationToken = default)
    {
        using var operation = await gate.EnterAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var elimination = await db.Eliminations.OrderByDescending(item => item.Id).FirstOrDefaultAsync(cancellationToken);
        if (elimination is null) return await Rollback(transaction, false, "Aucune élimination à annuler.", null);
        var killer = await db.Players.SingleAsync(player => player.Id == elimination.KillerPlayerId, cancellationToken);
        var victim = await db.Players.SingleAsync(player => player.Id == elimination.EliminatedPlayerId, cancellationToken);
        var game = await db.Games.SingleAsync(item => item.Id == 1, cancellationToken);
        killer.TargetPlayerId = elimination.PreviousTargetPlayerId;
        killer.Challenge = elimination.PreviousChallenge;
        victim.Active = true;
        game.Finished = false;
        game.UpdatedAtUtc = DateTime.UtcNow;
        db.Eliminations.Remove(elimination);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var players = await db.Players.AsNoTracking().OrderBy(player => player.Id).ToListAsync(cancellationToken);
        return (true, "Dernière élimination annulée.", ToStatus(game, players));
    }

    public async Task<GameStatus> ResetAsync(CancellationToken cancellationToken = default)
    {
        using var operation = await gate.EnterAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var game = await db.Games.SingleAsync(item => item.Id == 1, cancellationToken);
        var players = await db.Players.OrderBy(player => player.Id).ToListAsync(cancellationToken);
        foreach (var player in players)
        {
            player.Active = true;
            player.TargetPlayerId = null;
            player.Challenge = null;
        }
        db.Eliminations.RemoveRange(await db.Eliminations.ToListAsync(cancellationToken));
        game.Started = false;
        game.Finished = false;
        game.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToStatus(game, players);
    }

    private static GameStatus ToStatus(GameState game, IReadOnlyCollection<Player> players)
    {
        var roster = players.OrderBy(player => player.Id).Select(player => new PlayerStatus(player.Id, player.Name, player.Active)).ToArray();
        return new GameStatus(game.Started, game.Finished, roster.Count(player => player.Active), roster.Count(player => !player.Active), roster);
    }

    private static void Shuffle<T>(IList<T> values)
    {
        for (var index = values.Count - 1; index > 0; index--)
        {
            var other = Random.Shared.Next(index + 1);
            (values[index], values[other]) = (values[other], values[index]);
        }
    }

    private static async Task<(bool Success, string Message, GameStatus? Status)> Rollback(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction, bool success, string message, GameStatus? status)
    {
        await transaction.RollbackAsync();
        return (success, message, status);
    }
}
