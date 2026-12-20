using System.Reflection;
using RustPlusDesk.Services;

namespace RustPlusDesktop.Tests;

[TestClass]
public class RustPlusWebViewMessageTests
{
    private static Type WindowType => typeof(RustCompanionAuthService).Assembly
        .GetType("RustPlusDesk.Services.RustPlusLoginWebViewWindow", throwOnError: true)!;

    [TestMethod]
    public void TokenShape_ReportsOnlyAggregateInformation()
    {
        var method = WindowType.GetMethod("DescribeTokenShape", BindingFlags.NonPublic | BindingFlags.Static)!;
        const string secret = "  {private.token.value}";
        var description = (string)method.Invoke(null, new object[] { secret })!;

        StringAssert.Contains(description, "length=23");
        StringAssert.Contains(description, "dots=2");
        StringAssert.Contains(description, "startsWithBrace=True");
        Assert.IsFalse(description.Contains("private"));
        Assert.IsFalse(description.Contains(secret));
    }

    [TestMethod]
    public void BridgeParser_RejectsObjectInTokenField()
    {
        var method = WindowType.GetMethod("TryParseAuthMessage", BindingFlags.NonPublic | BindingFlags.Static)!;
        object?[] arguments = { "{\"SteamId\":\"76561198000000000\",\"Token\":{\"error\":\"failed\"}}", null };
        Assert.IsFalse((bool)method.Invoke(null, arguments)!);
        Assert.IsNull(arguments[1]);
    }
}
