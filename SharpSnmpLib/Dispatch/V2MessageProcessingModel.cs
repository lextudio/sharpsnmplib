using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;

namespace Lextm.SharpSnmpLib.Messaging
{
    /// <summary>
    /// The message processing model for SNMPv2c.
    /// </summary>
    public class V2MessageProcessingModel : IMessageProcessingModel
    {
        /// <inheritdoc/>
        public bool IsProtocolVersionSupported(VersionCode version)
        {
            return version == VersionCode.V1;
        }

        /// <inheritdoc/>
        public bool TryPrepareDataElements(
            in ReadOnlyMemory<byte> incomingMessage,
            in ISnmpTarget target,
            out string securityName,
            out Levels securityLevel,
            out SecurityModel securityModel,
            [NotNullWhen(true)] out ISnmpMessage? message,
            out int sendPduHandle,
            out MessageProcessingResult result)
        {
            result = MessageProcessingResult.Success;
            sendPduHandle = -1;
            securityLevel = 0;
            securityModel = 0;
            securityName = string.Empty;
            message = null;

            try
            {
                message = SnmpDecoder.Decode(incomingMessage, SnmpV2Message.ReadFrom);
                sendPduHandle = message.Scope!.RequestId;
                securityName = ((SnmpV2Message)message).Community;
                securityModel = (SecurityModel)(int)message.ProtocolVersion;
                if (((SnmpV2Message)message).Community != target.SecurityName)
                {
                    result = MessageProcessingResult.AuthenticationError;
                    return false;
                }

                return true;
            }
            catch (SnmpDecodeException)
            {
                result = MessageProcessingResult.BadEncoding;
                return false;
            }
            catch
            {
                result = MessageProcessingResult.InternalError;
                return false;
            }
        }

        /// <inheritdoc/>
        public bool TryPrepareOutgoingMessage(
            in ISnmpTarget target,
            in IScope scope,
            in ReadOnlyMemory<byte> secEngineId,
            out int sendPduHandle,
            [NotNullWhen(true)] out ISnmpMessage? outgoingMessage,
            out MessageProcessingResult result,
            Memory<byte> digestBuffer,
            bool expectResponse = true)
        {
            result = MessageProcessingResult.Success;
            sendPduHandle = -1;
            outgoingMessage = null;

            ArgumentNullException.ThrowIfNull(scope);

            if (target.ProtocolVersion != VersionCode.V2)
            {
                result = MessageProcessingResult.UnsupportedSecurityModel;
                return false;
            }

            if (scope is Scope)
            {
                throw new ArgumentException(
                    $"{nameof(scope)} of type ScopedPdu is NOT supported by V2MessageProcessingModel");
            }

            var pdu = (Pdu)scope;
            if (pdu.RequestId <= 0)
            {
                pdu.RequestId = Random.Shared.Next();
            }

            outgoingMessage = new SnmpV2Message
            {
                Community = target.SecurityName,
                Scope = pdu
            };

            sendPduHandle = pdu.RequestId;
            return true;
        }
    }
}
