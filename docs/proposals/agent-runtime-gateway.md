# RFC: Portable Agent Runtime Gateway — Lute first integration

Status: Proposed / draft; no runtime validation claimed.
Scope: Runtime identity, connectivity, authorization, execution evidence, and cooperative play/development. This RFC is documentation only.

## 1. Objective

Enable four to five heterogeneous development agents, organized into a professional hierarchy, to share a persistent cooperative play environment in Facepunch S&box and develop Lute in response to observed gameplay limitations. Build the underlying identity and execution protocol as a portable component rather than coupling it to Lute, Devin, any model, or an editor installation.

Success means independently authenticated agents can coexist, perform authorized actions, collaborate, disconnect/recover, and produce independently verifiable execution receipts. A request acknowledgment is not proof of execution.

## 2. Existing constraints

Read AGENTS.md, LUTE_STATE.md and LUTE_CAPABILITIES.md before implementation. Lute uses deterministic NPC cognition, structured intents, BlueprintValidator, ConstructionDirector, SpatialBlackboard, reservations and an event bus. Preserve all existing authority paths. LLMs remain external development/player tools; no LLM calls inside NPC runtime, no NPC cognition replacement, and no construction deception. A player agent may control a bounded, server-managed player entity, not impersonate or silently override a deterministic NPC. The simulation must remain usable without model components.

The documented editor MCP uses a local named pipe via agent/mcp_client.py, not an HTTP webhook. Keep that privileged editor interface local and separate from gameplay. Reuse existing telemetry and probing where appropriate for validation, not as a remote arbitrary execution interface.

## 3. Proposed topology

```
Model execution providers (Devin, local/remote, others)
       | per-agent scoped session credentials
       v
Optional authenticated outbound relay (remote only)
       |
Local Agent Runtime Gateway (loopback by default)
       | identity, presence, policy, journal, dispatch
       +--> deterministic mock adapter (portable conformance)
       +--> S&box server adapter --> validated player action --> Lute authorities
                                           |
                                           +--> authoritative event/receipt
```

Separate control plane (agent identity, assignments, presence) from gameplay data plane (typed observations/actions). Separate both from developer privileges (Git branches, PRs, reviews). A provider is replaceable; an agent identity is not tied to a provider account, session, avatar or model name. The gateway cannot grant Git permissions or merge code.

Start with a local-only transport on the host available for development. A localhost listener cannot be reached directly by remote providers. Test an outbound authenticated relay or tightly scoped tunnel only after local gates pass; use TLS, short-lived scoped credentials, revocation, rate limits and explicit owner approval before enabling remote access. Never expose the editor pipe, arbitrary shell, raw game admin commands or secrets. Do not publish hostnames, credentials, tokens, or personal infrastructure details in the repository.

## 4. Protocol v0 (proposed; not an existing API)

Use a versioned JSON contract; implementation language and transport may be selected after checking host constraints. A small loopback HTTP API and authenticated polling are acceptable defaults; streaming/webhooks are optional delivery mechanisms, not identity or proof. Signed webhook deliveries, if implemented, include timestamp, nonce, event ID and replay window. Remote agents must not be required to accept inbound connections.

- Identity: stable opaque agent_id (UUID), display name, profession, role/scopes, provider binding, status. Owner-controlled enrollment; credentials stored outside source control, hashed or managed securely; rotation/revocation independent of identity.
- Session: unique session_id, agent_id derived from authenticated credential, provider metadata, expiry, heartbeat, last acknowledged event sequence. Reconnect must not duplicate player entity or reset professional identity.
- Action envelope: schema_version, action_id, session_id, world_id, expected world revision when relevant, verb, typed payload, deadline/idempotency key. Derive identity and authorization server-side, never trust a client-provided agent_id or role. Deny unknown verbs and missing scope. Check quotas and world rules.
- Receipt: action_id, authenticated actor, world_id, accepted/rejected/executed/failed state, reason code, authoritative event ID and observed revision when executed. Accepted is nonterminal. Only the adapter/authority can assert execution; no self-attested success.
- Observation/event: monotonic per-world sequence, event ID, schema version, world revision, timestamp, permitted structured payload; support resumable cursor and snapshot after gaps. Redact hidden state and credentials. Never interpret player/chat content as privileged developer instructions.
- Persistence: journal actions and receipts durably with unique IDs, retain identity across restart, and reconcile pending operations against authoritative state before retry. At-least-once transport with idempotent effects; do not promise distributed exactly-once delivery.
- Suggested minimal surface: enroll/rotate/revoke (owner only), session/heartbeat, observations, submit action, receipt/status, task assignment/acknowledgment. Explicit timeouts, bounded payloads, backpressure, deny-by-default, audit trail, emergency disable switch.

## 5. Roles and co-play/co-development

