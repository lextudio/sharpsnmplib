using System.Net;

namespace Lextm.SharpSnmpLib.Messaging;

/// <summary>
/// Exception raised when an SNMP operation times out.
/// </summary>
public sealed class TimeoutException : OperationException
{
    /// <summary>
    /// Initializes a new instance of <see cref="TimeoutException"/>.
    /// </summary>
    public TimeoutException()
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="TimeoutException"/>.
    /// </summary>
    public TimeoutException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="TimeoutException"/>.
    /// </summary>
    public TimeoutException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>
    /// Gets or sets timeout in milliseconds.
    /// </summary>
    public int Timeout { get; set; }

    /// <summary>
    /// Creates a timeout exception populated with target and timeout values.
    /// </summary>
    public static TimeoutException Create(IPAddress agent, int timeout)
    {
        ArgumentNullException.ThrowIfNull(agent);

        return new TimeoutException($"Request timed out after {timeout}-ms.")
        {
            Agent = agent,
            Timeout = timeout
        };
    }

    /// <inheritdoc/>
    public override string ToString() => $"TimeoutException: timeout: {Timeout}";
}
