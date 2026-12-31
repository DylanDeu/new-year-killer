using Killer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Killer.Api.Data;

public sealed class GameDbContext(DbContextOptions<GameDbContext> options) : DbContext(options)
{
    public DbSet<GameState> Games => Set<GameState>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Elimination> Eliminations => Set<Elimination>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GameState>().HasKey(game => game.Id);
        modelBuilder.Entity<Player>().HasKey(player => player.Id);
        modelBuilder.Entity<Player>().HasIndex(player => player.Name).IsUnique();
        modelBuilder.Entity<Elimination>().HasKey(elimination => elimination.Id);
    }
}
