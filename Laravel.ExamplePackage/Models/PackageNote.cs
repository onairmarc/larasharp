using Laravel.Database.Models;

namespace Laravel.ExamplePackage.Models;

public sealed class PackageNote : Model
{
    public long Id { get; set; }
    public string Text { get; set; } = "";
}
