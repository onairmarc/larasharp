using LaraSharp.Database.Models;
using Xunit;

namespace LaraSharp.Tests.Database;

public class MigrationMetadataTests
{
    [Fact]
    public void ModelKeyType_Values_ArePreserved()
        => Assert.Equal(["Integer", "Guid"], Enum.GetNames<ModelKeyType>());
}