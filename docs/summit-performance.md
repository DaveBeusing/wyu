# Bounded Summit Sea performance observations

The GPU pass diagnostic admits only the engine cohort `0.1.0-dev.53176899773.1`. Results
from earlier cohorts, such as `0.1.0-dev.53152335545.1`, belong to those binaries. The water
shader has changed since `0.1.0-dev.53127076611.1`, so water and snow need a new measurement.
`--summit-pass-contract-proof` compares the built engine files and package versions with
this cohort. It fails in CI when a package update leaves the diagnostic behind.
These diagnostics do not change normal play, world recipes, saves, resource budgets or existing
Sky/Orbit admission. Coordinate an exclusive quiet reference-machine window first.
Use the reviewed SDK `10.0.403`, a clean committed build and new evidence directories.

## GPU passes

Prepare new isolated seed42 fixtures with `--native-summit-fixture <coast-root>` and
`--native-snow-fixture <snow-root> transition`. Never reuse a fixture after gameplay
or saving changes its initial generation. Then run three fresh client processes per
scene, each with a separate output directory:

```text
--native-summit-performance coast <coast-root> <new-output>
--native-summit-performance snow <snow-root> <new-output>
```

Before freezing the baseline, run `--summit-pass-fixture-settle coast|snow <root> <new-output>`
once. This uses the ordinary loader to settle a valid save intent. It records exact
before/after inventories, permits only the loader's intent removal, and requires
unchanged checkpoint bytes, generation, pose and clock. The measured runs still require
every frozen fixture file to remain unchanged; no file is excluded from that control.

The observer attaches before renderer initialization. GPU access stays on the owning
render thread, after the exact fence retires; other startup/redraw callbacks are outside
the measured denominator. A sample must retain the intended optical route, exact
1920×1080 drawable extent, original DLLs, fixed terrain/publication, pose and weather
clock. An independent native picture must show that the coast view actually sees water.

Each arm has four warm-up frames and 24 measured frames in alternating order.
Compare water off/on at the actual coast. Compare GroundSnow off/on with unchanged
real snow strength. Separate synthetic strength 0.5 and strength 1 arms retain the same
snow, pose and clock; they do not claim that those weather strengths occurred naturally.
The process deadline is three minutes and each frame acknowledgement has 15 seconds.

The fixed budget endpoint is the worst standard median of the three processes:
the arithmetic mean of the 12th and 13th sorted samples. Disclose every raw sample and
nearest-rank p95. Water is limited to 200 µs in the declared coast view, ordinary snow
to 300 µs and full-strength snow to 500 µs in their declared arms. A full-strength arm is
not proof that snow or water covered every pixel. GroundSnow reports its terrain-pass
delta without an invented acceptance limit.

The timer serializes GPU retirement. These are isolated pass costs, not ordinary
frame throughput, installed qualification, owner visual approval or full V3 acceptance.
Identity, extent, route, control, count, fence or cleanup errors make the observation
INVALID/BLOCKED. A genuine budget miss is NO-GO. Retain the failed evidence; do not
repeat until a limit passes. The existing ReducedClouds+water +5% failure and blocked
ice optimization remain binding and are not repeated by this diagnostic.

`WYU_IMAGE_EFFECTS` is the only `WYU_` option that a run accepts. Its value is in `options` of `identity.json`, so compare
runs with different values on purpose only. See [image quality](image-quality.md#cost).

## CPU climate preparation

Run the Release `OrbitGroupProbe` with `--climate-preparation <client.dll>` and retain
stdout/stderr. The benchmark uses the actual Summit Sea terrain selection, preparation
and renderer packer. Both arms build the same geometry without reuse. The unpublished
off palette takes the existing legacy-color branch on the same planet; only its private
climate reference differs. Schema and unchanged palette/planet fields are checked.
This is a diagnostic counterfactual, not a historically qualified baseline.
`--climate-preparation-contract-proof` verifies the complete flat evidence format and
negative controls without preparing a world or collecting performance samples. It also
runs before every benchmark invocation. Resource projections are primitive DTOs so their
computed domain properties cannot introduce recursive JSON.

Two warm-up pairs precede 250 alternating measured pairs. The declared batch must keep
identical geometry, normals, materials and admission limits. Terrain execution retains
its four-worker cap; renderer packing retains its separate existing parallel policy.
Report complete preparation and packing separately. The existing gate is at most
+10% nearest-rank p95 preparation time; the warm query separately requires zero bytes
on the calling thread. Allocated mesh/packing arrays are not a zero-allocation claim.
The pairs establish only this bounded batch result, not a general tail guarantee.

The probe starts with the compilation settings of the client and refuses to run if they
differ. Until 1 January 2027 it had none of them, so a batch ran partly unoptimized code
that the game does not run after its first terrain. It also measured only 20 pairs. Their
p95 is the second slowest sample: in the container, two arms with the same colors differ
by more than 10 % in about every tenth run of that length. The results up to then (+100 %,
+24 % and +17 %) therefore belong to that method and are not comparable with later ones.
Package `0.1.0-dev.53127076611.1` also changes the mesh preparation in both arms. This moves
the base time and the percentage, so results with an earlier package do not carry over.

Each result also compares the legacy arm of the even pairs with that of the odd pairs.
They have the same colors. If their p95 differs by more than the limit, the machine was
too busy and the result is `INCONCLUSIVE`, which does not pass the gate.

Validate each completed pair before starting the next one, but buffer the observations
and emit pair JSON after the timed series. This defers repeated pair serialization
until no timed measurements remain. On failure,
emit only completed, validated pairs and propagate the failure without a result record.
The two warm-up pairs, alternating order, timers and numeric limits remain the same;
earlier results retain their original binary and evidence-formatting behavior.

The climate color cache recognizes complete position/normal/material inputs before
repeating the slope calculation. Explicit-level queries retain their existing meaning
and invalidate the remembered normal when they replace a color. Each thread still owns
one planet-bound, 1024-entry table. Remembering the exact normal adds 16 KiB per table;
the terrain worker, mesh, packing and native limits remain unchanged. No normal is
quantized and no climate recipe, palette or material rule changes. Cache work counts
are diagnostic evidence; they do not replace the unchanged preparation-time gate.

For runtime-event attribution, `--climate-preparation-events <client.dll>` is a separate
non-qualifying mode. After checking SDK and binary identities it waits at most ten seconds
for the `WorldsYetUnseen-ClimatePreparation` collector. Two events per arm report the
existing Execute/Pack QPC windows after their timers and allocation counters have ended.
Decode those payload timestamps against the recorded clock, not the later event emission
times. The result is always `DIAGNOSTIC_ONLY`; missing markers, loss or an incompatible
timebase invalidate correlation. This mode cannot overturn an unprofiled NO-GO.

For the unchanged Alpha installer and its mandatory fresh-profile lifecycle, see
[build instructions](build-bootstrap.md#offline-alpha-installer-rehearsal).
Source or pass observations do not replace that lifecycle.
