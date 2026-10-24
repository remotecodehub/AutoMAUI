---
name: automaui-dotnet10-architecture
description: "Apply AutoMAUI's .NET 10, solution, project-boundary, nullability, asynchronous, and public-contract conventions when designing or changing code."
---

# AutoMAUI .NET 10 architecture

- Preserve .NET 10 and `.slnx`; inspect target frameworks and existing project references first.
- Respect ownership: AutoCore shared domain/contracts; AutoSerialization format, manifest, graph, types, and serialization; AutoPackages and AutoPackages.Abstractions service-package contracts; AutoSharp CLI/runtime; AutoMAUI authoring/UI/orchestration.
- Keep dependencies acyclic and provider-neutral domain/contracts free of UI, MAUI, CI-provider, and concrete plugin dependencies.
- Reuse canonical graph, expression, type, compatibility, serializer, registry, and diagnostics APIs. Automation type IDs are not CLR assembly-qualified names.
- Follow nullable annotations, cancellation propagation, async correctness, disposal, deterministic behavior, and existing coding style in `guidelines/`.
- Public APIs and serialized contracts need compatibility tests and documentation. Do not introduce a second representation or change wire format without an explicit requirement.
- Avoid scope creep into secrets, service discovery, execution context, runtime, or reporting when those belong to another issue.
- Never commit or push.
