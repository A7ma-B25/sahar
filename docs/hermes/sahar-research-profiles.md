# تجهيز ملفّي هيرمز للبحث (sahar-research وsahar-research-local)

لمرة وحدة، عالابتوب تبع صاحب المشروع، قبل ما سحر 0.27.0 تبعت أول سؤال بحث لهيرمز (المواصفات §6 و§7.1).
Claude بيعمل الخطوات عن طريق الباب، **كل أمر بموافقة صريحة منو، أمر أمر**. وإنت يا Claude، قبل كل أمر: قلّو شو رح تشغّل وليش، وانتظر «إي».

## قواعد ما بتتغيّر
- **ما في مفتاح بالشات أبداً.** لا بتطلبو، ولا بتقبلو لو حطّو، ولا بتقراه من ملف وتطبعو. المفاتيح بيلصقها هو بإيدو بـ
  الإعدادات ← «شغلي» ← «هيرمز» ← خانة المفتاح (بتنحفظ مشفّرة، وبتنمسح من الخانة بعد الإرسال).
- **الحذف ممنوع.** ما بتحذف ملف ولا ملف هيرمز ولا إعداد. التراجع بيعملو هو بإيدو (آخر الصفحة).
- **أوامر القراية أولاً.** أي أمر بيغيّر شي (إنشاء، `config set`، إعادة تشغيل) بيجي بعد ما شفنا الحالة الحالية.
- لا بتعدّل غير ملفّي `sahar-research` و`sahar-research-local`. ما بتلمس ملف هيرمز الأساسي ولا ملفات تانية.
- إذا أي أمر طلع غير يلي هون (صيغة مختلفة بنسختو)، وقّف، شوف `--help` للأمر، وقلّو شو لقيت قبل ما تكمّل.

## الحقائق يلي مبنية عليها (اتأكدت بالكود وبالمواصفات)
- هيرمز Agent v0.23.5، خادم الـ API على `127.0.0.1:8642`. الصحة على جذر البوابة: `GET /health`.
- الملفّين: `sahar-research` (أونلاين، موديلو سلسلة هيرمز الحالية Nemotron ثم Gemma) و`sahar-research-local` (عقلها المحلي الكبير
  عن طريق وصلتها `127.0.0.1:8650`).
- مسار كل ملف: `/p/<profile>/` ولكل واحد مفتاح API خاص فيه.
- الفحص الثابت قبل كل مهمة (بالكود، ما حدا بيعدّلو): `/health` ok، `capabilities` فيها runs، وأدوات الملف
  `GET /p/<profile>/v1/toolsets` **جزء من {web_search, web_extract} وما تكون فاضية**. أي أداة زيادة = سحر بترفض تشغّل الملف.
- مفتاح الوصلة المحلية محفوظ بصندوق `relay` (`%LocalAppData%\Sahar\relay`، مشفّر بـ DPAPI).

## الخطوة 0: قراية بس (ما بتغيّر شي)
| # | الأمر | شو بنتوقّع |
|---|---|---|
| 0.1 | `hermes --version` | `0.23.5`. غير هيك: وقّف وقلّو. |
| 0.2 | `hermes profile list` | بيبيّن ملفاتو. ما لازم يكون فيه `sahar-research` ولا `sahar-research-local` بعد (إذا في، منكمّل من خطوة 3 وما منعيد الإنشاء). |
| 0.3 | `curl.exe -s -o NUL -w "%{http_code}" http://127.0.0.1:8642/health` | `200`. غير هيك: هيرمز مو شغّال، هو بيشغّلو وبنرجع. |

## الخطوة 1: إنشاء الملف الأونلاين
```
hermes profile create sahar-research
```
- هيرمز بينسخ موديل الملف الحالي ومفاتيح الموديلات (مو توكنات البوتات)، وهيك بيورث سلسلة Nemotron ثم Gemma.
- **التحقق:** `hermes profile list` لازم يبيّن `sahar-research`. وبعدين `hermes -p sahar-research config show` (قراية) والموديل مكتوب.

## الخطوة 2: ضبط الملف الأونلاين (أمر أمر، كل واحد بموافقة)
قبل أول أمر: `hermes -p sahar-research config set --help` لتتأكد من الصيغة (خصوصاً القوائم).

