"""Summarize frozen experiment outputs; no model or network calls."""
import collections, json, pathlib, statistics
from iteration_study import OUT, ROOT, quality

rows = []
for iteration in [1,2,3,4,5,6,8]:
    path=OUT/f'iteration-{iteration}-full.jsonl'
    data=[json.loads(line) for line in path.read_text(encoding='utf-8').splitlines()]
    generated=[r for r in data if r['source']=='generated']
    passes=sum(bool(r['constraints']) and (r['category']!='list' or 'tomorrow' in r['actual'].lower()) for r in generated)
    rows.append(dict(iteration=iteration,passed=passes,median=statistics.median(r['seconds'] for r in generated),errors=sum(bool(r['error']) for r in data)))
selected=[json.loads(line) for line in (OUT/'iteration-8-full.jsonl').read_text(encoding='utf-8').splitlines()]
additional=[json.loads(line) for line in (OUT/'final-additional.jsonl').read_text(encoding='utf-8').splitlines()]
combined=selected+additional
assert len(combined)==750 and len({r['id'] for r in combined})==750
summary={}
for source in sorted({r['source'] for r in combined}):
    data=[r for r in combined if r['source']==source]
    summary[source]=dict(count=len(data),token_f1=statistics.mean(r['f1'] for r in data),median_seconds=statistics.median(r['seconds'] for r in data),errors=sum(bool(r['error']) for r in data))
(OUT/'combined-results.json').write_text(json.dumps(dict(iterations=rows,selected=summary),indent=2),encoding='utf-8')
text='''# Local formatter iteration study — 5 December 2026

Six trials plus one additional fix for a regression, using the shipped Qwen2.5 1.5B Instruct Q4_K_M model. No weights were trained. Each trial ran the same 300 generated inputs, 20 public cleanup validation examples and 30 V3 cases. The selected candidate then ran the remaining 80 cleanup examples, 270 V3 cases and 50 JFLEG examples: 750 unique inputs for the selected candidate, and 2,850 requests across the main trials and final extension.

## Trial results

These are automated constraint checks, **not semantic accuracy or 0–2 grades**. They check selected required terms, replaced numbers, three bullet rows for lists, absence of bullets in narratives, and question punctuation. They cannot prove complete meaning preservation. The generated set contains six templates with 50 parameter variations each; it is a development regression set, not 300 independent natural utterances.

| Trial | Change | Generated checks passed /300 | Median seconds | Request errors /350 |
|---|---|---:|---:|---:|
'''
names=['Baseline','Correction rules','Perspective plus inline examples','Short instruction plus two chat demonstrations','Five demonstrations including lists, questions and numbers','Stronger list rules and reordered demonstrations','Extra fix: preserve shared introductory context']
for row,name in zip(rows,names):
    label='6 refinement (internal ID 8)' if row['iteration']==8 else str(row['iteration'])
    text+=f"| {label} | {name} | {row['passed']} | {row['median']:.2f} | {row['errors']} |\n"
text+='''
The first list check missed the word “tomorrow.” This was corrected and all saved trials were rescored consistently without changing their generated outputs. Trial 6 originally appeared to pass 284 cases; the corrected score is 239. The extra trial corrects the introduction-preservation demonstration and passes 296. Its remaining four generated failures include two dropped recipients, one unresolved quantity correction and one question changed into a statement.

## Broader selected-candidate evaluation

| Source | Cases | Token multiset F1 | Warm median seconds | Request errors |
|---|---:|---:|---:|---:|
'''
for source,s in summary.items():
    text+=f"| {source} | {s['count']} | {s['token_f1']:.3f} | {s['median_seconds']:.2f} | {s['errors']} |\n"
text+='''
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
'''
(ROOT/'tests/ITERATION_REPORT.md').write_text(text,encoding='utf-8')
print(json.dumps(dict(iterations=rows,selected=summary),indent=2))
