using Microsoft.EntityFrameworkCore;

namespace Server;

public sealed class ServerDb(DbContextOptions<ServerDb> options) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Run> Runs => Set<Run>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Player>(player =>
        {
            player.Property(p => p.Id).HasIdentityOptions(startValue: 1000); // four digits from the first player on
            player.HasIndex(p => p.FirebaseUid).IsUnique();
            player.Property(p => p.Name).HasMaxLength(PlayerName.MaxLength);
            player.Property(p => p.Created).HasDefaultValueSql("now()");
            player.Property(p => p.Quests).HasDefaultValueSql("'{}'");
            player.HasOne<Player>().WithMany().HasForeignKey(p => p.ReplacedById).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Ticket>(ticket =>
        {
            ticket.HasOne<Player>().WithMany().HasForeignKey(t => t.PlayerId);
            ticket.Property(t => t.Seed).HasConversion<long>(); // Postgres has no unsigned numbers
        });

        model.Entity<Run>(run =>
        {
            run.HasOne<Player>().WithMany().HasForeignKey(r => r.PlayerId);
            run.HasOne<Ticket>().WithOne().HasForeignKey<Run>(r => r.TicketId); // unique: a ticket is good for one run
            run.Property(r => r.Platform).HasMaxLength(RunEndpoints.LabelLength);
            // One column per field, named like it. A new field needs a migration; the server does not start without it.
            run.ComplexProperty(r => r.Record, record =>
            {
                record.Ignore(r => r.Date); // the phone's clock; ReceivedAt is ours
                record.Property(r => r.Seed).HasConversion<long>();
                foreach (var column in record.Metadata.ComplexType.GetProperties()) column.SetColumnName(column.Name);
            });
        });
    }
}
