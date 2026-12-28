using System.Text;
using Servera.Core.Host;

namespace Servera.Core.Tests;

/// <summary>The commands as <c>joinCommand</c> and <c>joinCommandByCode</c> in servera's internal/server write them.</summary>
public class HostJoinTests
{
    private const string Url = "curl -fsSL https://servera.example.com/install.sh -o install.sh && sudo bash install.sh --join https://servera.example.com --node-token srvnode_abc-DEF_123 --version v0.1.0-rc.58";

    private static string Code(string endpoint, string version = "1") => "curl -fsSL https://get.servera.build | sudo SERVERA_VERSION=v0.1.0-rc.58 bash -s -- --join-code "
        + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{version} KEY+/= 3 {endpoint} 1 HOME+/= 203.0.113.9:51820 srvnode_abc-DEF_123")).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [Fact]
    public void ACommandForAComputerIsTaken()
    {
        Assert.Null(HostJoin.Refusal(Url + " --no-public-address"));
        Assert.Null(HostJoin.Refusal(Url + " --registry ghcr.example/a/servera --no-public-address"));
        Assert.Null(HostJoin.Refusal(Code("-")));
        Assert.Null(HostJoin.Refusal(Code("203.0.113.5:51820", version: "2"))); // the installer says what is wrong with it
    }

    /// <summary>It would ask for ports 80 and 443, and the others would call a PC behind a router.</summary>
    [Fact]
    public void OneForAPublicServerIsNot()
    {
        Assert.Equal(HostJoin.ForAPublicServer, HostJoin.Refusal(Url));
        Assert.Equal(HostJoin.ForAPublicServer, HostJoin.Refusal(Code("203.0.113.5:51820")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("srvnode_abc")]
    [InlineData("curl -fsSL https://get.servera.build | sudo bash")]
    [InlineData("curl https://a.example/install.sh -o install.sh && sudo bash install.sh --no-public-address --join")]
    [InlineData("curl https://a.example/install.sh -o install.sh && sudo bash install.sh --join a.example --no-public-address")]
    [InlineData("curl https://a.example/install.sh -o install.sh && sudo bash install.sh --join https://a.example --no-public-address\nSETUP")]
    [InlineData("curl -fsSL https://get.servera.build | sudo bash -s -- --join-code not*base64")]
    [InlineData("curl -fsSL https://get.servera.build | sudo bash -s -- --join-code YWJj")]
    public void AnythingElseIsNoCommand(string text) => Assert.Equal(HostJoin.NotTheCommand, HostJoin.Refusal(text));

    [Fact]
    public void ItSaysWhereTheInstallationIs()
    {
        Assert.Equal("https://servera.example.com", HostJoin.Address(Url));
        Assert.Equal("http://192.168.1.20:8080", HostJoin.Address("curl x | bash --join http://192.168.1.20:8080/ --no-public-address"));
        Assert.Null(HostJoin.Address(Code("-")));
    }

    [Fact]
    public void ALineOfTheLogHasNoSecret()
    {
        Assert.Equal("bash install.sh --node-token srvnode_… --version v1", HostJoin.Clean("bash install.sh --node-token srvnode_abc-DEF_123 --version v1"));
        Assert.DoesNotContain(Code("-").Split(' ')[^1], HostJoin.Clean("ran: " + Code("-")), StringComparison.Ordinal);
        Assert.Equal("Joining servera.example.com", HostJoin.Clean("Joining servera.example.com"));
    }
}
