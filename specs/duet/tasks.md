# Status

0.7.0 · After #12, fixed fast re-entry by the same Steam account. Covered the roster transition in the shared tests and simulated the callbacks locally. See docs/verification.md for the two-process game runs and the remaining directional delay bias. Two-account Steam testing is still open.

0.6.1 · [#9](https://github.com/KimchiKing-Kr/ADOFAI-Duet/issues/9): empty search results, silent first contact, repeated pauses across peers and hold/planet mismatches covered. See docs/verification.md for the distinction between simulated Steam callbacks and actual gameplay.

See the repository tasks.md for outstanding player-visible requests. Research, planet assignment, session logic, UI, game hooks, loader, tests and the Windows setup tool are in this change. Verification evidence is in docs/verification.md. External Steam testing remains open.

Stages 5 and 6 now include native shared practice ranges, expanded solo record protection, a Steam download without prior installation or subscription, and a full 1-X run with different calibration getters. Consult docs/workshop.md for the limits of Workshop distribution. Two different accounts, physical input, listening, and special-level coverage are still open.

0.4.0 playtest follow-up: no-fail, checkpoint retry, joint native clear and overlap feedback are implemented. See docs/verification.md for validation and tasks.md for remaining human checks.

0.5.0: separate press and beat counts, first-turn guidance, clean reward and 0.4.0 session fallback. Independent scope review accepted the first pass. Physical keyboard coverage remains in tasks.md.
0.6.0: Steam lobby flows, native start, local planets, localized screens, remote marks, automatic results and native partner-turn overload implemented. See tasks.md for outstanding live coverage.