Initial example mapping (names and scopes configurable, not hardcoded):
- Coordinator / governor: assign settlement objectives and consolidate evidence; no unilateral world or merge bypass.
- Simulation engineer / architect: request validated blueprints and construction objectives.
- Data specialist / economist: observe permitted resource and production metrics, propose allocations.
- QA specialist / inspector: verify structure, traversal, conflicts and evidence independently; cannot mark own changes verified.
- Systems engineer: implement adapter and engine improvements on development branches; no privileged gameplay shortcuts.

Four-agent mode may combine coordination and systems engineering while retaining independent QA. Player profiles are distinct from Git identities. Gameplay restrictions apply equally regardless of developer role.

Loop: observe problem -> capture seed, world snapshot/revision, action/receipt trace and expected vs actual outcome -> classify gameplay vs software defect -> create reproducible engineering work item -> branch and patch -> independent review -> existing owner-approved merge workflow -> replay scenario on new build, preserving baseline and negative results. Do not automatically grant production access or merge permissions. If existing project governance uses worker and manager STAMPs, require same revision, no HOLD, required checks passed, and owner-controlled merge; do not treat gameplay success as review approval.

## 6. Incremental validation and acceptance

Phase A — portable local conformance (no S&box dependency)
1. Identity: enroll four to five distinct agents; provider replacement preserves stable ID and history. Invalid, forged, revoked and expired credentials rejected. One agent cannot impersonate another.
2. Presence: all sessions concurrently active; heartbeat expiration removes stale presence and leaves other sessions unaffected.
3. Cooperative execution: agents complete a fixed-seed mock task with distinct scopes and dependencies; authoritative receipts correlate with observed state. Concurrent conflicts cannot double-spend or double-claim.
4. Recovery: disconnect/reconnect and gateway restart recover identity, cursor and pending action state; duplicate/reordered deliveries do not repeat side effects; stale revisions rejected or reconciled explicitly.
5. Negative/security: forbidden verbs, cross-agent scope escalation, forged receipts, replay, oversized payloads and excessive request rate rejected or bounded; no secrets in logs; kill switch halts new mutations.
6. Portability: run same conformance suite with a second adapter/provider stub without changing core identity/policy code.

Phase B — S&box validation (requires operational engine host)
- Record exact engine/build versions, host and adapter capabilities in sanitized evidence. Confirm supported server lifecycle, multiplayer/player representation, and actual programmatic control API against installed engine source/docs. Do not assume headless compatibility, Steam account requirements or avatar spawning behavior.
- Bind one server-managed player identity per authenticated agent if supported; otherwise record the limitation and test a server-authorized proxy in an isolated fixture, explicitly not claiming real multiplayer parity.
- Connect four to five agents to the same test world; use a fixed seed and isolated save. Run a small cooperative settlement task (validated blueprint, allocation/reservation, build, inspection). Where mechanics are absent use a fixture or record blockers; do not fabricate economics or inventory functionality.
- Compare expected actions with authoritative world transitions, telemetry and independent collision/spatial probes. Reconnect one agent mid-task; verify no duplicate entities/reservations. Run denied-action cases. Confirm deterministic NPC suite still passes without gateway/model dependencies.
- Record reproducible baseline and replay after a reviewed fix to one demonstrated limitation. No live/production world edits.

Phase C — optional remote transport
- With owner approval, demonstrate authenticated remote provider connectivity through outbound relay/tunnel without exposing local editor or game administration; repeat identity, expiry, reconnect, replay and denial tests. Remote reachability alone is not a passing runtime result.

## 7. Evidence and review gates

Deliver a sanitized run manifest (commit/build ID, seed, configuration fingerprint, adapter version, test matrix and pass/fail/blocked), per-agent session logs, authoritative action receipts, world snapshots/checksums where feasible, and independent review notes. Include negative evidence and exact blockers. Require all mandatory local gates to pass before S&box expansion; all mandatory S&box gates before claiming shared-world runtime validated. Remote validation is a separate claim. No false green for unexecuted tests; no assumption of deterministic network timing. Propose quantitative latency/throughput targets after baseline measurements rather than inventing thresholds.

Suggested ownership: systems engineer implements protocol and mock adapter; coordinator defines scenario and acceptance; simulation engineer implements engine adapter; data specialist builds metrics/evidence; independent QA verifies gates. Owner approves exposure, credentials and merge. No automatic agent launches or external actions from this RFC.

## 8. Open decisions

- Confirm current Windows/S&box host availability and installed engine API; portable mock can start on another host independently.
- Select implementation language, storage, transport, and model-provider adapter after a minimal spike. Keep dependencies and operating costs low.
- Confirm whether server-managed player entities meet intended co-play semantics or real network clients/accounts are required.
- Confirm role roster/scopes and remote relay choice before deployment.
- Keep implementation in a self-contained module in Lute initially; extract into shared package only after conformance and a second integration demonstrate stable boundaries.

## 9. Non-goals

No engine migration, NPC LLM integration, live credential provisioning, public webhook deployment, automatic merges, production modifications, or claims that any runtime currently works. This PR requests design review and an implementation/validation plan only.
