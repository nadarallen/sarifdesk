using System.Reflection;
using Xunit;

namespace SarifDesk.Core.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_Loads_HasExpectedName()
    {
        var assembly = Assembly.Load("SarifDesk.Core");

        Assert.Equal("SarifDesk.Core", assembly.GetName().Name);
    }
}
