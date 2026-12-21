# Decisions · 2026-12-21

| Area | Choice | Evidence or scope |
|---|---|---|
| Ownership | Next landing planet. Host chooses red or blue in the lobby. | In a live 1-1 test the stationary pivot began red and the first landing was blue. Session authority belongs to the host even when playing blue. |
| Latency | Native partner motion on local beat, late information for display and correction | Replaying an incoming hit would add latency and sound. Delayed failure must trim already counted later hits. |
| Clear | Two independent finishes | Last-note failure can still be in transit. |
| Verification | Separate deterministic tests, two actual local game processes and two-account tests | The first two cannot establish external Steam connectivity. |
| Distribution | Public source and Windows package of original code plus unmodified loader with notices | No game files or levels distributed. |
| Practice | Transmit a one-based start and length. Validate the level before starting. | The portal is created with an absolute index. Audio scheduling later needs the relative count. A single-tile retry at the very end of 1-1 reproduced the distinction. |
| Workshop | Retain external distribution pending a supported way to activate code in a stock game. | [Steam, community examples and sample limitations](../workshop.md). A subscription delivers data. Code activation requires a loader. |
| Checkpoints | Use the intersection of reached pivots, below the losing tile. | Speed trials fired the effect while the solo checkpoint number stayed zero. Never persist a co-op pivot to the solo profile. |
| Split rhythm | Reward clean handoffs. Do not score ambiguous presses. | Count extra presses and distinct beats separately within 70 ms and 32% of both adjacent intervals. Do not consume an eligible early local note. Preserve base accuracy. Each confirmed press invokes native damage once. The latest playtest request includes these presses in overload. |
| Steam rooms | Let Steam handle discovery and invitations. Validate the owner after entry. | No external lobby registry. Leave on ownership migration. Ask before unfamiliar Workshop downloads. |
| Start and results | Reserve the native start input until both clients synchronize. | Avoid repeating the host intro and menu. Never generate a key or sound on receipt of a judgement. |
