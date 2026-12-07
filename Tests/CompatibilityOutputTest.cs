using System.Net;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Xunit;

namespace Lextm.SharpSnmpLib.Tests;

public class CompatibilityOutputTest
{
    private static List<Variable> Variables => new() { new Variable(new ObjectIdentifier("1.3.6.1.2.1.1.1.0")) };

    [Fact]
    public void MessageAndPduTextMatchesVersion12()
    {
        var request = new GetRequestMessage(12342221, VersionCode.V2, new OctetString("public"), Variables);

        Assert.Equal(
            "GET request message: version: V2; public; GET request PDU: seq: 12342221; status: 0; index: 0; variable count: 1",
            request.ToString());
        Assert.Equal(
            "GET request PDU: seq: 12342221; status: 0; index: 0; variable count: 1",
            request.Pdu().ToString());
    }

    [Fact]
    public void TrapTextCountsOnlyCallerVariablesAfterEncoding()
    {
        var trap = new TrapV2Message(1, VersionCode.V2, new OctetString("public"), new ObjectIdentifier("1.3.6.1.6.3.1.1.5.1"), 3, Variables);
        var parsed = MessageFactory.ParseMessages(trap.ToBytes(), new Security.UserRegistry())[0];

        const string expected = "SNMPv2 trap: time stamp: 3; community: public; enterprise: 1.3.6.1.6.3.1.1.5.1; varbind count: 1";
        Assert.Equal(expected, trap.ToString());
        Assert.Equal(expected, parsed.ToString());
        Assert.EndsWith("variable count: 1", parsed.Pdu().ToString());
    }

    [Fact]
    public void ErrorAndTimeoutExceptionsAreOperationExceptions()
    {
        var response = new ResponseMessage(1, VersionCode.V2, new OctetString("public"), ErrorCode.NoSuchName, 1, Variables);
        var error = ErrorException.Create("error in response", IPAddress.Loopback, response);
        var timeout = Messaging.TimeoutException.Create(IPAddress.Loopback, 100);

        Assert.IsAssignableFrom<OperationException>(error);
        Assert.IsAssignableFrom<OperationException>(timeout);
        Assert.Equal(IPAddress.Loopback, error.Address);
        Assert.Equal("error in response", error.Message);
        Assert.Equal("error in response. NoSuchName. Index: 1. Errored Object ID: 1.3.6.1.2.1.1.1.0", error.ToString());
        Assert.Equal("TimeoutException: timeout: 100", timeout.ToString());
        Assert.Equal("failed. Agent: 127.0.0.1", OperationException.Create("failed", IPAddress.Loopback).ToString());
    }
}
