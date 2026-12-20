using RustPlusApi.Fcm.Data;
using RustPlusApi.Fcm.Registration;
using RustPlusDesk.Services;

namespace RustPlusDesktop.Tests;

[TestClass]
public class NativeFcmCredentialsTests
{
    [TestMethod]
    public void ReadsActualRegistrationSerializerOutput()
    {
        var original = new Credentials { Gcm = new Gcm { AndroidId = 123, SecurityToken = 456 } };
        var config = "{\"fcm_credentials\":" + CredentialsStore.Serialize(original) + "}";
        Assert.IsTrue(NativeFcmListener.TryParseCredentials(config, out var credentials));
        Assert.AreEqual(123UL, credentials!.Gcm.AndroidId);
        Assert.AreEqual(456UL, credentials.Gcm.SecurityToken);
    }

    [TestMethod]
    public void ReadsLegacyCamelCaseAndStringValues()
    {
        const string config = "{\"fcm_credentials\":{\"gcm\":{\"androidId\":\"123\",\"securityToken\":\"456\"}}}";
        Assert.IsTrue(NativeFcmListener.TryParseCredentials(config, out var credentials));
        Assert.AreEqual(123UL, credentials!.Gcm.AndroidId);
        Assert.AreEqual(456UL, credentials.Gcm.SecurityToken);
    }

    [DataTestMethod]
    [DataRow("{}")]
    [DataRow("{\"fcm_credentials\":null}")]
    [DataRow("{\"fcm_credentials\":{\"Gcm\":{\"AndroidId\":0,\"SecurityToken\":456}}}")]
    [DataRow("not json")]
    public void RejectsInvalidConfig(string config)
    {
        Assert.IsFalse(NativeFcmListener.TryParseCredentials(config, out var credentials));
        Assert.IsNull(credentials);
    }
}
