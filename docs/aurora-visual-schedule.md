# Aurora visual schedule

Refs #80. This pure gameplay mapping prepares presentation inputs for the shared engine Aurora. The distinct [playable Volume preview](volume-aurora-preview.md) applies it using engine-issued bounded no-hit coverage and an exact verified package. The mapping itself grants no optical or terrain authority.

Day zero starts at tick zero. Each reference day has36,000 ticks at60Hz. Warning phases occur on days28/29,58/59 and88/89; storms occur on30/60/90, with weak/medium/extreme visual strength repeating every90days. Each storm has one subsequent decay day. Display-frame skipping, local solar lighting and an explicit preview cannot advance hazard events, batteries, radio, progression or the saved clock.

`AuroraSchedule.Evaluate` derives phase and a bounded4096-second animation cycle directly from the caller-owned saved seed/tick/interpolation. It reduces integer ticks before converting to floating point. Local solar altitude only gates visual activity; it cannot change the scheduled phase or severity. Ordinary ambient activity remains visibly weaker than a warning envelope. This does not add a precise player forecast or warning-equipment policy.

`CreatePreview` supplies explicit seed/time/activity independently of the world schedule. Repeating time pauses animation. No renderer geometry, width or motion recipe is duplicated in gameplay.

The six focused checks cover cadence/strength, day-boundary interpolation and skipped frames, night gating, ambient separation, pause/large clocks and invalid inputs. Use `dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --aurora-only` after the verified package restore. Existing package pins and save formats remain unchanged. Live adapter, Save/Continue visuals, cloud/fog warning readability and installed composition remain open under #80/#67.
