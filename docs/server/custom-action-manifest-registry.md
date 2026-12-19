# AutoMAUI Server — Custom Action Manifest Registry (Stage 08)

This document describes the persistent, version-aware custom action manifest registry introduced in Server Stage 08, its validation pipeline against the canonical public manifest (`https://manifest.automaui.tech/automaui.manifest.json`), its security boundaries, and the responsibilities deferred to Client Stage 05 and future execution adapter stages.

## 1. Architectural Boundaries

The registry strictly preserves the five-project AutoMAUI Server architecture:

- **`AutoMAUI.Server.Domain/Manifests/`**: Framework-free aggregate (`CustomActionManifestRegistration`), immutable version snapshots (`RegisteredManifestVersion`), strict SemVer 2.0.0 (`SemanticVersion`), lifecycle status (`Active`, `Deactivated`, `Removed`), and audit metadata (`ManifestAuditEntry`).
- **`AutoMAUI.Server.Application/Manifests/`**: Use cases (`IManifestRegistryService`, `ManifestRegistryService`), commands/queries/contracts, workflow validation contract (`IManifestActionWorkflowValidator`), and ports (`IManifestRegistryRepository`, `IManifestSchemaProvider`, `ICustomManifestValidator`, `IManifestOwnerContext`, `ICustomActionExecutionPolicy`).
- **`AutoMAUI.Server.Infrastructure/Manifests/` & `Persistence/`**:
  - `CachingManifestSchemaProvider`: Loads and caches validated snapshots of `manifestValidation` from the canonical public manifest (with optional HTTPS fetch, bounded timeout/size, structural verification, and bundled canonical fallback `manifest/automaui.manifest.json` so offline builds/tests never require internet access).
  - `Draft202012SchemaEvaluator`: Evaluates submitted JSON directly against the loaded `customActionManifestSchema` (JSON Schema Draft 2020-12) without maintaining a divergent copy.
  - `SafeRegexValidator`: Enforces `manifestValidation.regexSafety` (max pattern length 256, prohibits lookahead/lookbehind/backreferences/atomic groups/recursive patterns/nested quantifiers, requires `RegexOptions.NonBacktracking`, and bounds match execution to 100 ms).
  - `PublicContractManifestValidator`: Enforces pre-parse payload byte limits (`MaxSubmittedManifestBytes = 65536`), strict JSON depth (`MaxDepth = 32`), explicit `schemaVersion` matching, Draft 2020-12 schema validation, and cross-field semantic/compatibility/package-distribution rules.
  - `EfManifestRegistryRepository` & SQLite migration `20261219030000_AddCustomActionManifestRegistry`: Transactional persistence of registrations, immutable versions (preserving `RawManifestJson` verbatim), searchable action index rows, and lifecycle audit logs with optimistic concurrency (`ConcurrencyVersion`).
  - `ManifestActionWorkflowValidator` & `DeclarativeOnlyCustomActionExecutionPolicy`: Integrates registered custom actions into workflow validation and enforces the five-gate execution readiness boundary.
- **`AutoMAUI.Server.Composition`**: Centralizes `ManifestRegistryOptions`, `IManifestRegistryService`, and `AddAutoMauiManifestRegistry()`.
- **`AutoMAUI.Server/Manifests/`**: Exposes `/api/v1/manifests` REST endpoints with Problem Details, OpenAPI metadata, pre-parse body byte capping, and `HttpManifestOwnerContext`.

## 2. Lifecycle and Versioning Semantics

- **Active**: Validated and registered; visible to discovery and eligible for declarative workflow validation.
- **Deactivated**: Preserves all immutable versions and audit history, but rejected by workflow validation and execution. Registering a newer version on a deactivated manifest **does not** implicitly reactivate it.
- **Removed**: Soft-removed from default registry visibility (`GET` and `List` hide removed manifests unless `includeRemoved=true`) while retaining immutable version snapshots and audit history. Removed manifests cannot accept updates or be deactivated.
- **Immutable Versions & Monotonic SemVer 2.0.0**:
  - Every `PUT /api/v1/manifests/{manifestId}` must supply a strict SemVer 2.0.0 version strictly greater (`>`) than `CurrentVersion`.
  - Downgrades and duplicate versions are rejected with `409 Conflict`.
  - Previously registered versions are never overwritten; their original validated `RawManifestJson` remains retrievable.
  - Optimistic concurrency is enforced via `expectedConcurrencyVersion`.

## 3. REST API Contract (`/api/v1/manifests`)

