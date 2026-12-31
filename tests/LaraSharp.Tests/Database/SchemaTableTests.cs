using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Migrations.Operations.Builders;
using Xunit;

namespace LaraSharp.Tests.Database;

public class SchemaTableTests
{
    [Fact]
    public void Table_Declarations_AppendNativeOperationsInOrder()
    {
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite");
        var schema = new Schema(builder);
        schema.Rename("old_widgets", "widgets");
        schema.Table("widgets", table =>
        {
            table.RenameColumn("old_name", "name");
            table.DropColumn("unused");
            table.Index("IX_widgets_name", ["name", "id"], true).Annotation("provider", "value");
            table.DropIndex("IX_old");
            table.PrimaryKey("PK_widgets", ["id"]);
            table.DropPrimaryKey("PK_old");
            table.UniqueConstraint("AK_widgets_name", ["name"]);
            table.DropUniqueConstraint("AK_old");
            table.ForeignKey("FK_widgets_notes", ["note_id"], "notes", ["id"],
                (ReferentialAction.Cascade, ReferentialAction.SetNull));
            table.DropForeignKey("FK_old");
        });

        Assert.Same(builder, schema.NativeBuilder);
        var rename = Assert.IsType<RenameTableOperation>(builder.Operations[0]);
        Assert.Equal("old_widgets", rename.Name);
        Assert.Equal("widgets", rename.NewName);
        var renameColumn = Assert.IsType<RenameColumnOperation>(builder.Operations[1]);
        Assert.Equal("old_name", renameColumn.Name);
        Assert.Equal("name", renameColumn.NewName);
        Assert.Equal("widgets", renameColumn.Table);
        var dropColumn = Assert.IsType<DropColumnOperation>(builder.Operations[2]);
        Assert.Equal("unused", dropColumn.Name);
        Assert.Equal("widgets", dropColumn.Table);
        var index = Assert.IsType<CreateIndexOperation>(builder.Operations[3]);
        Assert.Equal("IX_widgets_name", index.Name);
        Assert.Equal("widgets", index.Table);
        Assert.Equal(["name", "id"], index.Columns);
        Assert.True(index.IsUnique);
        Assert.Equal("value", index["provider"]);
        Assert.Equal("IX_old", Assert.IsType<DropIndexOperation>(builder.Operations[4]).Name);
        var primary = Assert.IsType<AddPrimaryKeyOperation>(builder.Operations[5]);
        Assert.Equal("PK_widgets", primary.Name);
        Assert.Equal("widgets", primary.Table);
        Assert.Equal(["id"], primary.Columns);
        Assert.Equal("PK_old", Assert.IsType<DropPrimaryKeyOperation>(builder.Operations[6]).Name);
        var unique = Assert.IsType<AddUniqueConstraintOperation>(builder.Operations[7]);
        Assert.Equal("AK_widgets_name", unique.Name);
        Assert.Equal("widgets", unique.Table);
        Assert.Equal(["name"], unique.Columns);
        Assert.Equal("AK_old", Assert.IsType<DropUniqueConstraintOperation>(builder.Operations[8]).Name);
        var foreign = Assert.IsType<AddForeignKeyOperation>(builder.Operations[9]);
        Assert.Equal("FK_widgets_notes", foreign.Name);
        Assert.Equal("widgets", foreign.Table);
        Assert.Equal(["note_id"], foreign.Columns);
        Assert.Equal("notes", foreign.PrincipalTable);
        Assert.Equal(["id"], Assert.IsType<string[]>(foreign.PrincipalColumns));
        Assert.Equal(ReferentialAction.Cascade, foreign.OnUpdate);
        Assert.Equal(ReferentialAction.SetNull, foreign.OnDelete);
        Assert.Equal("FK_old", Assert.IsType<DropForeignKeyOperation>(builder.Operations[10]).Name);
        Assert.Equal(11, builder.Operations.Count);
    }

    [Fact]
    public void ForeignKey_DefaultActions_AreNoAction()
    {
        var builder = new MigrationBuilder("provider");
        new Schema(builder).Table("widgets", table => table.ForeignKey("fk", ["note_id"], "notes", ["id"]));

        var foreign = Assert.IsType<AddForeignKeyOperation>(Assert.Single(builder.Operations));
        Assert.Equal(ReferentialAction.NoAction, foreign.OnUpdate);
        Assert.Equal(ReferentialAction.NoAction, foreign.OnDelete);
    }

    [Fact]
    public void Table_InvalidDeclarations_ThrowWithoutAppendingInvalidOperations()
    {
        var builder = new MigrationBuilder("provider");
        var schema = new Schema(builder);
        Assert.Throws<ArgumentException>(() => schema.Rename(" ", "new"));
        Assert.Throws<ArgumentException>(() => schema.Rename("old", " "));
        Assert.Throws<ArgumentException>(() => schema.Table(" ", _ =>
        {
        }));
        Assert.Throws<ArgumentNullException>(() => schema.Table("widgets", null!));
        schema.Table("widgets", table =>
        {
            Assert.Throws<ArgumentException>(() => table.DropColumn(" "));
            Assert.Throws<ArgumentException>(() => table.RenameColumn("id", " "));
            Assert.Throws<ArgumentException>(() => table.Index(" ", ["id"]));
            Assert.Throws<ArgumentNullException>(() => table.Index("index", null!));
            Assert.Throws<ArgumentException>(() => table.Index("index", []));
            Assert.Throws<ArgumentException>(() => table.PrimaryKey("key", [" "]));
            Assert.Throws<ArgumentException>(() => table.UniqueConstraint(" ", ["id"]));
            Assert.Throws<ArgumentException>(() => table.ForeignKey("fk", ["id"], "notes", []));
            Assert.Throws<ArgumentException>(() => table.ForeignKey("fk", ["id", "other"], "notes", ["id"]));
            Assert.Throws<ArgumentException>(() => table.ForeignKey("fk", ["id"], " ", ["id"]));
            Assert.Throws<ArgumentException>(() => table.DropIndex(" "));
            Assert.Throws<ArgumentException>(() => table.DropPrimaryKey(" "));
            Assert.Throws<ArgumentException>(() => table.DropUniqueConstraint(" "));
            Assert.Throws<ArgumentException>(() => table.DropForeignKey(" "));
        });
        Assert.Empty(builder.Operations);
    }

    [Fact]
    public void Table_CallbackThrows_PropagatesAndKeepsEarlierDeclarations()
    {
        var builder = new MigrationBuilder("provider");
        var expected = new InvalidOperationException("failure");
        var actual = Assert.Throws<InvalidOperationException>(() => new Schema(builder).Table("widgets", table =>
        {
            table.DropColumn("old");

            throw expected;
        }));
        Assert.Same(expected, actual);
        Assert.IsType<DropColumnOperation>(Assert.Single(builder.Operations));
    }

    [Fact]
    public void Table_NativeBuilderThrows_PropagatesException()
    {
        var builder = new FailingMigrationBuilder();
        var actual = Assert.Throws<NotSupportedException>(() => new Schema(builder).Table("widgets", table => table.DropColumn("old")));
        Assert.Same(builder.Failure, actual);
        Assert.Empty(builder.Operations);
    }

    private sealed class FailingMigrationBuilder() : MigrationBuilder("provider")
    {
        public NotSupportedException Failure { get; } = new("unsupported");

        public override OperationBuilder<DropColumnOperation> DropColumn(string name, string table, string? schema = null)
            => throw Failure;
    }
}