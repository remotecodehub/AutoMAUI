# AutoMAUI Server — Manual and LLM-Assisted Workflow Authoring (Stage 09)

This document describes the unified workflow authoring architecture introduced in Server Stage 09, covering manual authoring, dynamic authoring catalog discovery, LLM-assisted natural-language workflow proposals, explicit caller approval, and security boundaries.

## 1. Unified Authoring Model

Both authoring paths converge on the same canonical workflow definition (`WorkflowDefinition` / `WorkflowRevision` / `WorkflowStep`) and the same Server validation pipeline (`WorkflowDomainValidator` + `IManifestActionWorkflowValidator`):

1. **Manual Authoring (`/api/v1/workflows/authoring`)**: Callers build workflow definitions explicitly from built-in Elsa activities and registered active custom action manifests. Manual authoring works completely independently of inference provider availability.
2. **LLM-Assisted Proposals (`/api/v1/workflows/proposals`)**: Callers submit a natural-language prompt and receive a structured, independently validated `WorkflowProposalResponse` draft. Proposals are **never persisted or executed automatically** and require an explicit caller approval step (`approved: true`).

## 2. Dynamic Authoring Catalog

`GET /api/v1/workflows/authoring/catalog` dynamically assembles the live catalog for the caller's ownership scope:

- **Built-in Elsa Activities (`BuiltIn`)**: Executable activities from `IActivityCatalog` (`core.noop`, `core.log`, `http.request`, `delay`, `data.transform`). Non-implemented declarations (`workflow.subflow`, `mcp.http`, `mcp.stdio`) are excluded from executable authoring suggestions.
- **Custom Manifest Actions (`CustomManifest`)**: Registered, `Active`, non-deprecated actions from `IManifestRegistryRepository` carrying exact `manifestId`, `manifestVersion`, parameter contracts, outputs, capabilities, and `isExecutableOnServer: false` (since custom manifests remain declarative until compatible packages and authorized adapters exist).

## 3. REST API Contracts

### Manual Authoring (`/api/v1/workflows/authoring`)

| Method | Endpoint | Purpose | Status Codes |
|---|---|---|---|
| `GET` | `/api/v1/workflows/authoring/catalog` | Retrieve live built-in and active custom action metadata | `200 OK` |
| `POST` | `/api/v1/workflows/authoring/validate` | Validate a candidate workflow without persisting | `200 OK` |
| `POST` | `/api/v1/workflows/authoring` | Validate and persist a new workflow (revision 1) | `201 Created`, `400`, `409` |
| `PUT` | `/api/v1/workflows/authoring/{workflowId}` | Validate and append a new immutable revision | `200 OK`, `400`, `404`, `409` |

Existing `/api/workflows` CRUD and `/api/workflows/{id}/revisions` endpoints remain unchanged and compatible.

### LLM-Assisted Proposals (`/api/v1/workflows/proposals`)

| Method | Endpoint | Purpose | Status Codes |
|---|---|---|---|
| `POST` | `/api/v1/workflows/proposals/generate` | Generate a structured, server-validated proposal draft | `200 OK`, `400`, `502`, `503`, `504` |
| `POST` | `/api/v1/workflows/proposals/validate` | Re-validate a draft proposal without persisting | `200 OK` |
| `POST` | `/api/v1/workflows/proposals/approve` | Explicitly approve (`approved: true`), re-validate, and persist | `201 Created`, `200 OK`, `400`, `404`, `409` |

### Example: Generate and Approve a Proposal

```json
POST /api/v1/workflows/proposals/generate
{
  "prompt": "Log start and run the registered health probe against https://api.example.com/health.",
  "maxSteps": 5
}
```

```json
POST /api/v1/workflows/proposals/approve
{
  "approved": true,
  "name": "Automated Service Check",
  "description": "Logs start and probes the target API.",
  "steps": [
    {
      "id": "step-1",
      "activityType": "core.log",
      "name": "Log start",
      "parameters": { "message": "Starting check" }
    }
  ]
}
```

## 4. Security and Validation Guarantees

- **Untrusted Model Output**: Strict JSON parsing (`MaxDepth = 24`, no comments or trailing commas). Unexpected top-level or step properties (e.g. prompt-injected `executeImmediately`, `shellCommand`, `overridePolicy`) are rejected with `proposal.schema.unknown_property` / `proposal.step.unknown_property`.
- **No Catalog Expansion**: The prompt builder includes only executable built-in Elsa activities and registered, active, non-deprecated custom actions (never secrets, credentials, or disabled manifests).
- **Explicit Approval & Stale-Proposal Protection**: `POST /api/v1/workflows/proposals/approve` rejects `approved: false` (`proposal.approval.required`) and re-validates the entire workflow against the **current** activity catalog and manifest registry before calling `IWorkflowService`. If a referenced manifest was deactivated, removed, or deprecated after generation, approval is rejected.
- **Inference Failure Behavior**: Unavailable/disabled inference returns `503 ServiceUnavailable`; timeouts return `504 GatewayTimeout`; malformed or oversized model responses return `502 BadGateway`. Manual authoring and ordinary server startup remain unaffected.
- **Deferred Work**: Authorized MCP HTTP/STDIO and external runtime adapters, execution visibility/correlation (Stage 10), and full authentication/authorization hardening (Stage 11) remain future roadmap stages.
