# Fix plan for the code review and the ZAP scan of 2026-11-14

Sources: "Code review ODC (КОД), гілка KOD/full-refactoring" (findings C1–C3, H1–H9, M1–M31, L1–L48, I1–I12) and
"Динамічне тестування безпеки ODC (КОД) за допомогою OWASP ZAP" (D1, D2, Z1–Z3, P1). Both reviewed commit `da96465`.
The same review was done for the LMS forked from this cabinet (military-faculty-lms, "Review step 1…16"); its fixes are
the model where the code is shared.

A step is done when the fixes are in, the tests named in it are written, the server builds, both test projects pass and
the client passes `typecheck`, `lint`, `test` and `build` when it changed.

| Step | Topic | Findings | State |
|---|---|---|---|
| 0 | .NET 11 (the only SDK on the machine), packages | M30, L46, I9 | ✅ |
| 1 | Critical authorization | C2, C3, I4, L8, L9 | ✅ |
| 2 | Activation and sign-in | H1, M1, M2, M3, L1, L2, L3, L5, I1 | ✅ |
| 3 | Guests and cross-organization exposure | H4, M4, L6, L7, L10, L11, L19, L20 | ✅ |
| 4 | Qualified signatures and the signing proxy | C1, H2, H3, M7, M25, M26, L12, L14, L31, L32, L33, L41, D2 | ✅ |
| 5 | Uploads and input | M5, M6, L13, L16, L17, L29, D1 | ✅ |
| 6 | Configuration, headers, operability | H8, M8, M22, M31, L4, L15, L25, L30, L44, L45, I2, I3, I6, Z1, Z2, Z3, P1 | ✅ |
| 7 | Resilience across organizations | H5, M13, M18, M19, L22, L23, L28 | ✅ |
| 8 | Organization databases: roles, restore, lifecycle | H6, H7, M14, M15, M16, M17, M20 | ✅ |
| 9 | Correctness: commits, events, concurrency, paging | M9, M10, M11, M12, M21, L18, L21, L24, L27 | ✅ |
| 10 | React client (and the news discussion moved off SignalR to plain REST, as in the LMS) | M23, M24, L34, L35, L36, L37, L38, L39, L40, I10 | ✅ |
| 11 | Tests and CI | H9, M27, M28, M29, L26, L42, I11 | ✅ |
| 12 | Documents and repository hygiene | L43, L47, L48, I5, I7, I8, I12 | ✅ |

I7 (R4-21) and I8 (R5-20) are "minor observations" whose details sit in report sections that are not in the delivered
text (only their references are): nothing to act on until those details arrive.
