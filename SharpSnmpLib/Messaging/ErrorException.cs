using System.Net;
using Lextm.SharpSnmpLib;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Represents the ErrorException type.
/// </summary>
public sealed class ErrorException : OperationException
{
    /// <summary>
    /// Initializes a new instance of <see cref="ErrorException"/>.
    /// </summary>
    public ErrorException()
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ErrorException"/>.
    /// </summary>
    public ErrorException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ErrorException"/>.
    /// </summary>
    public ErrorException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>
    /// Gets address (alias for <see cref="OperationException.Agent"/>).
    /// </summary>
    public IPAddress? Address
    {
        get => Agent;
        set => Agent = value;
    }

    /// <summary>
    /// Gets response.
    /// </summary>
    public ISnmpMessage? Response { get; private set; }

    /// <summary>
    /// Gets body (legacy alias for Response).
    /// </summary>
    public ISnmpMessage? Body => Response;

    /// <summary>
    /// Gets details.
    /// </summary>
    protected override string Details
    {
        get
        {
            var pdu = Response?.Scope?.Pdu;
            if (pdu == null)
            {
                return base.Details;
            }

            var index = pdu.ErrorIndex.ToInt32();
            var id = index > 0 ? pdu.VariableBindings?.Skip(index - 1).Select(v => v.Id.ToString()).FirstOrDefault() : null;
            return $"{Message}. {(ErrorCode)pdu.ErrorStatus.ToInt32()}. Index: {index}. Errored Object ID: {id}";
        }
    }

    /// <summary>
    /// Creates an <see cref="ErrorException"/> for a failed SNMP response.
    /// </summary>
    public static ErrorException Create(string message, IPAddress address, ISnmpMessage response)
    {
        return new ErrorException(message) { Agent = address, Response = response };
    }
}
