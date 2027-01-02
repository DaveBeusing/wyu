# WYU Windows alpha build and verification
The current consumer uses twelve exact original packages at `0.1.0-dev.53278983089.1`,
source `022b0388134b62b75c75cdfb2508cd762f25a5ee`, from successful regular
[master-push producer 53278983089, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/53278983089/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53278983089.1-immutable-complete)
contains twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `5CAA4F8EA6607A26340D1713F6A7EEA215AE0205C876F2116DEBD062C97E3101`;
archive record: `2AB08415E32664EB4EF734D9B4D5A440452A9264299A068D26191D0BDD6C4BA3`;
original artifact ZIP: `E96DC6CF463E9DD76F30FF98F40DBDBE6751096AB2F4D205E6A61877EE2CFBC3`.
All fifteen published assets were freshly downloaded and matched the reviewed inventory.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.

This handoff carries Groundwork #524, #580, #587, #591, #608, #657, #658, #659, #664, #665,
#669, #673, #675, #676 and #680. One change shows without a switch: with temporal cloud
layers the ground of the globe and pixels at edges take their clouds from the last frames.
WYU shows its ribs and ledges on steep rock, see [fine structure](wp15-sunlight.md#fine-structure).
The other optional parts are wet ground in rain, ambient occlusion,
light of sky and ground on plants, shadows on plants and rocks, craters, arches and carved
shapes in landscapes, distant ground with its own color and height, rougher small mips for
normal maps, and an interface that keeps moving while the window holds the image of the
globe. The far ground that closes without gaps belongs to the horizon, which is optional
too. WYU uses [wet ground](summit-sea.md#wet-ground) for rain. Two references for reflections and near light run on
the CPU only and change no image. On the reference machine wet ground took about 0.08 ms of
its 0.1 ms limit. Packaging grants no installed, owner visual, performance or default
qualification. The [Summit performance diagnostics](summit-performance.md) admit this
package; results from the preceding one do not carry over.

## Previous interface and high mountain handoff

The preceding consumer used twelve exact original packages at `0.1.0-dev.53213892804.1`,
source `bb609e714191dace99af72eba3d483c0829b8076`, from successful regular
[master-push producer 53213892804, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/53213892804/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53213892804.1-immutable-complete)
contains twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `E6575F6FC96C1C528FE828698C43F7BAC8613984442DDC87C767B793D92445BB`;
archive record: `4E25CD96BB03EFF3B1B6EE92C29075ABAE4F3655DCF4F5A3AE2C714D84A6326B`;
original artifact ZIP: `E64C075F2B91F6524E1B9982AA0DBB95310A17BCA7D92EAD9D90247E4BC2CD7A`.
All fifteen published assets were freshly downloaded and matched the reviewed inventory.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.

This handoff carries Groundwork #581, #584, #588, #589, #592, #602, #603, #605, #641, #643,
#646, #647, #648 and #650. Three changes show without a switch: the sea gets foam, terrain
grain uses smooth noise with fewer samples, and simple stars come out later at dusk.
Landscape bricks with the same content need less time. Optional parts are waves with height,
cloud shadows on ground and water, blending of near and far prop meshes, a lamp at the eye,
beds and cracks in rock, mountains from height maps, ground to the horizon, a user interface
with its own fonts that keeps moving while the scene waits, and typed characters and a held
cursor in the host. WYU keeps the sea on the smooth sphere with `RenderWater.Simple`,
because the GPU time of waves with height is not measured yet. It does not use the other
optional parts yet. On the reference machine the new grain took 0.12 ms of its 0.15 ms
limit. The GPU time of the smooth sea with foam is not measured for this package. Packaging
grants no installed, owner visual, performance or default qualification. The Summit
performance diagnostics admitted this package then.

## Earlier mountain relief and prop model handoff

The consumer before it used twelve exact original packages at `0.1.0-dev.53176899773.1`,
source `3b08b3b483dea206667b654fb1532f34736ecfaf`, from successful regular
[master-push producer 53176899773, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/53176899773/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53176899773.1-immutable-complete)
contains twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `D332B305D6D27482E72F88195696F569967A78A6DB8860DF861DA570A79C0AB9`;
archive record: `92DDFA3CEB824C7D03CA2E3CE94F53C1E3001AF783830FC754AF2620725AC502`;
original artifact ZIP: `C3C1365D134322D2D2D01A61B5947ADF815D01235A1145F19F6FBC07283C16D3`.
All fifteen published assets were freshly downloaded and matched the reviewed inventory.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.

This handoff carries Groundwork #595, #598 and #600: a landscape recipe can carve channels
and rock ledges into mountains, one prop stream holds up to 64 models, and the selection of
shadow casters takes about a third of the time. Recipes without the new values keep their
ground. Packaging grants no installed, owner visual, performance or default qualification.
The Summit performance diagnostics admitted this package then.

## Earlier steady shadow and terrain image handoff

The consumer before it used twelve exact original packages at `0.1.0-dev.53152335545.1`,
source `fb2bfa4db6ef3bbc569c4da7c52f4edd84835920`, from successful regular
[master-push producer 53152335545, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/53152335545/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53152335545.1-immutable-complete)
contains twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `076CE4BF6E727AECB58AE2AD6AB18A3925A03C9B563A23FE2E850232D831465B`;
archive record: `A2F93E04B44439533BA230EF5AA7FDE27232DDC16B5185B8F5352AE5AFC8C37A`;
original artifact ZIP: `2CE0981362FABA2573B37B86E6DDF8D6673E5668E1CA6A5A35B59F857E80A82B`.
All fifteen published assets were freshly downloaded and matched the reviewed inventory.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.

This handoff carries Groundwork #551, #559, #574, #575, #576 and #578: shadow edges stay
steady while the sun moves, dry beaches stay above the water around the near window, the
renderer can hold the last terrain image across a view change, and water under closed ice,
reduced clouds and prop staging cost less. Packaging grants no installed, owner visual,
performance or default qualification. The Summit performance diagnostics admitted this package
then.

## Earlier landscape mesh handoff

The consumer before it used twelve exact original packages at `0.1.0-dev.53127076611.1`,
source `376242bc3114511d55a70f1328cbb999f780d5b3`, from successful regular
[master-push producer 53127076611, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/53127076611/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53127076611.1-immutable-complete)
contains twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `502CB7E28F0412DC27218D2F593AB4E3D0BA2168ACA6196E3938404E9E6030B8`;
archive record: `5F379B08F5E0267713714CB07BE51A2C6C582E9D2B528565C249A0CD6197A88C`;
original artifact ZIP: `CA15031E736ADED5F4CCA18DA26996CB0A5351B73951BE4BDF029A49EB5CE0E6`.
All fifteen published assets were freshly downloaded and matched the reviewed inventory.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.

This handoff carries Groundwork #567, #568, #570, #572 and #573: landscape meshes need
fewer field evaluations, water glint stays finite in twilight and a scene with a projection
that is not finite is rejected. Packaging grants no installed, owner visual, performance or
default qualification. The Summit performance diagnostics admitted this package then.

## Earlier ground snow handoff

The consumer before it used twelve exact original packages at `0.1.0-dev.53053929751.1`,
source `1b8e5d280ef539e640aa29643f022ab0851e7ccf`, from successful regular
[master-push producer 53053929751, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/53053929751/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53053929751.1-immutable-complete)
contains twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `CEA8C4C398504C46F134240BAC3260A397AAD1D22845788DEBA4C05D18FBE3EF`;
archive record: `41B5D56BA9BE6FE1BE62B05F848C6113C4D40A4751CF06CFB8A9716C51FB5DD4`;
original artifact ZIP: `22AF463B918AC4B0011947CC6600012F42AF7993542EBDAA6F7085967C767837`.
All fifteen published assets were freshly downloaded and matched the reviewed inventory.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.

This handoff adds the optional terrain-only response to falling snow from Groundwork #564.
WYU conservatively excludes local construction, water and resident ore/coal; no terrain,
world identity, resource budget or checkpoint format changes. It also retains the compatible
CPU validation and cooker fixes through source `1b8e5d28`. Packaging grants no installed,
owner visual, performance or default qualification. See [Summit Sea](summit-sea.md#integration-boundary)
and the bounded [native diagnostic](native-summit-proof.md) for the applicable scope.

## Earlier Summit Sea handoff

The consumer before it used twelve exact original packages at `0.1.0-dev.52953065095.1`,
source `acfa69c4254aa12c0c902f5dfb6ab9694657e8a0`, from successful regular
[master-push producer 52953065095, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/52953065095/attempts/1).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52953065095.1-immutable-complete)
retains fifteen assets: twelve unchanged packages, the original manifest, exact-source LICENSE and archive record.
Manifest SHA-256: `AF6073D0959D852FE3E8F17A971FD01930ED211F842CBE1FE4471CFD37142811`;
archive record: `4C5BFB9864A3D742EF58D87C84AE169C6921C26E116E4E1C3614D23A1C3278A1`;
original artifact ZIP: `BE171EFDAABCD45D60BCD7416AF36AB308A2D2E4B7E9248EDC5FF080858E5F5F`.
The LICENSE digest remains `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.
All fifteen published assets were freshly downloaded and matched the frozen inventory.

This single handoff integrates the landscape/deposit generators, rivers, lakes, sea/ice,
snowfall and water movement, parallel terrain sampling and collision construction,
faster meshing, shape-aware terrain colors and prop sunlight already on engine master.
It preserves existing opt-in effects and resource budgets. Package provenance and
consumer checks grant no native, installed, visual, performance or default qualification.
Summit Sea remains a separately selected preview; [its integration boundaries](summit-sea.md#integration-boundary)
list the remaining acceptance evidence.

## Earlier package handoffs

Build and run from a clean WYU checkout on Windows with the .NET 10 SDK,
PowerShell 7, and GitHub CLI. WYU consumes twelve exact original Groundwork packages
at `0.1.0-dev.52009197782.1`, with package-content lockfile hashes.
The renderer requires Windows x64 and a D3D12 hardware adapter.

The current pin uses successful regular master push producer
[52009197782, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/52009197782/attempts/1),
source `708714d041c0b5c329ce566767fe7de76edc6b1d` (Groundwork #436).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52009197782.1-immutable-complete)
retains fifteen assets with verified published digests.
Original manifest SHA-256: `8968E9327F541181A31725AB3DF69252F314FD67FA77B5504339F48B69F83B27`;
archive record `47B25250B2F13FE7F312617D3291AAEE50EDD2DA53752A5CF5E9E609CB0676C1`;
original artifact ZIP `00B69EF34DB10EE61F2EC78576C1B165D8871608751713C590FD70E759739D88`.
The LICENSE digest remains unchanged.

This cut keeps D3D12 debug messages complete in worlds without a sky and makes the ground fog shader smaller with
identical pixels (Groundwork #436). It keeps the cut from producer `51974093493`, source
`f204eeafa390792d1f2c919d557e3fb09513ad4e` (#435), with immutable tag
`archive-groundwork-0.1.0-dev.51974093493.1-immutable-complete`, which draws ground fog up to the horizon and away from the pole (Groundwork #435), and the aurora from
folded ray sheets (Groundwork #434). That cut keeps the one from producer `51950012386`, source
`a1ddb31e6673861aadd4907ee7ebc1815d3d8325` (#433), with immutable tag
`archive-groundwork-0.1.0-dev.51950012386.1-immutable-complete`, which made ground fog with the opt-in effects
cheaper and removed the hard edge it could leave above the horizon. It keeps the preceding one from producer `51865684852`, source
`637e1a2fb630fb794bfbd8792bb879ef4bf4aacf` (#430 and #431), with immutable tag
`archive-groundwork-0.1.0-dev.51865684852.1-immutable-complete`.

The latter admits clouds, aurora and ground fog wherever the drawn terrain allows them, so they also appear
in Far Horizon worlds such as seed 42 that never showed them before. It adds an optional richer night sky
that WYU selects by default. The cuts since the preceding pin also draw these effects with
[scene color output](scene-color-preview.md), then opt-in (Groundwork #429) and make projected contact the engine default
for loose bodies (#426). WYU already used projected contact and now names the original contact explicitly for
comparisons. All WP18 frame gate scenarios [passed](scene-color-preview.md#default-change-27-december-2026) with the
current package.
The 2M/64 walking limits, collider dimensions, publication authority and conservative
fallbacks remain required. Actual Orbit capture with this new renderer remains
unsupported/Unknown under the existing exact-version admission policy.
Affected builds, proofs and required consumer CI bind this new package cohort;
packaging transfers no visual, manual, installed or performance qualification.

The preceding faster-sweeps pin used regular producer `51400892054`, source
`dd17b9083ed68344b7880bbf9bd2d6c45ddd6ba5` (Groundwork #424), with immutable tag
`archive-groundwork-0.1.0-dev.51400892054.1-immutable-complete`.
Its original manifest was `DDB8082F38925C1E94F4FF9FF7C22C40EE647635078C9D03167CD08B719891E6`,
archive record `4EBF1E1144B0429B6DD911E56F0350B2F1A384FAF050F0C248157417FC16AD70`,
and original ZIP `9B1AE2CD972B3D2A6E19307C6BA7DE18ED42B07765F9F9B48E1373FEF022C067`.
That cut made the sweeps of rolling loose bodies cheaper again, with bit-identical motion. All WP18
frame gate scenarios [passed](loose-rock-preview.md) with it. That result belongs to that package.

The earlier cheaper-sweeps pin used regular producer `51358927729`, source
`8f1bbac01c26ffe5299271ecb95705dd4aa49bc0` (Groundwork #422 and #423), with immutable tag
`archive-groundwork-0.1.0-dev.51358927729.1-immutable-complete`.
Its original manifest was `034565CFBF65F55AE33C980120079D9D6ADAD28D6A7F7CDFE390489B6AB53E63`,
archive record `165F8FEECAF798070567257343004768EF9A53752B7727658254FF5460A5B90D`,
and original ZIP `5297C67F154722219635BAB75AD9D8AB8C8B23543CF664E3BA7E469E91ECDCFE`.
That cut made the sweeps of rolling loose bodies cheaper with unchanged motion and added the opt-in
linear scene color output. On the
[reference collision mesh](loose-rock-preview.md#sustained-load-with-cheaper-sweeps-2026-12-23)
the WP18 frame gate still failed with it for sustained load. The other scenarios were NOT RUN.

The earlier rolling-motion pin used regular producer `51175492557`, source
`31abb7eeda404fd9d91a2ef8d34bc26542e09c29` (Groundwork #420), with immutable tag
`archive-groundwork-0.1.0-dev.51175492557.1-immutable-complete`.
Its original manifest was `ECA36B6B1F5822A9FAEC3E9FDB63925AE49D4FA8EF0D8D3281AC6DA446F39091`,
archive record `F56D25F7ABAF1CFBCB02A4823DCF3A2FC4D45F47F1E1127ADC07874BA4434E3F`,
and original ZIP `BF8B1BE91205C496CEEC23490B0F1614E62BC5DB4A6A093D8C62631466021E77`.
That cut keeps rolling loose bodies moving on slopes with the opt-in projected contact, so gate
recordings made with older packages do not match. The default contact path still holds them. On the
[reference collision mesh](loose-rock-preview.md#reference-result-on-the-reference-collision-mesh-2026-12-22)
the WP18 frame gate passed with it for coverage loss and edit wakes and failed for sustained load.

The earlier raised-terrain pin used regular producer `51133305401.1`, source
`8859befd7d921bea2927c85437933a57701962bf` (Groundwork #418 and #419), with immutable tag
`archive-groundwork-0.1.0-dev.51133305401.1-immutable-complete`.
Its original manifest was `05A52CDD6A3376D001B485F71CFDBEECDDD33500CD2BC41B9D9BDA983D02ADD7`,
archive record `3C82978EB416215B7BECA8D16A4D7E53BFBF8D56C01A0F0113A55B1DE697DF40`,
and original ZIP `B5E545AE7F1690D6B6E178DC677B7C9AB610F598567BC6240F27F827269DFE08`.
That cut sets a loose body down again when new terrain rises slightly into it, for example
after a change of the level of detail. The WP18 frame gate
[passed with it](loose-rock-preview.md#reference-result-for-coverage-loss-2026-12-22)
for coverage loss on the reference machine.

The preceding contact-query pin used regular producer `51050722650.1`, source
`3a59e424bbdb48395ad2683ad71bbc6afb1ae339` (Groundwork #417), with immutable tag
`archive-groundwork-0.1.0-dev.51050722650.1-immutable-complete`.
Its original manifest was `FBB7A3A50C068AAE0A4F71CAE232B7DDDD9D12005775932A7D55F4B6317885D0`,
archive record `04851877F76B9B123EC7EEE3BB03C8D688C0A95ADDB0FFF2A0DD151F0C1774E0`,
and original ZIP `B36F1C425E447DE95DFFA65496C007B47EC8DB2A5351D0722CF7A9BB00832ADF`.
That cut made the contact queries of loose bodies faster with bit-identical motion. The WP18
frame gate [passed with it](loose-rock-preview.md#reference-result-with-faster-contact-queries-2026-12-22)
under sustained load and for [edit wakes](loose-rock-preview.md#reference-result-for-edit-wakes-2026-12-22)
on the reference machine.

The preceding terrain-filtering pin used regular producer `50916172956.1`, source
`65e0dac642c77fc38db126d48ce93a9266680002` (Groundwork #415 and #416), with immutable tag
`archive-groundwork-0.1.0-dev.50916172956.1-immutable-complete`.
Its original manifest was `B469EEE20705954B51E60EA371F552B474E99FF5F2A4146BDC1AF874834DA9C7`,
archive record `CD7425BBADC06162853ACAC99DC00A7128E44CD0AC7D0EC4D1A83C603AAD4BCB`,
and original ZIP `EED97670AE2275CED65CF0CD1A8AD98AC359FF4D2F2C0DD252CF10E06FF52A33`.
That cut added two engine changes, which remain in the current one. Filtered terrain
textures are an unqualified opt-in; WYU selects them only with
[`WYU_TERRAIN_FILTERING=1`](orbit-demo/README.md#filtered-terrain-textures), and default
terrain sampling is unchanged. The audio output thread requests Windows Pro Audio
scheduling while a device session is open and records callback timing. This applies by
default and falls back to ordinary priority. Headset disconnect, sleep/resume, WYU tick
time and WYU terrain timing are NOT RUN.

The preceding projected-contact pin used regular producer `50898664947.1`, source
`2e5fde952190bd066d535f08ff1fa063aa7d2e56` (Groundwork #414), with immutable tag
`archive-groundwork-0.1.0-dev.50898664947.1-immutable-complete`.
Its original manifest was `E463888A1D8DE5FE9B49F6A1747CA4120FC0E21A3399145565CBC6057A0611A3`,
archive record `67118014385A5F7B44F942420039188474FE55F3F30D77642A86DB7B59F91636`,
and original ZIP `621CF14F56CB04BBEE8FEDCB337CC698F4BA10ADA8477D5E6FBD2092BFE54441`.
That cut lets package consumers select the unqualified WP18 projected contact. WYU uses
it only for the [loose-rock preview](loose-rock-preview.md) with
`WYU_WP18_PROJECTED_CONTACT=1`. The integrated WP18 frame gate is NOT RUN.

The preceding opt-in preview pin used regular producer `50858419979.1`, source
`53b571ccebc3960ebe8435b70638fc76c8861472` (Groundwork #412 and #413), with immutable tag
`archive-groundwork-0.1.0-dev.50858419979.1-immutable-complete`.
Its original manifest was `6DA45047ABAB3F9AF2FB3A85987262D39F64CC70D45713E95C66A01060924F83`,
archive record `B562DE24BECA1BFDEA1FDC5B2F600634A6CC44983A2ADAA987746D000C9C5F0F`,
and original ZIP `ECBF5670933CAB4794592FB6DF9B665FA50443F20D066B3C735D70D8E01169DF`.
That cut added projected contact and compact prop selection as engine opt-ins. Compact
selection is a recorded NO-GO for the 500-microsecond gate and remains diagnostic.

The preceding partial-coverage pin used regular producer `50838161282.1`, source
`d74aae08c4d83840aebc87bc1b9578eb8ac0948c` (Groundwork #410), with immutable tag
`archive-groundwork-0.1.0-dev.50838161282.1-immutable-complete`.
Its original manifest was `C371A4AEC7778EAAD1E620E932B67ECCA471E7BAA1AB2B437402A9991CF7DD73`,
archive record `B73CC6E14533D595E0E0AE0C586BA370518551864BD36EBB60F610FE5AF8FD1D`,
and original ZIP `60056FAD8731AA4240765D474A2128641E209A2476EF316AE2502D1898697FC7`.
That cut added a supplementary six-affine-prefix-plane proof for foreground clear
depth. It did not establish universal resolution of the Sky P2 report.
The preceding raster-observation pin used regular producer `50820439890.1`, source
`ec389ccdb1e5d32ca5d643c79970b9e866aeacd9` (Groundwork #409), with immutable tag
`archive-groundwork-0.1.0-dev.50820439890.1-immutable-complete`.
Its original manifest was `343A092BF5A199E1BC11594DDF2C57B73710D0589313F4A1E22696361F600DBD`,
archive record `4186AF34EFF9425A26AE637295FD1DEC890BDD02069577D8A35E2D458D139B4B`,
and original ZIP `90CD8547F6D8D5DEDF4D2BA2134EA617D82B5163C309221E92630DB7EC6E3A15`.
That diagnostic-only cut exposed admitted raster rejection details through the
existing 138-field formatter; it did not itself fix Sky P2 or grant new qualification.
The preceding native-readiness pin used regular producer `50769061157.1`, source
`35ef5e8f90dc97e04108117b0225d25844d73c58` (Groundwork #405), with immutable tag
`archive-groundwork-0.1.0-dev.50769061157.1-immutable-complete`.
Its original manifest was `C252236997EA35E36CF08D60EB4EE4E6F2AD411EB4178E32C934EB7ACBBEAE9A`,
archive record `905558FB2A0D3CDF6B5767BD0A6F04E63E28D098B28CF40BCC247FC216D2DAB0`,
and original ZIP `08E57AC323850FF7A33F8C5F553E6447B1899E7CBF216E79BC7F9330C5B326DD`.
Exact-generation native readiness and bounded frame measurement retain their
health/deadline/cancellation and capture-scope guards.
The preceding frame-measurement pin used regular producer 50745919371 attempt 1,
source `3a61e59846fa55a598e09c95e4ba4ac0e96b61cb` (Groundwork #403).
Its immutable archive `archive-groundwork-0.1.0-dev.50745919371.1-immutable-complete`
retains original manifest `D5E2D484E2AACA5F798EFF59F01D030BCB66D9F419D272F233AE892019117EA1`,
record `783FDE40917E7DFCE2C812A11759D9B3AF73DE52BB8633C9364AD88CCF47613B`
and ZIP `20F9FCADA780D9C67203308A7463605B593033C7FA784D7D3A4A37E4885A0328`.
Its bounded default-off timing-ring measurements and explicit capture-scope metadata
remain source/binary/protocol bound; unbound rows grant no orbit credit. Physical
display, complete-route and performance qualification remain separate.
The rejected sleeper-index-copy experiment (#404) is not included. The source
contains #402 failure-only allocation diagnostics, which do not establish a cause fix
for the historical allocation failure below. ExactSlide, audio and optical previews
retain their existing limits and opt-ins. New-package builds, affected proofs and CI
are required; old binary, installed, gameplay or performance qualification does not
transfer. Manual Save/Continue, device/cave audio and full WP18 acceptance remain open.

The preceding prop-selection pin used the successful regular master push producer
[50700523500, attempt 2](https://github.com/DaveBeusing/Groundwork/actions/runs/50700523500/attempts/2),
source `b838deac71dd1f2cfd59d70e6b80c90df6df9784` (Groundwork #400).
Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.50700523500.2-immutable-complete)
holds fifteen assets verified byte-for-byte before and after publication.
Original manifest SHA-256:
`E59D2C7FB5ECC2B107692F01FEAB550BBE0FBC07E4F17DDB25C1E7B5ACA7AF3A`;
archive record `2EC4CC5CAB6F3328ACE1D8C96839DF60024D30A88844ABD27F6D6334F3C7244B`;
original artifact ZIP `935FF2EDB7F558B067A9B4EC973F9C14410B6E254509CA63A881679AC5F6F263`.
The LICENSE digest remains unchanged. This compatible cut adds the measured prop
selection scratch-copy removal while retaining ExactSlide, audio and celestial/fog
support. It remains an opt-in unqualified preview; no default or production activation.

[Attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/50700523500/attempts/1)
failed the unchanged zero-allocation walking assertion with 7,264 bytes. The cause
remains unresolved. One bounded reproduction of the original CI job passed all
293 selected tests on attempt 2 without changing its assertions or resource limits.
Later failure-only diagnostics in Groundwork #402 are not part of this package.
The successful reproduction does not establish a cause fix or universal zero warm
allocations. No earlier binary, gameplay, installed or performance qualification
transfers to this build. Actual Save/Continue, device/cave audio and full WP18
qualification remain open.

The preceding celestial/fog pin used original successful regular master push producer
[50696072816, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/50696072816),
source `b149c79263b881882e5654e985a39fa16a6a27f2`. Its complete
[immutable prerelease](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.50696072816.1-immutable-complete)
retains all fifteen assets, independently downloaded and byte-verified before
and after publication. Original manifest SHA-256:
`4517086F310F584FF3CDC953F1C3665805107BAA4B91D0E67EEB910063651BE0`;
archive record `1300ED39405B394470E1638847AAD58E1AF75447FCF875C4EB0E81BB5253A9DC`;
original artifact ZIP `4BD1053B343A6601BD0DDC1927E2DBB5A04D2C182F7B3F653F354EDFD5CA77F0`.
The source LICENSE retains SHA-256
`B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.
This compatible bundle includes celestial twilight (#392) and continuous
regional ground-fog blending (#398), while retaining the prior simulation,
ExactSlide and audio implementations. Its role is
`opt-in-unqualified-celestial-ground-fog-audio-walking-preview`;
`defaultActivation=false` and `productionQualified=false`. Previous binary,
interactive, installed and performance evidence stays bound to its original
source/package/runtime. The new consumer requires its own build and CI;
manual Save/Continue, device/cave audio and full WP18 qualification remain open.

The preceding reference pin used original successful regular master push producer
[50609350325, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/50609350325),
source `25f93b594fd95331d38c835a6e975836ef2c82f7`. The complete
[immutable prerelease](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.50609350325.1-immutable-complete)
holds all fifteen original assets. The CI artifact carries the twelve packages and
the manifest; the archived LICENSE is the source-commit file with the unchanged
SHA-256 `B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7`.
Original manifest SHA-256:
`67246E572C52C447CAF4CE26B57ADC833F2E42E1585717A1EC18BFFE526F544C`;
archive record `EF7D63238E648A57E4FD0E4352F364A15422D36AB0DF1F17C332E72CC5284369`;
original artifact ZIP `6F9CBBEEEB335B425FE9D789B557D22F60A49CD9EDAB09BD8E8D8FF6740F1C25`.
The archive record states the role `opt-in-unqualified-reference-measurement-preview`.
This bundle retains the previous pin's contents and adds bounded carved-cave density
and plan halos before sampling (Groundwork #211, #338), opt-in normal-cone rejection
for fixed orbital groups (Groundwork #212), plane-masked prop visibility with identical
selection (Groundwork #114), the exact-slide band r-skin fix (Groundwork #329) and a
cheaper bit-identical sphere sweep (Groundwork #116). WYU enables normal-cone rejection
only for the horizon arm through `WYU_ORBIT_NORMAL_CONE=1`
(see [installed reference batch](qualification/installed-reference-batch.md)); every
default stays unchanged. Native, installed, gameplay, performance and production
qualification remain open.

The preceding exact-slide pin used original successful regular master push producer
[50472941646, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/50472941646),
source `0292676324901ec6bb570ad2165aea4021908fbd`. The complete
[immutable prerelease](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.50472941646.1-immutable-complete)
holds all fifteen original assets. Original manifest SHA-256:
`C516F5AB7E0322CEA5011BCCF29CC179621ABABED5DB0A5BF7487F136C6AB063`;
archive record `B82A9CA61E4975AF285C4AE273DC39A841A229BDCC2F455962A8DF8E4087D658`;
original artifact ZIP `251BAD9F6330E1522BC174015D8F1D958A6748BB7602664A785B5CD42E9B0F7D`.
This bundle adds the opt-in `ExactSlide` walking policy (Groundwork #329) and the
local/sub-block density proofs before sampling (Groundwork #211, #338). WYU selects
`ExactSlide` only through `--preview-exact-walking` and the isolated `--walking-preview`
launcher; the ordinary default stays None. Native, installed, gameplay, performance and
production qualification remain open.

The preceding grazing-sky pin used original successful regular master push producer
[49685314805, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/49685314805),
source `f26e7dc2b43b9d772eda78a637278ef37c464a49`. The complete
[immutable prerelease](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.49685314805.1-immutable-complete)
is release 484137516. All fifteen assets passed draft and published byte round trips
and independent code/security provenance review. Original manifest SHA-256:
`B580EA549A4DC084A00DB6664C6977DF1A4735F2F51CE5BA0E4267E610E9CDD1`;
archive record `02B72B33886F0B07B1EC2A1AC8F0429CE2009726BB6ED7849FB8BA8125B54833`;
original artifact ZIP `ABE40A57361C0423542278E776FC746C62462D9359B6843443B2495A5D100D71`.
The twelve-module bundle adds conservative grazing-sky admission and its nine-outcome diagnostics,
retaining default-off foreground optical/fog APIs, prepared height metadata and the query-end contact correction,
retaining the first grazing-contact recovery, committed edit-base reuse,
and compatible opt-in visual APIs. It retains queue-independent audio suspension and the
renderer frame-slot wait fix. Audio and certified walking stay explicit opt-ins. Callback latency,
physical disconnect/listening, installed gameplay and production qualification remain open.
Prior Walking/Aurora/Inspector evidence stays bound to its original package.

The preceding charged-walking pin used original successful regular master push producer
[49172614095, attempt1](https://github.com/DaveBeusing/Groundwork/actions/runs/49172614095),
source `d6a9372b140aedd3b8ddf17b300d792146d95f0c`. Its complete
[immutable prerelease](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.49172614095.1-immutable-complete)
is published release480880555. All fourteen original assets passed draft and
published byte round trips plus independent code/security checks. Original manifest SHA-256:
`4B8496050C91383A37A5BAAB4C001C9651333934B7ED8176EF0380FB0191293B`;
archive record `032F9B93209EEF4685914E8B7C4BDA238A8BFC87BE62C3232F1CF7FBE1378506`;
original artifact ZIP `8E7114DFEE3D4ED8BC47C51B251925350F42C2C08A7EAF11EA9B8FD7FBBED0F0`.
The default remains None; ordinary Aurora walking still requires the existing
explicit `--preview-certified-walking` option. This successor includes charged
whole-motion and candidate-prefix support-direction proposals with unchanged
interval thresholds, Contact guards and caller limits. Source correctness and
local consumer checks do not qualify new-package gameplay, current-world
collision/edit/save-reload, installed play, performance or default activation.
Earlier UI and runtime evidence remains bound to its original66ef package.

The preceding explicit-walking pin used the original successful regular master push producer
[49160646986, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/49160646986),
source `66ef859c05c46a34493f7875d6b27bb15b204305`. Its complete
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.49160646986.1-immutable-complete)
is release 480797049, an immutable prerelease rather than Latest. All fourteen
assets passed draft and published byte round trips. Original manifest SHA-256:
`4F9C133A37D5DF8DB61DC546D2E693A74DDF8A365A0B82CA1B9414884286B79E`;
archive record `66174B0717D4393D3AA2D282E84BBF57E9C45BADB75F4AB1C68CC8C0B7C0E727`;
original artifact ZIP `3E2226E0387C54129596B2A3EA057B38AE7BB64CD31AF169529390BDFD5EBD6D`.
This package pin selects no walking policy: the public default remains None.
CertifiedHorizontalBlock is explicit opt-in; its blocked-only evidence grants no
lateral motion to the evidence fraction. Eight retained direction/context cases
remain BudgetExceeded. Runtime/gameplay/current-world, shipping stack-version
and headroom, installed/visual/playable and production/default activation gates
remain open. Earlier qualification is not transferred by this archive.

The preceding raster-observation pin used the original successful master producer
[49011693117, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/49011693117),
source `53db4718c84b9238aa609f7f01f5ae257f49052e`. Its complete
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.49011693117.1-immutable-complete)
is release 479743650, an immutable prerelease rather than Latest. All fourteen
original assets are byte-checked through draft and published download round trips;
the lightweight tag identifies the exact source. Original manifest SHA-256:
`67E400DBD0F639A7742F7DA8B8EB235438F45CBBCF5C79EA53BF2B4DC54F4116`;
archive record `D039DC2602575FA3483D08001A9F68D866D314A225D720557D4330CC4B464248`;
original artifact ZIP `3BF75E3F20AA35F186F85FB5898703F57A18AE7242E705A0C3FB0A2452D7BA51`.
It adds value-only actual zero-tile branch counts and replay operands from #327,
with unchanged admission predicates and guards. Observation storage is 744 bytes;
managed ResourceSnapshot grows from 1032 to 1776 bytes and four retained payload
copies add 2976 bytes, excluding object padding and caller copies. Earlier timing,
installed, visual and oracle qualifications do not transfer to this new layout.
The preceding certified-prop-bounds pin uses the original successful master producer
[49001946238, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/49001946238),
source `81839c7d30d032599d7d60f81906500501131d60`. Its complete
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.49001946238.1-immutable-complete)
was published on 12 December 2026 as release 479677541. All fourteen original
assets were independently byte-checked through the draft and published round trips;
the lightweight tag resolves to the exact source. The release is an immutable
prerelease, not Latest. Manifest SHA-256:
`8ED74FE9FC137BBF724B3858D960F6F9FED231CE29B6E391124380D89A6F4E17`;
archive record: `FE358A73F46BB324120B6D34AF1F787DB43AA24771E2F960D77FDC879330500C`.
The authenticated original artifact ZIP has SHA-256
`E68A0A12EE774EFDE4B425643CDD6E3DCC1AD2A8C2CE92239660F0ED5D4C7622`.

The preceding full-overlap diagnostic pin used the original successful master producer
[48992527714, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/48992527714),
source `d2a2768d928d733a51d249b7abfa3a446f1c39aa`. Its complete
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.48992527714.1-immutable-complete)
was published on 12 December 2026 as release 479603856, with all fourteen original
assets independently byte-checked before publication and after fresh published
roundtrip. The lightweight tag identifies that exact source. The release is an
immutable prerelease, not Latest. Manifest SHA-256:
`67A1C0C70296078DC27EAD49BAD40A6A45C005FE79DAC79CB0B9EBA98BE8B15F`;
archive record: `D840A9DA8CB86325C8C90FF28E378DE73CF5191D0034EF7D35D027182CCE81E7`.
The authenticated original artifact ZIP has SHA-256
`358CB0DF72B9624C993140CE917A700B539F1D877041CF3BFFA9B23FF5517054`.

Rebuild every consumer from source against this exact package. It includes the
integrated Night Sky preview and passive native orbital group/frame/Present capture
from Groundwork #301. See [capture and offline replay](native-orbit-capture.md).
Previously compiled consumers or source-overlay DLLs cannot be relabelled as this
candidate. SDK-generated portable and Windows-x64 locks must match original package
content hashes. External dependencies, source mapping and signature checks retain
their existing contracts. The installer requires SDK10.0.403 and runtime10.0.14;
a framework-dependent source smoke must record its actual runtime separately.

The package also includes the private reference-equality cold-start correction from Groundwork #304. See the [successor recovery checkpoint](qualification/successor-recovery-481686-2026-12-10.md) for exact live-C and diagnostic evidence.

It also includes fixed-reference Aurora from #305, prop alpha masks from #306 and authenticated bounded Volume-NoHit raster composition from #307/#308. WYU exposes the new capability through the explicit [playable Volume Aurora preview](volume-aurora-preview.md); the separate [fixed-reference preview](aurora-reference-preview.md) and Tree Cutout Preview remain available. General foreground/unbounded optical composition is not qualified. Actual optical orbital captures remain unsupported/incomplete. The additional revision-bound FP32 Oracle certificate still admits only c037e10/4580b3d; the new 81839c7 package is not implicitly admitted. Earlier capture/installer evidence retains its original source identity.

This is an unqualified preview successor. Current consumer build, capture replay,
native smoke and installer results are recorded with the delivered PR and exact
commit; none is inferred from the producer alone. Reuse accepted B availability
from WYU #141 and prior installer lifecycle evidence at their original identities.
Historical R09 failures, complete installed C/CPU/GPU/display qualification and
Groundwork #226/#214 activation remain open. No default changes.

This successor includes certified registered prop-bounds separation from
Groundwork #326. Both immutable registered LOD meshes supply the bounds; a strict
separation proof can supplement the existing precise-sphere overlap while the
opacity, compiled-profile, publication/version, fence and final-clearance guards
remain mandatory. Optional work is capped at 64 certificates per prop query;
missing, uncertain or exhausted proof retains refusal. This is neither a physical
collision classification nor complete-frame admission. Engine CPU/WARP/NVIDIA
evidence does not establish a playable WYU route or transfer earlier qualification.

The package retains the read-only exact finite actor-overlap observation from
Groundwork #324. The existing bounded `WYU_VOLUME_AURORA_ACTUAL` line supplements
`overlapModel` with explicitly available instance, packed-transform, coordinate,
publication/version and radius operands from the same observed frame/fence
snapshot. Invariant round-trip scalars and fixed-width packed-rotation hex preserve
those operands. Missing detail is explicit; camera-only changes do not consume the
32-line cap. This evidence does not establish a physical collision, a false
conservative bound, current-world authority or a successful optical admission.
No actor, opacity, publication, fence or optical admission guard is relaxed.
New actual Continue evidence is required; earlier playable, installed, performance
and Oracle evidence is not transferred to this package.

The preceding model-key-only diagnostic pin remains separate historical evidence:
`0.1.0-dev.48975902964.1`, source `c7bcb26b09387df668b7acb07af34e88add785b2`,
producer [48975902964, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/48975902964),
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.48975902964.1-immutable-complete),
release 479476240. Its manifest SHA-256 is
`172430634A79EE643648451506CC12008E74FFAB2F8C01268395C4585D7A60C6`,
archive-record SHA-256 `121EF046F0710E404E477AA75EFFFDC0DA4031BCDEC29ECF041435C8C5724F11`,
and original ZIP SHA-256 `57D43539F0DFFAA5A2FF9F611878201F90F694C6C68907076F3C75F6A6C98DC2`.
It supplied the registered model key from #320, not exact instance operands.
Earlier Continue observations and all qualification limits retain that identity.

The preceding incident-cell near-clearance pin remains separate historical evidence:
`0.1.0-dev.48902952054.1`, source `7d4b72bc10f380d04b539b48446f7b6e2b725a49`,
producer [48902952054, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/48902952054),
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.48902952054.1-immutable-complete),
release 479015858. Its manifest SHA-256 is
`AC65AE4AC69765191AC98EBCC6E327CE514D2200F90B5EEAF2D228551E5D6C5F`,
archive-record SHA-256 `42FF95B4962043BF47A40C682EC5079DCFCE4653FB791CCCFDEE73439A9D9961`,
and original ZIP SHA-256 `A69D32E7578B17D02D8F013D6F8BA47AFEFDD8D2665B1E7E71BD27A9D2267141`.
Earlier Continue, native, installer and interrupted UI results retain that identity.

The preceding precise-actor-bound pin remains separate historical evidence:
`0.1.0-dev.48886577579.1`, source `7c418173c9d12f7adeeae4114d6bd6aaee0316bf`,
producer [48886577579, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/48886577579),
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.48886577579.1-immutable-complete).
Its manifest SHA-256 is `180D0C91898BA23221CA8088637DA6F60010BD8ACAA76869C3C0166CC589B25C`,
archive-record SHA-256 `289F7B8404A74DA9D471F1D1C634F123391A81B8163EC44C942A60E8C0A94547`,
and original ZIP SHA-256 `F630F3AFA709D3C6348900D1348128C677152B2A1A9AD989C1D3A21859404CF4`.
Earlier consumer, installer and interrupted GUI results retain that original identity.

The preceding Actor-refusal diagnostic pin remains separate historical evidence:
`0.1.0-dev.48868181068.1`, source `0f8d1f010801b3dea7d1b3836545778a7f200b22`,
producer [48868181068, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/48868181068),
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.48868181068.1-immutable-complete).
Its manifest SHA-256 is `3ED314CC233CA596C9D3A5BD0E3E9F6384BF5568C02F28320A100B1E1E3DCC14`,
archive-record SHA-256 `0FFCE1BDCFA63C362195F59DA378461218BFB3F054ADCCB42A26EA5D11EA2C96`,
and original ZIP SHA-256 `4A47576082EF5D41B07ECCFD88410CD370B4C25F7FAC43CA9718BACFF6960EB0`.
Results at that revision retain their original identities.

The preceding serial-consumer pin remains separate historical evidence:
`0.1.0-dev.48846061942.1`, source `825b02d55015165f9e35a7806dbe7ac94b3599fe`,
producer [48846061942, attempt 1](https://github.com/DaveBeusing/Groundwork/actions/runs/48846061942),
[immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.48846061942.1-immutable-complete).
Its manifest SHA-256 is `285D8D8E476E4D8965D31E0D42B64250F07541D2341A573F9C394337D3741E35`,
archive-record SHA-256 `8E8615062861081175AB7DDD4806048CE642868D3F7445FC639DBB664438563F`,
and original ZIP SHA-256 `BDD3DB4BEC03DCD0EE86FD111E0C9EAE5679953F8CF42FE35AD70435D58C7281`.
Earlier consumer, UI, installer and archive results retain that exact identity.

## Serial loose-rock preview

The exact archive also includes Groundwork #302 and #307–#309. See the
[loose-rock preview](loose-rock-preview.md) for the explicit serial game route,
bounded checkpoint/replay proof and unchanged qualification limits. This pin does
not expand the c037e10/4580b3d orbital Oracle whitelist. Bounded optical NoHit
admission exists in the engine, but no general world-coverage or foreground
composition approval is inferred. This successor includes Groundwork #313 finite
actor bounds authenticated to the exact precise prop-position shader profiles and
#314 incident-cell near-clearance sampling. The latter uses outward rounding while
retaining strict-positive density, the complete fine-mesh inset and the 125-sample
cap; the validated native finite-raster profile adds a conservative outward 1/16 m
terrain-position reserve. Read-only Actor-refusal diagnostic detail from #310 is
retained. Six controlled native engine cases passed; actual saved-WYU visibility,
movement, Save/Continue and installer acceptance are recorded separately at the
delivered WYU snapshot and cannot be inferred from the producer alone. Actual
optical captures remain unsupported, the Oracle still admits only
c037e10/4580b3d, and default activation and runtime qualification remain unchanged.

## Twilight Preview installer

On Windows x64, run the Twilight Preview setup and open
**Worlds Yet Unseen Twilight Preview (Unqualified)** from Start. The shortcut opens the
New World selector with Twilight enabled for that process. Select Far Horizon with Up. Preview settings,
worlds and logs live under `%LOCALAPPDATA%\WorldsYetUnseen\TwilightPreview`.
The Preview has its own Windows installation identity and can run alongside
WYU Alpha. Launch WYU Alpha for the standard experience.

The setup is an unsigned, unqualified preview with a bundled .NET runtime.
Use the SHA-256 values supplied with the build to validate the setup and
installer manifest. Production qualification and the associated measurement
requirements are tracked in the [acceptance contract](dawn-twilight/final-acceptance.md).

To build it, use the verified consumer command below with .NET SDK `10.0.403`
and the verified Inno Setup compiler. Add
`-InstallerCompiler <path-to-ISCC.exe> -InstallerOutputDirectory <new-directory> -TwilightPreviewInstaller`.

On an interactive Windows x64 desktop, verify the setup against the supplied
manifest digest. The rehearsal requires a profile without an existing Twilight
Preview installation.

```powershell
./scripts/Test-OfflineInstaller.ps1 -InstallerDirectory $installerDirectory `
  -ExpectedManifestSha256 $approvedInstallerManifestHash -TwilightPreview
```

It checks the installed payload, Start shortcut, bundled runtime, repair,
installed Twilight sunrise/sunset checkpoints and uninstall.

## Offline alpha installer rehearsal

The installer build requires .NET SDK `10.0.403` and ISCC from the
reviewed [Inno Setup 6.7.3 distribution](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_3).
Verify the compiler download signature and SHA-256
`9C73C3BAE7ED48D44112A0F48E66742C00090BDB5BEF71D9D3C056C66E97B732`
before installing the build tool. The verified consumer gate below
accepts `-InstallerCompiler <path-to-ISCC.exe> -InstallerOutputDirectory <new-directory>`.
It builds from a clean checkout, uses the separate Windows x64 locks
and produces a self-contained setup executable and installer manifest.

Run the rehearsal on an interactive Windows 11 x64 desktop with an
unelevated account and a profile without an existing WYU Alpha install.
Supply the approved manifest hash independently of the installer folder.

```powershell
./scripts/Test-OfflineInstaller.ps1 -InstallerDirectory $installerDirectory `
  -ExpectedManifestSha256 $approvedInstallerManifestHash
```

The script verifies installed hashes, starts the app from its Start menu
shortcut, checks that it loaded the bundled runtime, repairs a missing
program file by reinstalling, then uninstalls and checks test data hashes.
Enable the PlanetPlaytest switch for the [WP11 installed route](wp11-installed-playtest.md).
The WP10 alpha accepts an unsigned installer. The fresh Windows 11 offline
run remains an open follow-up in the Groundwork handover.

Download the archive to a new temporary directory and run the verification
gate from the WYU repository root.

```powershell
$archive = Join-Path ([IO.Path]::GetTempPath()) ('wyu-archive-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $archive | Out-Null
gh release download archive-groundwork-0.1.0-dev.49001946238.1-immutable-complete `
  --repo DaveBeusing/Groundwork --dir $archive
if ($LASTEXITCODE -ne 0) { throw 'Groundwork archive download failed.' }
./scripts/Test-VerifiedGroundworkConsumer.ps1 -ArtifactDirectory $archive `
  -ExpectedManifestSha256 8ED74FE9FC137BBF724B3858D960F6F9FED231CE29B6E391124380D89A6F4E17 `
  -ExpectedSourceCommit 81839c7d30d032599d7d60f81906500501131d60 `
  -ExpectedVersion 0.1.0-dev.49001946238.1
```

The gate checks package provenance, stages a temporary external NuGet feed,
restores in locked mode with a fresh cache, builds in Release, and runs
headless startup/shutdown and controlled-fault smoke cases. Add `-WindowSmoke`
on an interactive Windows desktop to open and close a real window under the
same gate. Add `-D3D12Smoke` to verify hardware adapter selection, first
cube presentation and native window close. The D3D12 smoke requests Debug
Layer and DRED. Windows Graphics Tools enables the debug layer and live-object
report. Start the cube interactively with `--d3d12` and close the window to
stop. Starting without an argument opens the WP10 alpha sidebar.

Run `--planet` for the WP08 walking route. Use WASD to walk, left/right
arrows to turn and Esc to exit. The title bar points to the turnaround
at 145° and then back to the 35° starting point. It also shows whether
the route is waiting for terrain coverage. This mode uses a fresh session.
Add `-PlanetSmoke` to the verified consumer command to drive both legs
on NVIDIA with Debug Layer and DRED and verify native shutdown.

Run `--flight [slot-directory]` for the guided WP09 mission. Space starts
the flight and Esc closes the session. The default slot is the WP09
directory under local application data. The host saves the grounded craft
before departure and after touchdown and restores the landed checkpoint
on the next launch. In the near view the landing site is marked directly
on the terrain by an amber diamond with a dark outline. Add `-FlightSmoke`
to the verified consumer command to
fly the mission twice on NVIDIA with Debug Layer and DRED. Each run uses a
fresh slot and a separate reload process. The gate compares the mission
trace, landed pose and edit overlay across processes.

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --d3d12
```

For archive provenance and CI verification, see [the package handover](../scripts/README.md).

Launch with `--terrain` to view two adjacent voxel chunks. The camera shows the
shared boundary up close so you can see the edit. Press **T** to remove the
boundary voxel and press it again to restore the voxel. Escape or native window
close stops the host.

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --terrain
```

Add `-TerrainSmoke` to the verified consumer command on an interactive Windows
desktop with Graphics Tools installed. The smoke exercises voxel removal and
restoration, rejection of stale geometry generations, native close and a clean
D3D12 live-object report. For WP04 qualification, check the adapter diagnostics
for NVIDIA hardware with an active Debug Layer and DRED.

## WP05 walkable region

Launch the WP05 region and use **W/S** to move forward or back, **A/D** to
strafe, and **Left/Right** to turn. Escape or native window close stops the
host.

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --walkable
```

Add `-WalkableSmoke` to the verified consumer command on an interactive
Windows desktop with an NVIDIA D3D12 adapter and Windows Graphics Tools
installed. This runs `--walkable-smoke`, which enables Debug Layer and DRED
and drives the 914-tick fixed route from seed `0x57505535`, generator version
`1`. The route reports its checkpoints, waits for terrain presentation
at each chunk transition, checks wall contact and return, and closes the
native window. Each readiness hold has a 10-second watchdog, and the
host route smoke has a 120-second timeout. Check the adapter diagnostics
for NVIDIA hardware, active Debug Layer and DRED, and a clean live-object
report after shutdown.

See the [Groundwork WP05 route contract](https://github.com/DaveBeusing/Groundwork/blob/269ab9e1128c15f5764f0dded499e8e02db4110c/docs/architecture/wp05-walkable-region-contract.md)
for the fixed checkpoints and resource limits.

## WP06 save and resume

Launch the walkable region with save and resume enabled. The optional path
selects a save slot directory.

```powershell
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --save-world
```

Press **T** to toggle the boundary voxel in the test terrain and **F5** to save.
On restart, use the same slot directory to resume the last committed terrain,
player pose, and inventory.

Add `-SaveSmoke` to the verified consumer command to exercise interrupted
writes on Windows. The headless smoke kills the writer process after the
pending save has been flushed and checks that a fresh process can still
load the last committed terrain edit, player pose, and inventory.

## WP10 alpha entry

Launch the client without arguments. Use the arrow keys and Enter in the
left sidebar. Esc toggles the sidebar at startup and opens or closes
the pause menu during the rescue and flight. F1 toggles the performance
panel at the top left. It shows observed presentation FPS, GC collection
counts and heap size, and replaced or skipped frames. **Controls**
replays the introduction. Enter advances
each page and Esc skips it. In **Settings**, Left and Right edit the
selected value. Reset stages the defaults, Apply saves them, and Cancel
or Esc discards the draft.

**Brightness** scales the exposure of planet worlds from 50 to 200 percent. It starts
when you next open a world and does not change the time of day, the weather or the
save. `WYU_SCENE_EXPOSURE` takes precedence. The rescue mission does not use it.

**Autosave** saves planet worlds every five minutes beside the manual save. It is on by default.
See [terrain edits and checkpoints](wp11-volume-save.md#autosave).

**Sky and hills** opens a page with the preview effects. All are off by default:

| Setting | Values | Same as the start option |
| --- | --- | --- |
| Night sky | Off, Stars, Stars and aurora | `--volume-aurora` (Stars: with `--preview-activity 0`) |
| Clouds | Off, Low, High, Layers | `--preview-clouds` (Low: with `--preview-cloud-shape-only`; Layers: with `--preview-cloud-layers`) |
| Ground fog | Off, On | `--preview-ground-fog` |
| Distant hills | Off, On | `--preview-distant-terrain` |
| Tree and rock shadows | Off, On | `--preview-prop-shadows` |
| Rain | Off, On | `--preview-rain` (needs `--preview-cloud-layers`) |

The same page switches the [sea](summit-sea.md#water) of Summit Sea worlds, which is on by default, and its waves, which are off. Both act at once.

Any effect also shows the stars. The effects need a Far Horizon world (**New Far
Horizon World** in the world selector) and start when you next open one, because
the renderer selects them at startup. Other world types open unchanged. In a
running world the page shows what is active, or why the effects are not drawn.
They change only what you see and hear: the world clock, weather, saves and collision rules
stay the same. Start options take precedence over the saved choice.

Settings live in `%LOCALAPPDATA%\WorldsYetUnseen\Alpha\settings.json`.
An invalid value only loses its own setting. A file that cannot be read
is kept when the client starts with defaults. Applying settings saves the rejected file beside the new one for diagnosis.
Run `scripts/Test-AlphaFirstRun.ps1 -Client <path-to-client-exe>` from an
interactive Windows desktop to exercise the menu with isolated data.

After activating the rescue beacon, press Enter to save the rescue
checkpoint and open the guided flight at the planetary pad. Press Space
to launch. Follow the amber pad on approach and wait for **Mission
complete** after touchdown. Continue returns to the saved construction
before the signal, or to the flight after the signal. Once touchdown is
saved, Continue restores the completed mission.

Run `scripts/Test-AlphaMission.ps1 -Client <path-to-client-exe>` on an
interactive D3D12-capable Windows desktop. It seeds a partially built
beacon in an isolated slot, saves and resumes through the menu, completes
the guided orbit, and compares the saved and restored landing.

Startup and Direct3D 12 failures show a Windows dialog with the local
log location when the record was saved. Logs live under
`%LOCALAPPDATA%\WorldsYetUnseen\Logs`. WYU keeps the current and previous
log, up to 64 KiB each. Records include the build, process and mission or
loading phase. Closing the window during a save load cancels the load
and waits for the owned work to settle.

From an interactive Windows desktop, run
`scripts/Test-AlphaDiagnostics.ps1 -Client <path-to-client-exe> -ExpectedCommit <build-commit>`
to check both dialogs, rotation and native close during a controlled load.

## Session menu

During surface play in a Planet world or Free Test World, and during the
rescue mission, press **Esc** to pause and release mouse look. Use **Up/Down**
and **Enter** to select **Resume**, **Save**, **Settings**, **Controls**, **Leave**,
or **Save and Leave**.
**Settings** offers the same options as the start menu: window size or full screen, mouse
sensitivity and inversion, volumes, mute, brightness, and sky and hills. **Apply** saves
them and uses them at once, without leaving the world. Only brightness, sky and hills
wait until you next open a world. If the window or the file cannot be
changed, the previous settings stay in use. Sessions without a settings directory
apply changes until you leave. The game draws in physical pixels of the display.
In windows larger than 1920x1080 pixels, the world is drawn with at most that many
pixels and enlarged. Texts and menus keep the full resolution.
Window sizes, texts and mouse movement follow the Windows display scale: 1280x720 is a
window of 1920x1080 pixels at 150 %. **Full screen** comes after the largest window size. It
covers the whole monitor without a frame, starts again with the game and follows the window to
another monitor. **Controls** lists the keys that work in the current
session. **Esc** returns from both pages to the pause menu.
**Leave** asks for confirmation when progress may be unsaved. **Save and Leave**
exits after its requested checkpoint is confirmed. A failed or uncertain save
keeps the session open and displays the available recovery action. While a save
is in progress, **Esc** can cancel the pending decision to leave. An admitted
write may still finish.

Closing the native window ends the session through the existing shutdown flow.
It does not request a save or show the in-game confirmation, and already-owned
operations are settled during shutdown. Airborne controls remain separate.

## WP07 rescue beacon

Launch the Windows client without arguments or use `--prototype`. The
window title displays the start menu, with **New Game** for an empty slot
or **Continue** for a valid checkpoint. Navigate with **Up/Down** and
**Enter**. During play, the title shows the objective, stone, deposit
count and the action in focus. Use **WASD** to move, the **mouse** to aim,
**E** to interact and **Esc** to pause or resume. The arrows also aim during
play and navigate menus while paused. Pause or switch away from the window
to release mouse look.

Follow the directions to the three deposits and mine each one. After the
last deposit, **Next: build at cyan pad** gives the direction and distance
back to the build site. Aim at the floating diamond near the cyan posts.
When the prompt appears, press **E** for each of the
foundation, mast and signal head. Aim at the same diamond and press **E**
when the prompt changes to **send rescue signal**.
Use **Save** in the pause menu and wait for the confirmed generation.
**Continue** restores your position, inventory, mined terrain, built
modules and signal state. The default slot is
`%LOCALAPPDATA%\WorldsYetUnseen\WP07`. To test with an independent local
NTFS directory, launch with `--prototype [slot-directory]`.

On an interactive Windows desktop, add `-PrototypeSmoke` to the verified
consumer command. It enables the D3D12 Debug Layer and DRED, drives the
fixed route to the signal and verifies the native window and GPU shutdown.
The smoke submits a frame every second simulation tick to stay within
the provider's bounded diagnostic message buffer.
The route checks blocked actions outside reach and behind the built mast,
the occupied foundation socket, and seam geometry and collision before
mining, after replacement and after unload and reload.

Add `-PrototypeSaveSmoke` for the headless WP07 checkpoint suite. It
terminates Windows writers before and after atomic publication, then uses
fresh processes to verify the mining, construction and completed objective
checkpoints. The verified-consumer CI runs this suite.

### Test world palette

Keep ordinary terrain matte, with brighter top faces and darker side
faces so the shape reads from eye height. Use warm gold for every mineable
deposit and reserve cool cyan for the pad posts. The built beacon uses
distinct module colors so the player can see what was installed.

Use the same palette in every test seed. Pair each accent with a silhouette,
an in-range interaction prompt or both. Deposits protrude above the ground,
the pad has two posts, and the beacon grows upward one module at a time.
Test new colors from the reference spawn and from a close oblique angle.
The scripted route checks that the highlighted seam face disappears when
its deposit is mined.

Fresh modular-craft proof reports identify the current verified consumer package,
source and manifest. CI checks the emitted JSON against the same approved tuple
used for the locked build through `scripts/Confirm-CraftProofProvenance.ps1`;
a stale or malformed report fails the consumer check. Updating a package pin
must also update the report tuple. Frozen pilot reports retain their original
identities; a fresh report does not transfer installed qualification.

## Development validation and qualification

For ordinary work follow the [risk-based development policy](../AGENTS.md): reuse the approved immutable engine package when unchanged, build affected projects in the intended configuration, and run targeted tests or an applicable smoke. Use already-built outputs for further checks and accept equivalent successful CI evidence instead of repeating it locally. Batch coherent engine pins and keep required package identities, locks and provenance checks. Complete bootstrap, installed reference and lifecycle qualification are reserved for the applicable milestone, release or relevant contract change. Historical candidate records remain bound to their original inputs.

## Historical native-readiness cohort — 21 December 2026

The preceding native-readiness consumer pinned regular master producer `50769061157.1`, engine source `35ef5e8f90dc97e04108117b0225d25844d73c58`, via `archive-groundwork-0.1.0-dev.50769061157.1-immutable-complete`. Original manifest SHA256: `C252236997EA35E36CF08D60EB4EE4E6F2AD411EB4178E32C934EB7ACBBEAE9A`; archive-record SHA256: `905558FB2A0D3CDF6B5767BD0A6F04E63E28D098B28CF40BCC247FC216D2DAB0`.

This cohort includes Groundwork #405 exact-generation native-readiness notification. Notification confers no publication authority; consumer health, deadline and cancellation checks remain required. It retains the frame-measurement, optical, audio and bounded walking capabilities. Historical allocation failures and the rejected #404 copy experiment retain their original scope; no old binary qualification or measured performance improvement transfers. Regular package verification, fresh locks, affected build/proofs and required consumer CI remain mandatory. Actual Continue/Walking, physical audio/device, installed and reference qualification remain separate gates.
