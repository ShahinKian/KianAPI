# Linear broadcast advertisement timing

Automatic advertisement selection remains a separate decision from scheduling. The schedule reserves a fixed-duration AdBreak rather than choosing a creative in advance. Recorded content must not advance during a break. Linear live broadcasts cannot pause an external live source: use agreed cue windows or a time-shift buffer; never silently drop live material. VOD/AOD on-demand ad insertion remains separate.

POST /api/v1/tenants/{tenant}/broadcast/channels/{channel}/ad-preview
{"netSeconds":3000,"breakSeconds":60,"maxBreaks":3,"availableSeconds":3180}

The preview loads the existing tenant/center advertising policy, applies its pre/mid/post settings and returns a deterministic segment list with content offsets, wall-clock offsets, reserved duration and whether it fits. The maximum number of breaks includes pre/post; chronological order takes precedence. If policy is disabled or absent, no breaks are generated. Missing Advertising configuration fails closed for ad-enabled channels. Preview is advisory: the operator must save the generated Recorded and AdBreak slots with valid asset/fallback IDs through the existing rundown API. The published slots freeze the timing; later campaign or policy edits must not shift them.

Example: 50 min net, 15 min interval, three 60-second midrolls = 53 min gross. If only 50 min are available, reject or explicitly reduce reserved advertising before approval. Never cut program content silently. For every break, the future playout decision must select eligible approved creatives whose combined duration <= reserved duration. Fill any remainder using authorized filler, not extra advertising. A break must end at its fixed UTC deadline even on timeout or unavailable creatives. The existing linear decision and continuous playout engine are not yet implemented. No billing based on preview. No schema migration required for this preview.

Next: dedicated linear ad decision path (no fake audience session), idempotent slot reservations, policy ownership and contextual targeting, campaign budgets/exclusivity, preflight media durations, exact filler, as-run logging, live cue integration, tests and actual playout deadline enforcement.
