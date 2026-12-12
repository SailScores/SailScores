using SailScores.Web.Services;
using System;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class DatabaseLocationTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("localhost,1433")]
    [InlineData("tcp:localhost,1433")]
    [InlineData(@"localhost\SQLEXPRESS")]
    [InlineData("127.0.0.1")]
    [InlineData(".")]
    [InlineData(@".\SQLEXPRESS")]
    [InlineData("(local)")]
    [InlineData(@"(localdb)\MSSQLLocalDB")]
    [InlineData("host.docker.internal,1433")]
    public void IsLocalServer_LocalDataSource_ReturnsTrue(string dataSource)
    {
        Assert.True(DatabaseLocation.IsLocalServer(dataSource));
    }

    [Theory]
    [InlineData("tcp:sailscores.database.windows.net,1433")]
    [InlineData("sailscores.database.windows.net")]
    [InlineData("10.0.0.5")]
    [InlineData("localhost.example.com")]
    [InlineData("")]
    [InlineData(null)]
    public void IsLocalServer_RemoteOrMissingDataSource_ReturnsFalse(string dataSource)
    {
        Assert.False(DatabaseLocation.IsLocalServer(dataSource));
    }

    [Fact]
    public void IsLocalServer_MachineName_ReturnsTrue()
    {
        Assert.True(DatabaseLocation.IsLocalServer(Environment.MachineName));
    }

    [Fact]
    public void FromConnectionString_LocalConnection_ReturnsServerAndDatabaseWithoutPassword()
    {
        var location = DatabaseLocation.FromConnectionString(
            "Server=localhost;Database=sailscores;User Id=sa;password=Secret1;TrustServerCertificate=True;");

        Assert.Equal("localhost", location.Server);
        Assert.Equal("sailscores", location.Database);
        Assert.True(location.IsLocal);
        Assert.Equal("[LOCAL] ", location.TitlePrefix);
        Assert.DoesNotContain("Secret1", location.ToString());
    }

    [Fact]
    public void FromConnectionString_RemoteConnection_IsNotLocal()
    {
        var location = DatabaseLocation.FromConnectionString(
            "Server=tcp:sailscores.database.windows.net,1433;Initial Catalog=prod;");

        Assert.False(location.IsLocal);
        Assert.Equal("prod", location.Database);
        Assert.Equal("[DEV→REMOTE] ", location.TitlePrefix);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("this is not a connection string")]
    public void FromConnectionString_MissingOrInvalid_IsNotLocal(string connectionString)
    {
        Assert.False(DatabaseLocation.FromConnectionString(connectionString).IsLocal);
    }
}
