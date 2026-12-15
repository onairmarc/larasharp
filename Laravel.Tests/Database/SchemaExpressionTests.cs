using Laravel.Database.Schemas;
using Xunit;

namespace Laravel.Tests.Database;

public class SchemaExpressionTests
{
    [Theory]
    [InlineData("add")]
    [InlineData("subtract")]
    [InlineData("multiply")]
    [InlineData("divide")]
    [InlineData("concat")]
    public void Binary_CompatibleOperands_CreatesExpression(string operation)
    {
        var text = operation == "concat";
        var left = text ? SchemaExpression.TextColumn("name") : SchemaExpression.NumberColumn("amount");
        var right = text ? SchemaExpression.Text("'s") : SchemaExpression.Number(long.MinValue);

        var result = Apply(operation, left, right);

        Assert.NotNull(Apply(operation, result, right));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("subtract")]
    [InlineData("multiply")]
    [InlineData("divide")]
    [InlineData("concat")]
    public void Binary_IncompatibleOperands_Throws(string operation)
    {
        var number = SchemaExpression.Number(1);
        var text = SchemaExpression.Text("x");

        Assert.Throws<ArgumentException>(() => Apply(operation, number, text));
        Assert.Throws<ArgumentException>(() => Apply(operation, text, number));
        Assert.Throws<ArgumentException>(() => Apply(operation, operation == "concat" ? number : text, operation == "concat" ? number : text));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("subtract")]
    [InlineData("multiply")]
    [InlineData("divide")]
    [InlineData("concat")]
    public void Binary_NullOperand_Throws(string operation)
    {
        var operand = SchemaExpression.Number(1);

        Assert.Equal("left", Assert.Throws<ArgumentNullException>(() => Apply(operation, null!, operand)).ParamName);
        Assert.Equal("right", Assert.Throws<ArgumentNullException>(() => Apply(operation, operand, null!)).ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a\0b")]
    public void Column_InvalidName_Throws(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => SchemaExpression.NumberColumn(name!));
        Assert.ThrowsAny<ArgumentException>(() => SchemaExpression.TextColumn(name!));
    }

    [Fact]
    public void Text_NullOrNul_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SchemaExpression.Text(null!));
        Assert.Throws<ArgumentException>(() => SchemaExpression.Text("a\0b"));
    }

    [Fact]
    public void Text_EmptyValue_IsAccepted()
    {
        Assert.NotNull(SchemaExpression.Text(""));
    }

    private static SchemaExpression Apply(string operation, SchemaExpression left, SchemaExpression right) => operation switch
    {
        "add" => SchemaExpression.Add(left, right),
        "subtract" => SchemaExpression.Subtract(left, right),
        "multiply" => SchemaExpression.Multiply(left, right),
        "divide" => SchemaExpression.Divide(left, right),
        "concat" => SchemaExpression.Concat(left, right),
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };
}