| # | الأمر | ليش |
|---|---|---|
| 2.1 | `hermes -p sahar-research config set platform_toolsets.api_server "[web]"` | أدوات خادم الـ API: مجموعة `web` بس (`web_search` و`web_extract`). |
| 2.2 | `hermes -p sahar-research config set memory.memory_enabled false` | بلا ذاكرة. |
| 2.3 | `hermes -p sahar-research config set memory.user_profile_enabled false` | بلا ملف مستخدم. |
| 2.4 | `hermes -p sahar-research config set agent.max_turns 12` | سقف الدورات (الأساس 90). |
| 2.5 | `hermes -p sahar-research config set web.search_backend ddgs` | DuckDuckGo، مجاني وبلا مفتاح، للبحث. |
| 2.6 | `hermes -p sahar-research config set web.extract_backend <المحرّك بلا مفتاح>` | قراية الصفحات. **قبل ما تشغّلو:** شوف خيارات نسختو (`hermes -p sahar-research config set --help` أو توثيق `web.extract_backend`) وقلّو شو الخيارات. إذا ما في محرّك بلا مفتاح بالمرة، هو بيقرّر: باب Firecrawl أو Tavily المجاني المحدود، ومفتاحو (إذا بدو) بيحطو هو بإيدو بملف `.env` تبع الملف، مو بالشات. |
- **إذا القائمة `[web]` ما انقبلت بـ `config set`:** بنعدّل `config.yaml` تبع الملف (المسار من `hermes -p sahar-research config path` إذا موجود، أو من `config show`) بعد ما تعرضلو الفرق بالحرف وبيقول «إي».
- **التحقق:** `hermes -p sahar-research config show` لازم يبيّن القيم الستة. (الأدوات الفعلية بتنفحص بخطوة 4.)

## الخطوة 3: مفتاح الملف ببوابة هيرمز
- مفتاح API الخاص بالملف بينحط بـ `.env` تبع الملف (`API_SERVER_KEY`). **هو** بيفتح الملف بإيدو (Claude بيعطيه المسار بس، ما بيقراه)،
  وإذا ما في مفتاح بيكتب هو قيمة عشوائية طويلة بنفسو.
- بعدها (بموافقة): `hermes gateway restart` لتقرا البوابة الإعدادات والمفتاح الجديد.
- **التحقق:** `hermes -p sahar-research gateway status` (أو `curl.exe` عالـ `/health` متل 0.3) والبوابة شغّالة.

## الخطوة 4: المفتاح بسحر + الفحص
1. هو بيفتح: الإعدادات ← «شغلي» ← «هيرمز»، وبيلصق مفتاح `sahar-research` بخانة «مفتاح البحث الأونلاين» وبيكبس «احفظ».
   لازم تطلع «في مفتاح».
2. **التحقق، الأساسي:** نفس «آخر فحص» بالصفحة لازم يطلع «✔ كل شي تمام». هالفحص بيعمل `GET /health` ثم `capabilities` ثم
   `GET /p/sahar-research/v1/toolsets` ويتأكد إنو الأدوات بس `web_search` و`web_extract` وما هي فاضية.
3. **التحقق، بإيدو (اختياري، بيعرضلنا الأسماء بس):** بـ PowerShell تبعو هو:
   ```
   $k = Read-Host "المفتاح"
   curl.exe -s -H "Authorization: Bearer $k" http://127.0.0.1:8642/p/sahar-research/v1/toolsets
   ```
   النتيجة (أسماء أدوات بس) بيلصقها بالشات إذا بدو. **لازم ما يطلع غير `web_search` و`web_extract`.**
   - أي أداة زيادة (memory، terminal، file، delegation…): وقّف، ما تكمّل، ارجع لخطوة 2 وشوف شو فعّل المجموعة.
   - فاضية: `platform_toolsets.api_server` ما انضبط، ارجع لـ 2.1.

