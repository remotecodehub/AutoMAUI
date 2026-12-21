# Client Stage 05 Manifest Discovery

## Public manifest discovery

`IPublicManifestService` reads the canonical read-only URL `https://manifest.automaui.tech/automaui.manifest.json`. It checks root format/schema/version, built-in package identity, component identifiers and versions, and the `manifestValidation` format/schema. The service bounds the response to 1 MiB, uses a 10-second typed HTTP client timeout, retains one in-memory snapshot for 15 minutes, and exposes explicit refresh. It is not called during application startup. Network, timeout, HTTP, malformed JSON, oversized payload, and unsupported contract cases return safe diagnostics; failed refreshes can retain the last successful snapshot.

The manifest page compares the running MAUI or Web client version and the Server version returned by the authoring catalog with published component versions and `server-api.compatibility.compatibleClientRange`. The public document is never modified or uploaded by the Client.

## Custom manifest validation and Server contracts

The client validator evaluates the embedded JSON Schema keywords used by the published `customActionManifestSchema`: local `$ref`, type, required fields, const/enum, properties, unknown-field rejection, item uniqueness/counts, string length/pattern/URI, and numeric bounds/multiples. Regex evaluation is non-backtracking and bounded to 100 ms. It reads the schema version, supported versions, and payload limit from `manifestValidation`; diagnostics carry stable codes and JSON paths. The typed `POST /api/v1/manifests/validate` operation remains available for authoritative Server validation.

`IManifestsApiClient` consumes authenticated `GET /api/v1/manifests`, `GET /api/v1/manifests/{manifestId}`, and `GET /api/v1/manifests/{manifestId}/availability`. Server response extensions now include full action parameter constraints, outputs, capabilities, package identity/runtime/platform/integrity/approval data, dependencies, compatibility, and deprecation metadata. Server catalog additions expose Server version, category, exact manifest version, and detailed input constraints for authoring.

## Typed workflow parameter authoring

The Elsa authoring catalog remains authoritative for stable activity IDs and the workflow parameter contract. The editor displays only declared inputs and renders parameter names as fixed identifiers. It applies defaults and uses allowed-value selectors, boolean checkboxes, numeric inputs with declared bounds, and JSON editors for arrays/objects. Local validation checks required values, known keys, duplicates, types, allowed values, ranges, formats, prefixes/suffixes, and bounded safe patterns. Action changes replace the prior parameter set. Custom actions automatically retain their exact `manifestId` and `manifestVersion` in the existing workflow parameter dictionary. Workflow values remain strings as required by `WorkflowStepDto` and the Server/Elsa contract; Server validation remains authoritative.

## Package management foundation and limits

Core models NuGet and compatible CLI/tool metadata, dependencies, capabilities, compatibility, integrity, user approval requirements, and package states. Host evaluation distinguishes Server registration, local installation evidence, host compatibility, and authorized executability. The manifest page displays Server availability separately from current-client availability. WebAssembly is never treated as a native CLI execution host. No manifest or package metadata enables arbitrary assembly loading or process execution.

The current hosts have no approved client package installer or inventory adapter. `IClientPackageDiscovery` therefore returns no installed-package evidence by default, and the page explains that registration is not installation. Install, update, disable, and removal operations are not offered until safe platform adapters and their explicit confirmation flows exist. Consequently package lifecycle behavior remains partial and Client Stage 05 is not marked complete.

## Validation evidence

- Offline Client tests cover manifest parsing/cache/refresh/errors, schema validation, version compatibility, package host compatibility/update state, parameter defaults/types/ranges/patterns/allowed values, unknown and duplicate keys, and action switching.
- Server integration tests assert the extended authoring and registry responses retain parameter constraints, compatibility, dependencies, and package metadata.
- Full Client test suite: 137 passed, 0 failed.
- Full Server test suite: 254 passed, 5 opt-in inference tests skipped, 0 failed.
- Core, Shared, Web, CLI, Windows MAUI, and Android MAUI builds completed with 0 warnings and 0 errors.
- Live public manifest access was not required by ordinary tests; test HTTP responses use fakes.
