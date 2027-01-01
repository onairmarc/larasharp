---
slug: /database
---

# Getting Started

- [Configure the Connection](#configure-the-connection)
- [Register a Database Context](#register-a-database-context)
- [Check the Connection](#check-the-connection)

Before you store books, let's connect your `Bookshop` application to MySQL and check the connection from a route. Start with the ASP.NET Core web project from
[installation](../getting-started/installation.md), with LaraSharp installed and implicit usings enabled.

## Configure the Connection

Create an empty `bookshop` database on your local MySQL server. From the project directory, set these environment variables, replacing the sample credentials
with your own:

```bash
export Database__Provider=mysql
export ConnectionStrings__DefaultConnection='Server=localhost;Database=bookshop;User ID=bookshop;Password=your-password'
```

ASP.NET Core reads `__` as `:` in configuration keys. LaraSharp reads the connection string from `ConnectionStrings:DefaultConnection`. For MySQL, it assumes
server version `8.0.0` unless you set `Database__MySqlServerVersion`.

If you omit `Database__Provider`, LaraSharp uses SQLite. You can use SQLite for Entity Framework Core queries, but LaraSharp's built-in migration runner
requires MySQL.

## Register a Database Context

Entity Framework Core uses a database context to query and save your data. Create `Database/BookshopContext.cs`:

```csharp
using Microsoft.EntityFrameworkCore;

namespace Bookshop.Database;

public sealed class BookshopContext(DbContextOptions<BookshopContext> options) : DbContext(options)
{
}
```

In `Program.cs`, register the context with `WithDatabase`:

```csharp
using Bookshop.Database;
using Bookshop.Routes;
using LaraSharp;

var app = await Application.Configure(args)
    .WithDatabase<BookshopContext>()
    .WithRoutes<WebRoutes>()
    .BuildAsync();

await app.RunAsync();
```

## Check the Connection

Open the file that defines `WebRoutes`, add `using Bookshop.Database;`, and place this route inside `Map(Router routes)`:

```csharp
routes.Get("/database", async (BookshopContext db, CancellationToken token) =>
    await db.Database.CanConnectAsync(token) ? "Connected" : "Unavailable");
```

Run `dotnet run` in the same shell and visit `/database` at the address printed in your terminal. ASP.NET Core supplies the context for each request.
If you see `Unavailable`, check the server address, database name, and credentials.

Once you see `Connected`, remove the diagnostic route. Registering a context leaves the schema unchanged. Next, [create the books table](./migrations.md).
