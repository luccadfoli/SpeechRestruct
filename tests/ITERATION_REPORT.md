# Local formatter iteration study — 5 December 2026

Six trials plus one additional fix for a regression, using the shipped Qwen2.5 1.5B Instruct Q4_K_M model. No weights were trained. Each trial ran the same 300 generated inputs, 20 public cleanup validation examples and 30 V3 cases. The selected candidate then ran the remaining 80 cleanup examples, 270 V3 cases and 50 JFLEG examples: 750 unique inputs for the selected candidate, and 2,850 requests across the main trials and final extension.

## Trial results

These are automated constraint checks, **not semantic accuracy or 0–2 grades**. They check selected required terms, replaced numbers, three bullet rows for lists, absence of bullets in narratives, and question punctuation. They cannot prove complete meaning preservation. The generated set contains six templates with 50 parameter variations each; it is a development regression set, not 300 independent natural utterances.

| Trial | Change | Generated checks passed /300 | Median seconds | Request errors /350 |
|---|---|---:|---:|---:|
| 1 | Baseline | 166 | 0.77 | 0 |
| 2 | Correction rules | 158 | 0.75 | 0 |
| 3 | Perspective plus inline examples | 149 | 0.74 | 0 |
| 4 | Short instruction plus two chat demonstrations | 163 | 0.68 | 0 |
| 5 | Five demonstrations including lists, questions and numbers | 248 | 0.76 | 0 |
| 6 | Stronger list rules and reordered demonstrations | 239 | 0.78 | 0 |
| 6 refinement (internal ID 8) | Extra fix: preserve shared introductory context | 296 | 0.79 | 0 |

The first list check missed the word “tomorrow.” This was corrected and all saved trials were rescored consistently without changing their generated outputs. Trial 6 originally appeared to pass 284 cases; the corrected score is 239. The extra trial corrects the introduction-preservation demonstration and passes 296. Its remaining four generated failures include two dropped recipients, one unresolved quantity correction and one question changed into a statement.

## Broader selected-candidate evaluation

| Source | Cases | Token multiset F1 | Warm median seconds | Request errors |
|---|---:|---:|---:|---:|
| V3 | 300 | 0.802 | 1.43 | 0 |
| generated | 300 | 0.973 | 0.79 | 0 |
| huggingface-validation | 100 | 0.857 | 0.80 | 0 |
| jfleg-test | 50 | 0.837 | 1.15 | 0 |

Token F1 measures reference overlap, not correctness: retaining the wrong fact can still earn a high value. JFLEG is scored against its first reference for this diagnostic, not with the standard GLEU metric; these are not leaderboard scores. Generated list references were amended to include the introduction, so their saved original F1 values are not comparable across the amendment. Use their corrected constraint counts above.

The full original V3 rerun reproduced all 300 old outputs, retaining its previous manually reviewed 309/600 = 1.03/2 score. The selected candidate was run on all 300 V3 cases, but only a 30-case stratified spot sample was manually graded: **30/60 = 1.00/2**, versus 32/60 in the older review of those same cases. This is not evidence of overall V3 improvement. There is no new full-corpus manual 0–2 score.

Known hard failures remain: delayed corrections, recipient and quantity swaps, literal identifier corrections, target versus limit distinctions, mixed-language preservation, and missing constraints. The selected prompt improves common generated lists and simple corrections but does not establish reliable performance on complex speech.

## Method and limitations

- CPU inference, 4 threads, no GPU layers, 4,096-token context, temperature 0, 1,400 output tokens; same bundled weights across all trials. Warm session timings exclude microphone capture and speech recognition and are not end-to-end dictation latency.
- Only raw input text is sent to the model. Expected references and evaluation constraints stay in the evaluation process. No benchmark answers are embedded in the production examples; examples were authored separately.
- Trials were adapted after inspecting development failures. Repeated generated, V3 and public validation examples are therefore regression evidence, not untouched held-out evidence. Final additional cases were frozen before testing and did not inform further changes.
- No external AI account was used to generate or grade cases. Raw external datasets and private benchmarks remain under ignored `.local/six-iterations`, not Git.
- The Python experiment isolates model editing. A compiled C# parity check separately verifies the app prompt/messages and representative formatter outputs. It does not test live microphone accuracy, every destination app, or a real Ollama server.
- Source and compiled preview were updated. The existing GitHub installer/release is not rebuilt or uploaded by this study.

## Recommendation

Benchmark a stronger 3–4B instruction model next on independent speech transcripts before investing in fine-tuning. A specialist small model could help later, but needs high-quality training pairs, duplicate/template-family separation, independent validation and tests, and a post-quantization evaluation. Do not train on V1–V3 or this regression set. Fine-tuning is a behavior optimization; it does not itself make an unchanged model architecture faster.

## Artifacts and reproduction

`tests/iteration_study.py` freezes generated inputs and uses locally saved V3 and external fixtures, runs the local bundled server, saves each prompt/message sequence, and records every response/error/latency as JSONL. Run it with trial IDs 1–6, then 8 for the regression refinement, and `7 8` for the final extension. These commands require the downloaded fixtures under `.local/six-iterations` and the private V3 fixture under `.local/v3-current-qwen`; they do not download private data. `tests/summarize_iteration_study.py` rebuilds this report from completed artifacts.

All raw output files, prompts, summaries, the corrected check totals and the manual spot review are in `.local/six-iterations`. They are retained for inspection. Use the saved prompt/message files when reproducing a particular historical trial; the development script changed between trials in response to failures.

External evaluation sources: [Sotto transcript cleanup](https://huggingface.co/datasets/juanquivilla/sotto-transcript-cleanup) (first 100 validation rows) and [JFLEG](https://huggingface.co/datasets/jhu-clsp/jfleg) (first 50 test rows). JFLEG targets fluency and grammatical editing rather than speech corrections; results are reported separately.
