---
name: automaui-type-system
description: "Work with AutoMAUI's canonical type descriptors, identifiers, compatibility rules, structured types, serialization, and type diagnostics without creating parallel type systems."
---

# AutoMAUI type system

- Read the existing AutoCore/AutoSerialization type implementation and Issue #10 contracts before designing a change.
- Reuse `AutomationTypeDescriptor`, kind/identifier/compatibility APIs, `TypeCompatibilityResult`, registry/serializer, structured type descriptors, schema-evolution evaluation, and existing TYP diagnostics where applicable; verify actual names and namespaces in source.
- Keep automation identity separate from CLR identity, assembly identity, and NuGet package identity. Never serialize assembly-qualified CLR names as canonical automation type IDs.
- Validate assignment compatibility, nullability, collections, structured types, unknown types, and conversions through established APIs.
- Do not load plugin implementation assemblies just to inspect type metadata. Respect #17 public contracts and #8/#13 boundaries.
- Add tests for serialization, compatibility, invalid/unknown types, and regression behavior; preserve stable format compatibility.
- Never commit or push.
