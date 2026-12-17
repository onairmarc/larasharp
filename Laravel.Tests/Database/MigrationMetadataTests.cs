using Laravel.Database.Models;
using Xunit;

namespace Laravel.Tests.Database;

public class MigrationMetadataTests
{
    [Fact]
    public void ModelKeyType_Values_ArePreserved()
    {
        Assert.Equal(["Integer", "Guid"], Enum.GetNames<ModelKeyType>());
    }
}
