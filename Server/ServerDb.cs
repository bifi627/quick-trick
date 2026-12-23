using Microsoft.EntityFrameworkCore;

namespace Server;

public sealed class ServerDb(DbContextOptions<ServerDb> options) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();

    protected override void OnModelCreating(ModelBuilder model) => model.Entity<Player>(player =>
    {
        player.Property(p => p.Id).HasIdentityOptions(startValue: 1000); // four digits from the first player on
        player.HasIndex(p => p.FirebaseUid).IsUnique();
        player.Property(p => p.Name).HasMaxLength(PlayerName.MaxLength);
        player.Property(p => p.Created).HasDefaultValueSql("now()");
    });
}
