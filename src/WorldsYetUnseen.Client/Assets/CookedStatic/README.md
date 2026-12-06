# Cooked static geometry fixtures

These resources were regenerated with the strict Groundwork cooker from commit `4e133951e73e05cbc353727c95d53ae0663d0c28`, using SDK 10.0.403 and the reviewed SharpGLTF.Core 1.0.7 parser. [provenance.json](provenance.json) records the generated GLB hashes, original and cooked geometry hashes, complete output hashes, fixture-generator hash and every tool binary/configuration hash. Per-fixture manifests retain source identity, license and the versioned cooked-file dependency graph.

The fixture generator writes glTF POSITION min/max from the actual normalized WORB vertices. It wraps the existing authoring-verified geometry, preserving the original pivot and indices. The Boulder authoring sources and licenses remain in [the OrbitDemo manifest](../OrbitDemo/manifest.json). The construction fixture is the existing original 25 cm block, generated without external content.

| Fixture | Triangles | Preserved WORB SHA-256 |
| --- | ---: | --- |
| Boulder 01 LOD0 | 2,496 | `c44605fce6fad2f71c8096763ad6222fe40f82e31aeb23edf88210d185b8f948` |
| Boulder 01 LOD1 | 496 | `ab9c68d6097c319b8ba103c6f20bdea9766d06d6ad169ce6450f1528a4033192` |
| Construction block | 12 | `248cf4e0afa3461577b0bef84ce61e4b4f567b28d76b2a3e1d86efe8d8b9cae6` |

Reproduce from a new work directory, with the verified Groundwork cooker executable:

```powershell
python scripts/Test-StaticGlbBoulderCompatibility.py <StaticGlbCooker.exe> <new-work-directory> --embed <new-resource-staging-directory>
```

The script cooks all three fixtures twice in separate clean roots, compares every output file and verifies exact legacy geometry bytes before staging. Copy the staged resources only after those checks pass. The runtime embeds cooked resources and does not load GLB source or the parser. The existing prop path uses positions, indices and vertex colors; these geometry fixtures do not establish PBR prop texturing, installed visual acceptance or WP16 performance qualification.
