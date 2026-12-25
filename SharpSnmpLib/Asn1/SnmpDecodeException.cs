namespace Lextm.SharpSnmpLib
{
    /// <summary>
    /// The exception that is thrown when received data is not a valid SNMP message or value.
    /// </summary>
    public class SnmpDecodeException : SnmpException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SnmpDecodeException"/> class.
        /// </summary>
        /// <param name="message">The message that describes the error.</param>
        public SnmpDecodeException(string? message) : base(message ?? string.Empty)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SnmpDecodeException"/> class.
        /// </summary>
        /// <param name="message">The message that describes the error.</param>
        /// <param name="innerException">The error that caused this exception.</param>
        public SnmpDecodeException(string? message, Exception innerException) : base(message ?? string.Empty, innerException)
        {
        }
    }
}
