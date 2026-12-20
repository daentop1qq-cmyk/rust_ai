using RustPlusDesk;

namespace RustPlusDesktop.Tests;

[TestClass]
public class MiniMapVisibilityPolicyTests
{
    [DataTestMethod]
    [DataRow(null, true)]
    [DataRow("", true)]
    [DataRow("   ", true)]
    [DataRow("F8", false)]
    [DataRow("Ctrl+M", false)]
    public void AlwaysOnTopOnlyWhenPeekHotkeyIsNotConfigured(string? hotkey, bool expected)
    {
        Assert.AreEqual(expected, MiniMapWindow.ShouldKeepMiniMapOnTop(hotkey));
    }
}
