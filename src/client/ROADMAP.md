# AutoMAUI Client Roadmap

This is the canonical roadmap for `src/client`. Keep all repository text in en-US. Status markers: `[x]` completed and validated, `[~]` partial/in progress/blocked, `[ ]` not started. Do not mark a stage complete without recorded implementation and validation evidence.

## Stage 01 — Client foundation and shared UI

**Goal:** Establish the MAUI and Web hosts over the shared Razor UI.

- [x] Validate .NET 11 solution and the three existing client projects.
- [x] Configure MudBlazor `9.16.0`, theme, layout, navigation, and responsive shell.
- [x] Remove template/demo content not needed by the product.
- [x] Apply MAUI DevFlow onboarding, architecture, project-structure, current-API, and accessibility guidance.
- [~] Establish approved client test scaffolding (Android MAUI test template and Windows Appium). Offline unit/component tests are in place under `tests/client/AutoMAUI.Client.Tests`; Android device-test template and Windows Appium UI automation remain pending.
- [x] Verify only the permitted client project references exist.

**Scope boundary:** No additional production projects; no server project references; no feature-specific backend assumptions.

## Stage 02 — Server API connectivity

**Goal:** Provide typed, resilient communication with the AutoMAUI server.

- [x] Configure environment-specific API base addresses.
- [x] Add typed API services and centralized JSON/error handling.
- [x] Propagate cancellation and apply sensible request timeouts.
- [x] Represent offline, unauthorized, server-error, and timeout states.
- [x] Add a server connectivity/status view or equivalent diagnostic surface.

**Scope boundary:** The client communicates only through HTTP/established real-time contracts.

## Stage 03 — Inference readiness and startup warm-up

**Goal:** Prepare inference in the background when the application starts, without delaying the user.

- [x] Add typed client operations for requesting inference warm-up and reading inference status, matching the server contract.
- [x] Trigger one best-effort warm-up request during application startup after configuration/API services are available.
- [x] Ensure startup and first render do not await model loading; navigation and non-AI features remain usable.
- [x] Represent lifecycle states (`Stopped`, `Starting`, `LoadingModel`, `Ready`, `Unavailable`, `Failed`, or server-equivalent).
- [x] Show a useful preparing/unavailable message when an AI feature is opened before inference is ready.
- [x] Provide a user-initiated retry where appropriate; avoid aggressive polling.
- [x] Ensure duplicate startup/resume events do not create concurrent duplicate client operations.
- [x] Explain that a terminated personal Colab runtime cannot be awakened by the app; it must be reconnected through its supported interactive flow.

**Scope boundary:** Warm-up is preparation, not keep-alive. No heartbeat, periodic ping, timer, or repeated request intended to prevent Colab suspension. The client must not contain Colab-specific URLs, credentials, notebook automation, or provider logic.

## Stage 04 — Workflow library

**Goal:** Let users manage persisted workflow definitions.

- [x] List and inspect workflows through the API.
- [~] Create, edit, and delete workflows using server validation. Create, edit, and confirmed archiving (`PUT /api/workflows/{id}` with `Status = Archived`) are implemented; hard deletion is blocked because `AutoMAUI.Server` does not currently expose a `DELETE /api/workflows/{id}` endpoint.
- [x] Display validation errors and workflow revision information.
- [x] Support loading, empty, error, and confirmation states.
- [x] Verify responsive layouts and accessibility.

## Stage 05 — Conversational workflow creation

**Goal:** Let users request a workflow proposal using natural language.

- [ ] Add prompt entry and submission/cancellation.
- [ ] Display structured proposals and validation diagnostics.
- [ ] Distinguish an AI proposal from a persisted workflow.
- [ ] Handle inference-not-ready, unavailable-provider, timeout, and model errors.
- [ ] Allow prompt revision and proposal regeneration.

**Scope boundary:** The client displays proposals; it does not execute model output or bypass server validation.

## Stage 06 — Approval and workflow execution

**Goal:** Make user approval explicit and provide execution controls.

- [ ] Review proposal details before approval.
- [ ] Save an approved proposal as a workflow.
- [ ] Start, inspect, and cancel executions through the API.
- [ ] Prevent accidental duplicate submissions.
- [ ] Display execution state, outputs, and safe error details.

## Stage 07 — Execution monitoring

**Goal:** Make workflow execution observable.

- [ ] Display execution history, status, timestamps, and duration.
- [ ] Use bounded polling initially unless an established real-time contract is justified.
- [ ] Recover state after navigation, app suspension, or reconnect.
- [ ] Handle loading, reconnecting, unavailable, and failure states.

## Stage 08 — Cross-host validation and MVP polish

**Goal:** Validate the MVP client on approved targets.

- [ ] Run relevant unit/component tests using fakes for API and inference state.
- [ ] Validate Android using the approved .NET 11 MAUI test template.
- [ ] Validate Windows using Appium.
- [ ] Build and run the Web host; do not add browser tests without authorization.
- [ ] Review accessibility, keyboard/touch behavior, responsiveness, lifecycle, cancellation, and reconnect behavior.
- [ ] Record commands, results, known limitations, and screenshots/reports where applicable.

**MVP exit criteria:** A user can connect to the server, describe an automation, review and approve its proposal, save and execute the workflow, and inspect execution status/history. Inference warm-up is best-effort and does not block the app. Android and Windows validation evidence is recorded; Web host build/run is verified.
