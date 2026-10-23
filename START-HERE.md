# ابدأ من هنا

مش لازم تقرأ أي ملف تاني. Claude Code هيقرأهم كلهم لوحده.

## الخطوات

**1) ثبّت الأدوات (مرة واحدة)**
Docker Desktop، و.NET 10 SDK، وNode LTS، وGit، وClaude Code.
اتأكد في الـ terminal: `docker --version` و`dotnet --version` (لازم يبدأ بـ 10) و`git --version`.
وDocker Desktop لازم يكون **شغال** (الأيقونة خضرا).

**2) فك الـ zip**
في فولدر زي `D:\projects\mawid`.

**3) شغّل Claude Code**
افتح الـ terminal جوه الفولدر ده واكتب: `claude`

**4) الصق البرومت ده كله مرة واحدة**

```
Read CLAUDE.md first, then DECISIONS.md and every file in docs/spec/.
Then build the complete backend by executing PROGRESS.md steps B0 to B15 in order, on your own, without asking me questions (decide using the specs and write any assumption in DECISIONS.md).
After each step: build, run the tests, tick the step in PROGRESS.md, and commit.
Skip the Day-0 spike for now.
When you finish, tell me in simple Egyptian Arabic: what you built, how to run it with docker compose up, and how I can try it.
```

**5) سيبه يشتغل**
ممكن ياخد وقت. لو وقف وسألك، غالباً محتاج حاجة منك (زي إن Docker مش شغال).

**6) لما يخلّص**
ابعتلي "الباك خلص" ونكمّل الفرونت (مرحلة مرحلة) وبعدها النشر.

---
باقي الملفات (CLAUDE.md وPROGRESS.md وdocs/…) هي المواصفات اللي Claude Code بيشتغل بيها. وملف `MANUAL-STEPS.md` و`START-PROMPTS.md` هتحتاجهم بعدين بس، وقت النشر والفرونت.
