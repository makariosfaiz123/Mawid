# البرومتات اللي تدّيها لـ Claude Code

الترتيب: **الباك إند (مرة واحدة، من `START-HERE.md`) → الفرونت (مرحلة مرحلة) → Day-0 قبل أول نشر**.
(برومت الباك إند الأساسي موجود في `START-HERE.md`. اللي تحت هو النسخة الكاملة.)
افتح Claude Code جوه فولدر المشروع (فيه `CLAUDE.md`) وانسخ البرومت ده بالحرف.

---

## 1) Day-0 spike (بعد ما الباك يشتغل محلياً، وقبل أول نشر)

```
Read CLAUDE.md, DECISIONS.md and docs/spec/08-deployment-and-day0.md.

Task: build the Day-0 spike exactly as specified in that file, in spikes/day0-api/ (a separate tiny ASP.NET Core 10 project, NOT part of Mawid.sln), with:
- all endpoints listed in the spec (/health, /diag, /db, /cors, SignalR echo hub + wwwroot/signalr.html, /email-test, /outbound)
- a docker-compose.yml inside the spike folder with SQL Server 2022 so I can run it locally first
- spikes/day0-api/README.md with the exact `dotnet publish` command for the MonsterASP free plan and the list of config keys to set on the host
- docs/day0-results.md: an empty PASS/FAIL checklist of the 10 checks, with a column for notes

Rules: minimal code, no architecture, no tests. Verify it builds and runs locally with `dotnet run` against the SQL Server container (check /health, /diag, /db, SignalR page).
In PROGRESS.md mark D0 as "built, waiting for deployment results" — do not tick it yet.

When done, tell me: what to publish, what to configure on the host, and how to fill the results.
```

**بعد ما ترفعه وتملا النتايج:** قول لـ Claude Code: `Day-0 results are in docs/day0-results.md. Apply them and tick D0.` (لو في فشل في بند إلزامي، ابعتلي النتايج في الشات الأول.)

---

## 2) الباك إند كله مرة واحدة

```
You are building the complete Mawid backend. First read, fully and in order: CLAUDE.md, DECISIONS.md, docs/spec/00-overview.md through docs/spec/08-deployment-and-day0.md, and docs/day0-results.md if it exists (apply its findings).

Execute PROGRESS.md steps B0 → B15 in order, autonomously. Do not ask me questions about anything covered by the specs; when something is unspecified, pick the simplest option consistent with the spec, implement it, and append one line to DECISIONS.md under "Assumptions made".

After every step: `dotnet build` and `dotnet test` must pass; tick the step in PROGRESS.md; commit with a conventional message. Keep PROGRESS.md "Notes for next session" updated so work can resume after a context reset.

Quality bar: the double-booking integration test (20 parallel requests, exactly one success) must be stable over 5 consecutive runs; /health must never touch the database; no banned libraries from CLAUDE.md.

Stop only if Docker is unavailable, a required tool is missing, or a real contradiction in the specs blocks you.

When finished, run the Backend Definition of Done checklist from CLAUDE.md and report: what is done, test counts, how to run it, any deviations from the spec, and anything I must do manually.
```

---

## 3) مراجعة بعد الباك إند (اختياري لكن أنصح بيه)

```
Do an adversarial review of the backend against docs/spec/02, 03, 04, 05 and 06. Look for: places where business-scoping (tenancy) could be bypassed, race conditions, UTC/DST mistakes, missing validation, error codes that differ from the spec, PII in logs, endpoints without the right authorization, and tests that would pass even if the code were wrong. Fix real problems (with tests), list the rest in docs/review-notes.md. Do not refactor for style.
```

---

## 4) الفرونت: مرحلة مرحلة

استبدل `F0` برقم المرحلة (F0 … F6). **ماتبدأش مرحلة قبل ما توافق على اللي قبلها.**

```
Read CLAUDE.md, docs/spec/09-frontend.md (global rules and the Phase F0 section) and docs/openapi.json.
Implement ONLY phase F0. Generate API types from docs/openapi.json. Start the dev server and verify in a real browser at 320, 360, 768 and 1440 px in both Arabic (RTL) and English; fix anything broken. Do not start the next phase.
When done, update PROGRESS.md and tell me exactly how to test it (URLs, demo credentials from the seed, steps) and what to look for.
```

بعد ما تجرّب وتوافق، البرومت اللي بعده:

```
Phase F0 is approved. Implement ONLY phase F1 following the same rules. Tell me how to test it when done.
```

لو عندك ملاحظات على مرحلة:

```
Phase F1 feedback: <اكتب ملاحظاتك بالتفصيل، ويفضل screenshot>. Fix these, re-verify at all widths, and do not start F2.
```

---

## 5) لو الـ context اتقفل أو فتحت جلسة جديدة

```
Read CLAUDE.md and PROGRESS.md, then continue from the first unchecked step. Re-read the spec file for that step before coding.
```
