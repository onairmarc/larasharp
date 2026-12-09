using Microsoft.EntityFrameworkCore;

namespace Laravel.ExampleApp.Database;

public sealed class ExampleContext(DbContextOptions<ExampleContext> options) : DbContext(options);
