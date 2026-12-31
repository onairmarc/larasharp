using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace LaraSharp.Tests.Database;

public class SchemaCreationTests
{
    [Fact]
    public void Create_ValidDeclarations_BuildsNativeTableAndUniqueIndex()
    {
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite");
        var schema = new Schema(builder);
        schema.Create("widgets", table =>
        {
            table.Id();
            table.String("name").Unique().Annotation("custom", "value");
            table.Int("quantity");
            table.Long("other");
            table.Timestamps();
        });

        Assert.Equal(2, builder.Operations.Count);
        var table = Assert.IsType<CreateTableOperation>(builder.Operations[0]);
        var index = Assert.IsType<CreateIndexOperation>(builder.Operations[1]);
        Assert.Equal("PK_widgets", table.PrimaryKey!.Name);
        Assert.Equal("widgets", table.Name);
        Assert.Equal(["id", "name", "quantity", "other", "created_at", "updated_at"], table.Columns.Select(column => column.Name));
        Assert.Equal(["id"], table.PrimaryKey.Columns);
        Assert.Equal(typeof(long), table.Columns[0].ClrType);
        Assert.Equal(true, table.Columns[0]["Sqlite:Autoincrement"]);
        Assert.Equal(typeof(string), table.Columns[1].ClrType);
        Assert.Equal(255, table.Columns[1].MaxLength);
        Assert.Equal("value", table.Columns[1]["custom"]);
        Assert.Equal(typeof(int), table.Columns[2].ClrType);
        Assert.Equal(typeof(long), table.Columns[3].ClrType);
        Assert.All(table.Columns.Take(4), column => Assert.False(column.IsNullable));
        Assert.Null(table.Columns[2].FindAnnotation("Sqlite:Autoincrement"));
        Assert.Null(table.Columns[3].FindAnnotation("Sqlite:Autoincrement"));
        Assert.All(table.Columns.Skip(4), column =>
        {
            Assert.True(column.IsNullable);
            Assert.Equal(typeof(DateTime), column.ClrType);
            Assert.Null(column.DefaultValue);
            Assert.Null(column.DefaultValueSql);
        });
        Assert.Equal("IX_widgets_name", index.Name);
        Assert.Equal("widgets", index.Table);
        Assert.Equal(["name"], index.Columns);
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Create_MixedDeclarations_ValidatesAndSupportsNativeOperations()
    {
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite");
        var schema = new Schema(builder);
        Assert.Same(builder, schema.NativeBuilder);
        Assert.Throws<ArgumentException>(() => schema.Create(" ", table => table.Int("id")));
        Assert.Throws<ArgumentException>(() => schema.Drop(" "));
        Assert.Throws<ArgumentNullException>(() => schema.Create("widgets", null!));
        Assert.Throws<InvalidOperationException>(() => schema.Create("widgets", _ =>
        {
        }));
        Assert.Throws<ArgumentException>(() => schema.Create("widgets", table => table.Int(" ")));
        Assert.Throws<ArgumentException>(() => schema.Create("widgets", table => table.String("name").Unique(" ")));
        Assert.Throws<ArgumentOutOfRangeException>(() => schema.Create("widgets", table => table.String("name", 0)));
        Assert.Empty(builder.Operations);
        schema.Create("widgets", table => table.String("name", 12).Nullable());
        var table = Assert.IsType<CreateTableOperation>(Assert.Single(builder.Operations));
        Assert.Equal(12, Assert.Single(table.Columns).MaxLength);
        Assert.True(table.Columns[0].IsNullable);
        schema.NativeBuilder.DropTable("widgets");
        Assert.IsType<DropTableOperation>(builder.Operations[1]);
    }

    [Fact]
    public void Create_CallbackThrows_DoesNotAppendOperations()
    {
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite");
        var schema = new Schema(builder);
        Assert.Throws<InvalidOperationException>(() => schema.Create("widgets", table =>
        {
            table.String("name").Unique();

            throw new InvalidOperationException();
        }));
        Assert.Empty(builder.Operations);
    }

    [Fact]
    public void Create_UnknownProvider_PreservesIdentityIntent()
    {
        var builder = new MigrationBuilder("unsupported");
        new Schema(builder).Create("widgets", table => table.Id());
        var table = Assert.IsType<CreateTableOperation>(Assert.Single(builder.Operations));
        Assert.Equal(true, table.Columns[0][SchemaAnnotations.GeneratedIdentity]);
        Assert.Null(table.Columns[0].FindAnnotation("MySql:ValueGenerationStrategy"));
        Assert.Null(table.Columns[0].FindAnnotation("Sqlite:Autoincrement"));
    }

    [Fact]
    public void Create_MySqlIdentity_UsesProviderAnnotation()
    {
        var builder = new MigrationBuilder("Pomelo.EntityFrameworkCore.MySql");
        new Schema(builder).Create("widgets", table => table.Id());
        var table = Assert.IsType<CreateTableOperation>(Assert.Single(builder.Operations));
        Assert.Equal(1, table.Columns[0]["MySql:ValueGenerationStrategy"]);
        Assert.Equal(true, table.Columns[0][SchemaAnnotations.GeneratedIdentity]);
    }

    [Theory]
    [InlineData("Pomelo.EntityFrameworkCore.MySql", "MySql:ValueGenerationStrategy", 0)]
    [InlineData("Microsoft.EntityFrameworkCore.Sqlite", "Sqlite:Autoincrement", false)]
    public void Create_AuthoredIdentityAnnotation_IsPreserved(string provider, string annotation, object value)
    {
        var builder = new MigrationBuilder(provider);
        new Schema(builder).Create("widgets", table => table.Id().Annotation(annotation, value));
        var table = Assert.IsType<CreateTableOperation>(Assert.Single(builder.Operations));
        Assert.Equal(value, table.Columns[0][annotation]);
        Assert.Equal(true, table.Columns[0][SchemaAnnotations.GeneratedIdentity]);
    }
}
