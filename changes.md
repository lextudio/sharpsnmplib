# Release Notes

## 13.0.0 - Released on 2026-12-25

**NuGet Package**

[![NuGet Version](https://img.shields.io/nuget/v/Lextm.SharpSnmpLib)
](https://www.nuget.org/packages/Lextm.SharpSnmpLib/13.0.0)

**Supported Platforms**

* .NET 10 and above. .NET Framework applications should stay on 12.5.x.

**Changes Since 12.5**

* New implementation based on `System.Formats.Asn1` and `Span<byte>`, with support for Native AOT and trimming.
* Added SNMP over TCP, and `Messenger` overloads that take a transport.
* Most v12 code compiles without changes, but must be recompiled. Read [the list of breaking changes](https://github.com/lextudio/sharpsnmplib/blob/master/incompatibility.md) before you upgrade.

**Changes Since 13.0.0-beta.4**

This release has security fixes. All users of the 13.0.0 betas should upgrade.

* Responses must match the source, community name, user, security level and engine of their request. Set `AcceptAnySource` of `BasicUdpTransport` for devices that answer from another address or port.
* SNMPv3 traps and informs that fail verification are reported through `Parameters.IsInvalid`. Messages without authentication are not, so check `Header.SecurityLevel` too.
* Added `UserRegistry.CheckTimeWindow` to report replayed SNMPv3 traps as invalid. It is off by default.
* `Messenger` throws `ErrorException` when an agent answers with an error, as in v12. Earlier betas returned normally, even if a set operation was refused.
* `BulkWalkV3Async` ends when OIDs do not increase, and a request is sent again only once after a time synchronization.
* Variables with `Opaque`, `UInteger32` and sequence values are decoded as in v12. Earlier betas dropped them or refused the message, which could end a walk early.
* Integers with extra or missing leading zeros are accepted, as in v12. Malformed and unsupported values are reported instead of dropped.
* `SnmpDecodeException` derives from `SnmpException`, so handlers written for v12 work.
* Restored the v12 `ToString` output of data types, variables and parsed messages, and the comparison of `IP` and `Opaque` by content.
* Fixed DES privacy with SHA authentication (#707), and privacy providers that are shared between threads.
* Fixed SNMP over TCP and the address and time types of v1 traps. Both do not interoperate with earlier 13.0.0 betas.
* Fixed socket leaks in discovery and the `Discoverer` overloads that take a cancellation token.

## 13.0.0-beta.4 - Released on 2026-12-06

**NuGet Package**

[![NuGet Version](https://img.shields.io/nuget/vpre/Lextm.SharpSnmpLib)
](https://www.nuget.org/packages/Lextm.SharpSnmpLib/13.0.0-beta.4)

**Supported Platforms**

* .NET 8 and above.

**Changes Since 13.0.0-beta.3**

* Moved the types back to the `Lextm.SharpSnmpLib` namespace and restored more of the v12 API.
* Fixed 3DES and AES-256 privacy with MD5 authentication (#705). Both ends must be upgraded: these combinations no longer interoperate with 12.5.8, 13.0.0-beta.3 or earlier.
* Fixed compatibility members that threw, hung or ignored cancellation.
* Restored the v12 exception hierarchy and `ToString` output.
* Added AOT support. Breaking changes from v12 are listed in `incompatibility.md`.

## 13.0.0-beta.3 - Released on 2026-03-20

**NuGet Package**

[![NuGet Version](https://img.shields.io/nuget/vpre/Lextm.SharpSnmpLib)
](https://www.nuget.org/packages/Lextm.SharpSnmpLib/13.0.0-beta.3)

**Supported Platforms**

* .NET 8 and above.

**Changes Since 13.0.0-beta.2**

* Added back a few missing methods.

## 13.0.0-beta.2 - Released on 2026-02-28

**NuGet Package**

[![NuGet Version](https://img.shields.io/nuget/vpre/Lextm.SharpSnmpLib)
](https://www.nuget.org/packages/Lextm.SharpSnmpLib/13.0.0-beta.2)

**Supported Platforms**

* .NET 8 and above.

**Changes Since 13.0.0-beta.1**

* TCP support for SNMP over TCP (RFC 3430) via `BasicTcpTransport` with full Messenger integration.
* New `ITransportListener` interface and `SnmpDatagram` struct for improved UDP handling.
* `OctetString` now supports customizable encoding options with updated related components.
* Context name support for SNMP discovery operations (#690).
* Enhanced error handling with `Integer32` to `ErrorCode` conversion methods (#187).
* Improved `WalkAsync` method error handling (#697).

## 13.0.0-beta.1 - Released on 2026-02-26

**NuGet Package**

[![NuGet Version](https://img.shields.io/nuget/vpre/Lextm.SharpSnmpLib)
](https://www.nuget.org/packages/Lextm.SharpSnmpLib/13.0.0-beta.1)

**Supported Platforms**

* .NET 8 and above.

**Changes Since 12.5.7**

* A partial compatibility layer is added for security providers and message APIs.
* New `MessageFactory.ParseMessages()` `throwOnV3SecurityError` parameter for flexible V3 message parsing.
* NuGet package now includes build/buildTransitive targets with common `Using` aliases.

**Breaking Changes**

* .NET Framework 4.7.1 support removed.
* Rebuilt on DotNetSnmp/System.Formats.Asn1 with reorganized types and namespaces.
