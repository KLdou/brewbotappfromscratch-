using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class BrewBotDbContext(DbContextOptions<BrewBotDbContext> options) : DbContext(options);
