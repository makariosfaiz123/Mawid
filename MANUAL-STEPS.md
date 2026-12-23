# الحاجات اللي أنت اللي هتعملها بإيدك

Claude Code مايقدرش يعمل الحاجات دي عنك (حسابات وأسرار). كل بند مكتوب بالترتيب اللي محتاجه.

## 1) تثبيت الأدوات (مرة واحدة)
- **Docker Desktop** (مع WSL2). مهم جداً للداتابيز المحلية وللـ integration tests. لو الرام قليلة، خلّي Docker ياخد 4GB على الأقل.
- **.NET 10 SDK**
- **Node.js LTS**
- **Git** (ومعاه Git Bash)
- **Claude Code**

اتأكد من الأوامر دي في الـ terminal: `docker --version` و`dotnet --version` (لازم يبدأ بـ 10) و`node --version` و`git --version`.

## 2) مكان المشروع
فك الـ zip في فولدر، مثلاً `D:\projects\mawid`. الملفات دي (CLAUDE.md وPROGRESS.md وdocs…) هي جذر الـ repo. افتح الـ terminal جوه الفولدر ده وشغّل Claude Code من هناك.

## 3) GitHub
- اعمل repo **عام** (Public) اسمه `mawid` (فاضي، من غير README).
- بعد ما Claude Code يخلّص الخطوة B0 (هو اللي بيعمل `git init`)، اربطه:
  ```
  git remote add origin https://github.com/<اسمك>/mawid.git
  git push -u origin main
  ```
- Public مهم عشان الـ GitHub Actions المجدولة تفضل مجانية وللـ CV.

## 4) MonsterASP.NET (الاستضافة)
1. سجّل من monsterasp.net (Try for FREE). من غير كارت.
2. من الـ Control Panel اعمل **Website** جديد. هتاخد اسم زي `اسمك.runasp.net`. اختار .NET 10 لو فيه اختيار.
3. اعمل **Database** (MSSQL). سجّل: اسم السيرفر، اسم الداتابيز، اليوزر، الباسورد.
4. افتح **تذكرة دعم** واطلب "manual HTTPS activation" للموقع. من غير HTTPS الفرونت على Vercel مش هيعرف يكلم الـ API.
5. دوّر في الـ Control Panel على بيانات النشر (Web Deploy / FTP) وسجّلها.
6. **ملحوظة مهمة:** الخطة المجانية فيها **موقع واحد بس**. فالـ Day-0 spike والـ API الحقيقي هيشاركوا نفس الموقع: بعد ما الـ spike يخلص هتمسحه وترفع الـ API مكانه.

احفظ كل البيانات دي في مدير كلمات سر، مش في ملف جوه المشروع.

## 5) Brevo (الإيميلات)
1. سجّل على brevo.com (مجاني) وفعّل الحساب.
2. من **Senders** أضف إيميل مرسل وفعّله. لو Brevo رفض Gmail كمرسل قول لـ Claude Code وهنختار حل تاني.
3. من **SMTP & API → API Keys** اعمل مفتاح جديد (v3) واحفظه.
4. افتكر نراجع الحد اليومي للإيميلات في الخطة المجانية وقت الـ Day-0.

## 6) توليد المفاتيح السرية
محتاج 3 مفاتيح عشوائية: `Jwt__Key` و`Security__ManageTokenKey` و`Jobs__Key`. ولّد كل واحد لوحده:

- Git Bash: `openssl rand -base64 48`
- PowerShell 7 (`pwsh`): `[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))`
  (PowerShell 5.1 القديم مش هيشتغل معاه، استخدم Git Bash).

ممنوع تبعتهم في الشات أو تعملهم commit. لو حصل، ولّد مفتاح جديد فوراً.

## 7) Day-0 spike (بعد ما الباك يشتغل عندك محلياً، وقبل أول نشر)
1. شغّل برومت الـ Day-0 من `START-PROMPTS.md`.
2. Claude Code هيجهز `spikes/day0-api/` وهيقولك أمر الـ publish بالظبط.
3. ارفع الـ publish على موقع MonsterASP (Web Deploy أو FTP، حسب اللي في الـ Control Panel).
4. اضبط الإعدادات اللي في README بتاع الـ spike (connection string، Brevo key، origins).
5. جرّب الـ endpoints وصفحة `signalr.html` واملا `docs/day0-results.md` (PASS/FAIL لكل بند)، أو قول النتايج لـ Claude Code.
6. لو الشروط الإلزامية نجحت، كمّل للباك إند. لو لأ، ابعتلي النتايج ونغيّر الخطة.

## 8) أول نشر للـ API الحقيقي (MonsterASP + GitHub Actions)
0. **ارفع آخر commits على GitHub** واستنى الـ CI يبقى أخضر؛ من غير كدا GitHub هيشغّل ملف النشر القديم.
1. **اعمل 3 مفاتيح.** شغّل السطر ده في PowerShell 3 مرات، وكل مرة خد الناتج لمفتاح مختلف:
   `$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)`
2. **MonsterASP → Website → Scripting → Environment variables:** ضيف `Jwt__Key` و`Security__ManageTokenKey` و`Jobs__Key`. سيب `ConnectionStrings__Default` ومتغيرات `Gmail__*` زي ما هي، وبعدها دوس **Restart application** (المتغيرات مش بتتقري غير بعده).
3. **MonsterASP → Website → Deploy → Visual Studio access:** فعّل WebDeploy وانسخ الـ Password.
4. **GitHub → Settings → Secrets and variables → Actions → Secrets:** ضيف `WEBDEPLOY_PASSWORD` (الباسورد اللي فات) و`JOBS_KEY` (نفس قيمة `Jobs__Key`).
5. **GitHub → Actions → Deploy backend → Run workflow.** أول مرة شيل علامة `deploy`: كدا بيبني ويتأكد من الباكدج من غير ما يلمس الموقع. لو نجح، شغّله تاني والعلامة موجودة. لو فشل برسالة تسجيل دخول (401)، راجع الباسورد وماتكررش المحاولة. النشر بيمسح ملفات الـ spike القديمة من الموقع، وبيضيف جداول المشروع لقاعدة البيانات من غير ما يمسح منها حاجة، ومش بيغيّر متغيرات البيئة.
6. بعد ما النشر ينجح، ضيف **Variable** اسمه `API_BASE_URL` = `https://mawid-day0.runasp.net` عشان `keepalive` و`jobs` يشتغلوا.
7. بعد نشر الفرونت على Vercel، ضيف **Variable** اسمه `WEB_ORIGIN` (رابط Vercel من غير / في الآخر) وشغّل النشر تاني.

## 9) Vercel (في مرحلة F6 بس)
- سجّل بحساب GitHub (خطة Hobby). استورد الـ repo، و**Root Directory = `frontend`**.
- اضبط `NEXT_PUBLIC_API_BASE_URL` و`NEXT_PUBLIC_SITE_URL`.
- بعدها حدّث على الـ API: `Cors__AllowedOrigins__0` و`App__PublicWebBaseUrl` برابط Vercel.

## 10) قواعد ذهبية
- الأسرار ماتتكتبش في أي ملف جوه الـ repo ولا في الشات.
- بعد كل مرحلة فرونت: جرّبها بنفسك على الموبايل الحقيقي مش بس على الكمبيوتر.
- لو Claude Code وقف وسأل سؤال، غالباً هو مستني منك حاجة من القايمة دي (حساب، مفتاح، أو نتيجة Day-0).
- الاستضافة المجانية ممكن تغيّر شروطها. اللي مضمون إن الكود شغال على Docker وعلى أي استضافة، وفيه فيديو demo في الـ README.
