# Portable Cave fallback witness

The explicit Gameplay.Tests option `--cave-fallback-first-witness` runs only the
existing connected seed-42 start window and walking paths. Use the already-built,
verified `WorldsYetUnseen.Gameplay.Tests.dll` in a coordinated CPU window with
the existing owned-child deadline and retained stdout/stderr. It stops at the
first real `None` policy `BudgetExceeded`, verifies the production fallback
against direct `ExactSlide`, and writes one `CAVE_FALLBACK_FIRST_WITNESS` JSON
line. No other seed, landing route or default suite runs in this mode.

The existing production capsule, selection, 16,000,000 triangle tests and 256
iterations remain unchanged. The bounded paths reset to the confirmed start for
each of nine directions and contain at most 120 steps per direction; a missing
witness fails. The record includes roundtrip input/output state, direction and
tick, actual publication/generation/view/plan identities, selection requests,
clearance and loaded assembly hashes. Bind it to the source/package receipt.
The published root's player remains unchanged: this extracts a portable planned
state, and does not qualify committed native movement, installed execution or
the separate native acceptance gates.
