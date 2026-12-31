using LaraSharp.Database.Models;

namespace LaraSharp.ExamplePackage.Models;

public sealed class PackageNote : Model
{
    public long Id { get; set; }
    public string Text { get; set; } = "";
}
