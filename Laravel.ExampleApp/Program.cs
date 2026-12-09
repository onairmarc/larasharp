using Laravel;
using FluentMigrator.Runner;
using Laravel.ExampleApp.Database;
using Laravel.ExampleApp.Routes;
using Microsoft.EntityFrameworkCore;

return await Application.ConfigureCommands(args, builder =>
{
    var connection = builder.NativeBuilder.Configuration.GetConnectionString("DefaultConnection")!;
    builder.WithDatabase<ExampleContext>(
            options => options.UseSqlite(connection),
            runner => runner.AddSQLite().WithGlobalConnectionString(connection)
                .ScanIn(typeof(CreateItems).Assembly).For.Migrations())
        .WithRoutes<WebRoutes>()
        .WithRoutes<ApiRoutes>(prefix: "/api");
}).RunAsync();
