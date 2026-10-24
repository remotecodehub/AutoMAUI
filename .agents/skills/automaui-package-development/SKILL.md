---
name: automaui-package-development
description: "Develop AutoMAUI NuGet service-package contracts, validation, templates, and samples while preserving the public SDK boundary and keeping discovery/runtime work out of scope."
---

# AutoMAUI package development

- Read issues #7 and #17, `AutoPackages.Abstractions`, existing package validation, template/sample, and packaging CI before changing package behavior.
- Reuse public service markers, metadata, descriptors, and contract-version conventions. Do not introduce a competing base class or marker.
- Keep package identity/version, service-contract version, target framework, and automation format version distinct.
- Package inspection/validation must remain declarative and must not execute or load arbitrary plugin code.
- Keep feed discovery/restore/cache/loading in #8 and invocation/scheduling in #13 unless explicitly assigned.
- Test valid SDK-authored packages, ordinary NuGet libraries, malformed/incompatible metadata, dependency isolation, template consumer restore/build/pack, and package contents as relevant.
- Preserve existing test/report/CI conventions. Never commit or push.