## الخطوة 5: الملف المحلي
نفس خطوات 1 و2 بس باسم `sahar-research-local` (كل أمر بموافقة):
```
hermes profile create sahar-research-local
hermes -p sahar-research-local config set platform_toolsets.api_server "[web]"
hermes -p sahar-research-local config set memory.memory_enabled false
hermes -p sahar-research-local config set memory.user_profile_enabled false
hermes -p sahar-research-local config set agent.max_turns 12
hermes -p sahar-research-local config set web.search_backend ddgs
hermes -p sahar-research-local config set web.extract_backend <نفس المحرّك يلي بـ 2.6>
```
وبعدين الموديل: نقطة نهاية مخصّصة (`custom`) على وصلتها المحلية. الأسماء الدقيقة للمفاتيح بتتأكد بـ `--help` وبـ `config show` قبل التشغيل:
```
hermes -p sahar-research-local config set model.provider custom
hermes -p sahar-research-local config set model.base_url http://127.0.0.1:8650/v1
hermes -p sahar-research-local config set model.default <اسم الموديل>
```
- `<اسم الموديل>`: الوصلة بتمرّر `/v1/models` وسيرفرها بيتجاهل الاسم تقريباً؛ الاسم المقترح `qwen3.6-35b-a3b`. إذا هيرمز اشتكى، بنشوفو من `/v1/models` (بيحتاج مفتاح الوصلة، فهو بيشغّلو بإيدو).
- **مفتاح الوصلة** (`%LocalAppData%\Sahar\relay`): **هو** بيلصقو بإيدو بإعدادات الملف المحلي عند هيرمز (`model.api_key` أو `.env` تبع الملف، حسب `--help`).
  **ما بينعرض بالشات ولا بالسجلات، وClaude ما بيشوفو.**
  1. هو بيفتح: الإعدادات ← «شغلي» ← «هيرمز» ← زر **«انسخ مفتاح الوصلة المحلية»**. لازم تطلع «انتسخ، الصقه بإعدادات هيرمز خلال دقيقة».
     المفتاح بينسخ عالحافظة مباشرة من سحر، وبينمسح منها لحالو بعد 60 ثانية (إذا لسا عالحافظة).
  2. بنفس الدقيقة بيلصقو بإيدو (Ctrl+V) بمكان مفتاح الموديل للملف المحلي. Claude بيعطيه المسار بس، مو المفتاح.
  3. إذا فاتت الدقيقة: بيكبس الزر مرة تانية (نفس المفتاح، ما بيتغيّر).
  4. إذا الزر قال «ما قدرت افتح مفتاح الوصلة»: بيجرّب بعد شوي. «ما في مفتاح»/«ما قدرت انسخ للحافظة»: بيقلّنا ونوقف.
  5. **التحقق:** أول مهمة محلية فعلية (بعد ما ينزل الموديل الكبير وتخلص حصة الأونلاين)؛ الفحص الثابت بيزبط بدون المفتاح.
- مفتاح API تبع الملف المحلي نفسو بيتحط متل خطوة 3 (`.env` تبع `sahar-research-local`، بإيدو)، ثم `hermes gateway restart`.
- **التحقق:** `hermes profile list` فيه الملف، و`config show` للملف المحلي بيبيّن `custom` و`http://127.0.0.1:8650/v1`.

## الخطوة 6: المفتاح المحلي بسحر + الفحص
1. هو بيلصق مفتاح `sahar-research-local` بخانة «مفتاح البحث بعقلي الكبير» ← «احفظ» ← «في مفتاح».
2. التحقق: «آخر فحص» «✔ كل شي تمام» (الفحص بيجرّب الملفّين بالمسار `/p/<profile>/v1/toolsets` وبيقبل بس `web_search` و`web_extract`).
   وبإيدو (متل 4.3) بس المسار `/p/sahar-research-local/v1/toolsets`.
3. الفحص ما بيجرّب الموديل نفسو. الموديل المحلي بيتجرّب بأول مهمة محلية (الشرط: ملف الموديل الكبير منزّل وحصة الأونلاين خلصت).

## التراجع (هو بإيدو، مو Claude ولا سحر)
- أسرع شي: الإعدادات ← «شغلي» ← «هيرمز» ← زر الإيقاف. المهام بتوقف خلال ثانيتين وما بتبلّش غيرها.
- إذا بدو يشيل ملف: `hermes profile delete <اسم>` بيشغّلو هو بنفسو. Claude وسحر ما بيحذفوا.

## بعد ما يخلص التجهيز
- لازم «آخر فحص» «✔ كل شي تمام» للملفّين.
- بعدها بتتجرّب 5 أسئلة بحث حقيقية (قاعدة التوقف بالمواصفات §1: إذا أقل من 4 طلعوا بخيارين موثّقين ✔ على الأقل، منوقف ومنعيد التفكير). وبتنكتب النتايج بسجل المهمة.
