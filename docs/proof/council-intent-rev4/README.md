---
id: proof-council-intent-rev4
title: "A rounded foil passes geometry and exceeds the current council reply format"
type: proof-pack
status: in-review
owner: "@timianmalloo"
tags: [council, foildsl, proof]
links:
  - { to: forensic-review-rev4, rel: relates-to }
  - { to: design-wing-candidate-tip-and-taper, rel: relates-to }
  - { to: adr-foildsl-authority, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  A Windows ARM64 replay isolates the soft taper mapping from the geometry engine and tests a 2 mm leading corner against the current reply validator.
review-suggested: []
---

# Can the language describe this tip?

**Yes.** On Windows ARM64 at `b3f41186`, a leading corner of 2 mm certified on a wing below the strict 20% taper limit. The existing council strategy validator separately refused both attempted fields. No internet model, saved project, GUI or solver was involved.

## Reproduce from the repository root

```sh
dotnet run -c Release --file docs/proof/council-intent-rev4/Replay.cs
```

[Replay.cs](Replay.cs) uses the repository's .NET SDK and Analysis project. It embeds only the two short tip and taper examples. For full prompts, add `-- first.txt revised.txt` with one pasted brief per UTF-8 file. Keep private replay files and logs outside tracked paths. The program prints the extractor's summaries.

**Verified.** Both full pasted texts from the Claude exchange were replayed separately, without the chat wrappers. Each matched its sanitized string exactly (1,950 and 1,889 .NET string units). The default short examples also reproduced the following results. The extractor mapped “less than 20%” to a soft upper bound of 0.2 with weight 0.85. Only its taper value and the source text were passed through. Other fields were deliberately held constant at surf, 90 kg rider, 8 kg kit, 10/15/20 kn, 0.94 m span and 0.08 m² area. This isolates the mapping. It does not reproduce Studio's inferred operating conditions.

| Offline family | Tip / root from candidate record | Outline corners | Thickness cap |
|---|---|---|---|
| SweptInflectedSurf | 20.0% | Sharp | Open |
| MoustacheSurf | 20.0% | Sharp | Open |
| Tapered | 20.8% | Sharp | Open |
| Elliptical | 19.6% | Sharp | Open |

Both wordings yielded the same four source hashes. The one below 20% had no corner. In that candidate's metre-based FoilDSL 4.3 planform the probe inserted `corners { leading 0.002 }`. The source parsed, the surface hash changed, geometry returned `Certified`, and `TipCornerState.Of` reported 2 mm leading radius. Corner chord / root was 19.6000% and flat edge / root was 18.7768%. The larger passes the [proposed two-measure test](../../design/wing-candidate-tip-and-taper.md). The cap remained open.

The two minimal JSON probes test the **first refusal**. They contain the discriminator and either `tipStyle` or the changed source as `foilDsl`. The results were `extra-field:tipStyle` and `extra-field:foilDsl`. These objects omit other required fields. The refusal occurs before those checks (`AssistantValidators.cs:1729–1743`). No claim is made about a provider's output or whether an otherwise complete reply would pass every other check.

**Interpretation.** This counterexample disproves a grammar limitation for those two requests on one shape. It establishes no speed, drag, stability, manufacturability, general grammar coverage or model success rate. A new implementation should keep this geometry control and add full response and provider tests.
