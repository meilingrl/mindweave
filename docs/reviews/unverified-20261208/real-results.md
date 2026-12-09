# Real-service checks: the results, 2026-12-09

One row per item and step, in the order the steps ran ([real-plan.md](real-plan.md)). Costs are in
[real-ledger.md](real-ledger.md); each step's console output, with keys removed, is in `real-output/`.

| Id | Step | Profile | Result (passed / failed / mixed) | What was seen | Output file |
| --- | --- | --- | --- | --- | --- |
| model-1 | 1 | default | passed | Long answer (1,100 chars): Waiting 2.3 s → Thinking 7.0 s → Writing 5.2 s → Done. First reasoning at 2.4 s, first text at 9.4 s; longest pause between text updates 0.36 s; no stage shorter than 0.3 s | real-output/step01.txt |
| model-2 | 1 | default | mixed | Tool run, one call: Waiting 12.1 s → Thinking 0.28 s → Tool 1.0 s → Waiting 0.59 s → Writing 0.17 s → Done. The first request showed no reasoning for 12 s (the status said waiting the whole time), then reasoning for under 0.3 s; the second request went from waiting straight to writing with no thinking stage. Two stages (Thinking, Writing) were shorter than the indicator's 0.3 s transition. The second request read 1,408 tokens from DeepSeek's cache | real-output/step01.txt |
