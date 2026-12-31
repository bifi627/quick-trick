using Microsoft.EntityFrameworkCore;

namespace Server;

public sealed class ServerDb(DbContextOptions<ServerDb> options) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Run> Runs => Set<Run>();
    public DbSet<Day> Days => Set<Day>();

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

        model.Entity<Day>(day =>
        {
            day.HasKey(d => d.Date);
            day.Property(d => d.Seed).HasConversion<long>();
            day.Ignore(d => d.Challenge);
            // The Owner writes days by hand, and marks that make no sense would fail every run of the day. The kind of challenge is not checked.
            day.ToTable(table => table.HasCheckConstraint("CK_Days_Marks",
                """cardinality("Marks") = 3 AND "Marks"[1] > 0 AND "Marks"[2] > "Marks"[1] AND "Marks"[3] > "Marks"[2]"""));
        });

        model.Entity<Run>(run =>
        {
            run.HasOne<Day>().WithMany().HasForeignKey(r => r.Day);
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