| Method | Endpoint | Purpose | Status Codes |
|---|---|---|---|
| `POST` | `/api/v1/manifests/validate` | Validate raw custom manifest JSON without persisting | `200 OK` |
| `POST` | `/api/v1/manifests` | Validate and register a new manifest | `201 Created`, `400`, `409`, `413` |
| `GET` | `/api/v1/manifests` | Paginated list with `page`, `pageSize`, `status`, `integrationFamily`, `distributionType`, `search`, `includeRemoved` | `200 OK` |
| `GET` | `/api/v1/manifests/{manifestId}` | Retrieve manifest details and latest version | `200 OK`, `404` |
| `GET` | `/api/v1/manifests/{manifestId}/versions` | Retrieve immutable version history | `200 OK`, `404` |
| `GET` | `/api/v1/manifests/{manifestId}/versions/{version}` | Retrieve a specific version including verbatim `rawManifestJson` | `200 OK`, `404` |
| `GET` | `/api/v1/manifests/{manifestId}/availability` | Retrieve registration vs. installation/execution availability metadata | `200 OK`, `404` |
| `PUT` | `/api/v1/manifests/{manifestId}` | Register a new strictly higher immutable version | `200 OK`, `400`, `404`, `409`, `413` |
| `POST` | `/api/v1/manifests/{manifestId}/deactivate` | Deactivate an active manifest | `200 OK`, `404`, `409` |
| `DELETE` | `/api/v1/manifests/{manifestId}` | Soft-remove manifest while preserving versions and audit logs | `200 OK`, `404`, `409` |

### Ownership and Tenant Boundary

`IManifestOwnerContext` isolates manifest identities, queries, and action lookups by normalized `OwnerScope`. Until Stage 11 introduces full authentication/authorization, `HttpManifestOwnerContext` uses the authenticated principal name when present, or a validated `X-AutoMaui-Owner` header, defaulting to `ManifestRegistry:DefaultOwnerScope` (`"default"`). This boundary is explicit and must not be treated as a substitute for Stage 11 authentication in multi-tenant production deployments.

## 4. Schema Loading, Caching, and Offline Resilience

Configured under `ManifestRegistry` in `appsettings.json`:

- `EnableRemoteSchemaFetch` (default `false` in local/test configs): When enabled, fetches `PublicManifestUrl` over HTTPS with `SchemaFetchTimeoutSeconds` and `MaxPublicManifestBytes` limits, verifies root manifest structure (`format == "automaui.root.manifest"`, SemVer `manifestVersion`, Draft 2020-12 `customActionManifestSchema`), and caches it for `SchemaCacheDurationMinutes`.
- **Fallback**: When remote fetch is disabled or the public endpoint is unreachable, `CachingManifestSchemaProvider` falls back to `LocalFallbackManifestPath` (if configured) or the bundled canonical `manifest/automaui.manifest.json` resource.
- **Explicit Version Selection**: If a submitted manifest declares an unsupported `schemaVersion`, validation fails explicitly with `MANIFEST_UNSUPPORTED_SCHEMA_VERSION` instead of silently validating against a different schema.

## 5. Security Guarantees and Execution Boundaries

Every submitted manifest is treated as untrusted input:

- Payload size is bounded before JSON parsing (`MANIFEST_PAYLOAD_TOO_LARGE`).
- JSON nesting depth is bounded (`MaxDepth = 32`), comments and trailing commas are disallowed.
- Registration **never** loads assemblies, invokes processes, downloads artifact URLs, installs packages, or expands Server execution permissions.
- Prohibited capabilities (`arbitrary-code-execution`, `unrestricted-shell`, `unrestricted-filesystem`, `unrestricted-network`, `direct-database-access`) are always rejected.

### Five-Gate Execution Model

AutoMAUI strictly distinguishes:

1. A manifest submitted by a publisher.
2. A manifest validated and registered in the Server registry.
3. An active vs. deactivated/removed registration.
4. An executable package installed on a host (deferred to Client Stage 05).
5. An explicitly supported and authorized Elsa execution adapter.

In Stage 08, `DeclarativeOnlyCustomActionExecutionPolicy` ensures that registered custom actions (and built-in `mcp.http` / `mcp.stdio` declarations) remain non-executable until compatible implementations and authorized runtime adapters are introduced. Built-in Elsa activities (`core.noop`, `core.log`, `http.request`, `delay`, `data.transform`) remain unaffected.

## 6. Deferred Responsibilities

- **Client Stage 05**: Discovering registered manifests from the Server API, comparing `packageId`/`version`/`runtime`/`hostPlatforms` against locally installed packages, prompting for explicit user approval, SHA-256 verification, and installing/updating client-hosted packages.
- **Stage 09+ / Runtime Adapters**: Natural-language workflow proposal generation over registered manifests, MCP HTTP/STDIO authorized runtime adapters, and Stage 11 authentication/authorization hardening.
