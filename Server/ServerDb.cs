using Microsoft.EntityFrameworkCore;

namespace Server;

public sealed class ServerDb(DbContextOptions<ServerDb> options) : DbContext(options);
