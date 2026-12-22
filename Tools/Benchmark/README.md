# Benchmark against VContainer

## Run

1. Create `Assets/_Bench` with `Bench.cs`, `VcSetup.cs`, a copy of VContainer's `Runtime` folder and an asmdef named
   `RD.Bench` that references `RD.DependencyInjection` and `VContainer`.
2. For the generator run, add `VContainer.SourceGenerator.dll` (label `RoslynAnalyzer`) to the same folder.
3. Put `Bench` on an object in an otherwise empty scene and build a Windows IL2CPP release player.
4. Run it with `-batchmode -nographics -logFile bench.log` and read the `ROW` lines:
   name, RD ns, VContainer ns, RD bytes, VContainer bytes.
5. Delete `Assets/_Bench`.

## Results, 2026-12-22

Windows 11, Ryzen 7 5800X, Unity 6000.0.85f2, IL2CPP release, VContainer 1.20.0. Median of 9 runs; time ranges
cover two launches. Absolute times include a delegate call; compare the columns, not the numbers.

| Operation | RD ns | VContainer, reflection ns | VContainer, generator ns | Bytes: RD / VC / VC generator |
|---|---|---|---|---|
| Cached Singleton | 213–252 | 140–143 | 152–181 | 0 / 0 / 0 |
| Cached Scoped | 211–273 | 242–265 | 223–251 | 0 / 0 / 0 |
| Transient, no dependencies | 927–1176 | 541–689 | 143–144 | 80 / 80 / 32 |
| Transient, 3 dependencies | 1696–1798 | 1496–1711 | 623–727 | 96 / 32 / 32 |
| Transient graph, 7 objects | 6598–7630 | 5110–6134 | 923–1042 | 608 / 416 / 224 |
| Collection of 3 | 872–1300 | 1414–1487 | 1481–1729 | 112 / 112 / 112 |
| Empty child scope | 1558–1647 | 5299–5358 | 6188–7163 | 1339 / 2596 / 2596 |
| Child scope, 3 registrations | 34677–45305 | 15701–16912 | 13501–18601 | 8311 / 5360 / 5315 |

## After the optimizations (shared reflection cache, reused argument buffers, cheaper alive checks)

Same machine, two launches, reflection only. The table above is the "before" state.

| Operation | RD ns | VContainer ns | Bytes: RD / VC |
|---|---|---|---|
| Cached Singleton | 259–327 | 158–199 | 0 / 0 |
| Cached Scoped | 237–325 | 224–344 | 0 / 0 |
| Transient, no dependencies | 945–1138 | 540–763 | 80 / 80 |
| Transient, 3 dependencies | 1944–2468 | 1608–2012 | 32 / 32 |
| Transient graph, 7 objects | 6526–6880 | 5250–5552 | 416 / 416 |
| Collection of 3 | 790–1042 | 1404–2061 | 112 / 112 |
| Empty child scope | 1529–1693 | 5175–6352 | 1339 / 2596 |
| Child scope, 3 registrations | 21872–24176 | 16438–17267 | 6672 / 5360 |
