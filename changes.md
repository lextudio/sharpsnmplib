# Release Notes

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
